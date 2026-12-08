using Core.Enums;
using Core.Event;
using Core.Librarys;
using Core.Librarys.Browser;
using Core.Librarys.Browser.Favicon;
using Core.Librarys.SQLite;
using Core.Models;
using Core.Models.Config;
using Core.Servicers.Interfaces;
using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Core.Servicers.Instances
{
    public class Main : IMain
    {
        private readonly IAppObserver appObserver;
        private readonly IData data;
        private readonly ISleepdiscover sleepdiscover;
        private readonly IAppConfig appConfig;
        private readonly IAppData appData;
        private readonly ICategorys categories;
        private readonly IWebFilter _webFilter;
        private readonly IAppTimerServicer _appTimer;
        private readonly IWebServer _webServer;
        private readonly IWebData _webData;
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly object _durationQueueLocker = new object();
        private Task _pendingDurationWrites = Task.CompletedTask;
        private bool _durationQueueStopped;
        private bool _isRunning;
        private bool _isExiting;
        private bool _isPaused;
        private DateTime _pauseCutoffTime = DateTime.MinValue;
        public bool IsPaused => _isPaused;
        public bool IsSleeping => sleepStatus == SleepStatus.Sleep;
        //  忽略的进程
        private readonly string[] DefaultIgnoreProcess = new string[] {
            "Tai",
            "SearchHost",
            "Taskmgr",
            "ApplicationFrameHost",
            "StartMenuExperienceHost",
            "ShellExperienceHost",
            "OpenWith",
            "Updater",
            "LockApp",
            "dwm",
            "SystemSettingsAdminFlows"
        };

        /// <summary>
        /// 睡眠状态
        /// </summary>
        private SleepStatus sleepStatus;

        /// <summary>
        /// app config
        /// </summary>
        private ConfigModel config;

        public event EventHandler OnUpdateTime;
        public event EventHandler OnStarted;
        public event EventHandler OnPauseStateChanged;

        /// <summary>
        /// 忽略进程缓存列表
        /// </summary>
        private List<string> IgnoreProcessCacheList;

        /// <summary>
        /// 配置正则忽略进程列表
        /// </summary>
        private List<string> ConfigIgnoreProcessRegxList;
        /// <summary>
        /// 配置忽略进程名称列表
        /// </summary>
        private List<string> ConfigIgnoreProcessList;
        //  更新应用日期
        private DateTime updadteAppDateTime_ = DateTime.Now.Date;
        //  已经更新过的应用列表
        private List<string> updatedAppList = new List<string>();
        private List<string> _configProcessNameWhiteList, _configProcessRegexWhiteList;
        public Main(
            IAppObserver appObserver,
            IData data,
            ISleepdiscover sleepdiscover,
            IAppConfig appConfig,
            IDateTimeObserver dateTimeObserver,
            IAppData appData, ICategorys categories,
            IWebFilter webFilter_,
            IAppTimerServicer appTimer_,
            IWebServer webServer_,
            IWebData webData_)
        {
            this.appObserver = appObserver;
            this.data = data;
            this.sleepdiscover = sleepdiscover;
            this.appConfig = appConfig;
            this.appData = appData;
            this.categories = categories;
            _webFilter = webFilter_;
            _appTimer = appTimer_;
            _webServer = webServer_;
            _webData = webData_;

            IgnoreProcessCacheList = new List<string>();
            ConfigIgnoreProcessRegxList = new List<string>();
            ConfigIgnoreProcessList = new List<string>();
            _configProcessNameWhiteList = new List<string>();
            _configProcessRegexWhiteList = new List<string>();

            sleepdiscover.SleepStatusChanged += Sleepdiscover_SleepStatusChanged;
            appConfig.ConfigChanged += AppConfig_ConfigChanged;
            _appTimer.OnAppDurationUpdated += _appTimer_OnAppDurationUpdated;
        }

        private void AppConfig_ConfigChanged(ConfigModel oldConfig, ConfigModel newConfig)
        {
            if (oldConfig != newConfig && newConfig != null)
            {
                //  仅在开机自启开关实际变化时才操作计划任务，避免拖窗口或改其他配置反复重写任务
                if (oldConfig?.General == null || newConfig.General == null ||
                    oldConfig.General.IsStartatboot != newConfig.General.IsStartatboot)
                {
                    if (newConfig.General != null)
                    {
                        SystemCommon.SetStartup(newConfig.General.IsStartatboot);
                    }
                }

                //  更新忽略规则
                UpdateConfigIgnoreProcess();

                //  更新白名单
                UpdateConfigProcessWhiteList();

                //  动态响应睡眠监测开关变化
                if (oldConfig?.Behavior == null || newConfig.Behavior == null ||
                    oldConfig.Behavior.IsSleepWatch != newConfig.Behavior.IsSleepWatch)
                {
                    if (newConfig.Behavior != null && newConfig.Behavior.IsSleepWatch)
                    {
                        sleepdiscover.Start();
                    }
                    else
                    {
                        sleepdiscover.Stop();
                        if (sleepStatus == SleepStatus.Sleep)
                        {
                            sleepStatus = SleepStatus.Wake;
                            if (!_isPaused && !_isExiting)
                            {
                                Start();
                            }
                            OnPauseStateChanged?.Invoke(this, EventArgs.Empty);
                        }
                    }
                }

                //  保持已停用的网页服务处于关闭状态
                HandleWebServiceConfig();
            }
        }

        public async void Run()
        {
            await Task.Run(() =>
             {
                 CreateDirectory();

                 //  数据库自检
                 using (var db = new TaiDbContext())
                 {
                     db.SelfCheck();
                 }

                 //  加载app信息
                 appData.Load();

                 // 加载分类信息
                 categories.Load();

                 AppState.IsLoading = false;
             });



            if (_isExiting) return;

            //  加载应用配置（确保配置文件最先加载
            appConfig.Load();
            config = appConfig.GetConfig();
            UpdateConfigIgnoreProcess();
            UpdateConfigProcessWhiteList();

            //  启动主服务
            Start();

            OnStarted?.Invoke(this, EventArgs.Empty);
        }
        public void Start()
        {
            if (_isRunning || _isExiting || _isPaused) return;

            _isRunning = true;
            //  appTimer必须比Observer先启动*
            _appTimer.Start();
            appObserver.Start();
            if (config.Behavior.IsSleepWatch)
            {
                //  启动睡眠监测
                sleepdiscover.Start();
            }
        }
        public void Pause()
        {
            if (!_dispatcher.CheckAccess())
            {
                if (!_dispatcher.HasShutdownStarted)
                {
                    _dispatcher.Invoke(Pause);
                }
                return;
            }

            if (_isExiting || _isPaused) return;

            _isPaused = true;
            _pauseCutoffTime = DateTime.Now;

            StopAppTrackingOnly();
            _webServer?.Stop();

            OnPauseStateChanged?.Invoke(this, EventArgs.Empty);
        }

        public Task FlushPendingWritesAsync()
        {
            lock (_durationQueueLocker)
            {
                return _pendingDurationWrites ?? Task.CompletedTask;
            }
        }

        private void StopAppTrackingOnly()
        {
            if (!_isRunning) return;

            _isRunning = false;
            appObserver.Stop();
            _appTimer.Stop();
            QueueAppDuration(_appTimer.FlushCurrentDuration());
        }

        public void Resume()
        {
            if (!_dispatcher.CheckAccess())
            {
                if (!_dispatcher.HasShutdownStarted)
                {
                    _dispatcher.Invoke(Resume);
                }
                return;
            }

            if (_isExiting || !_isPaused) return;

            _isPaused = false;
            _pauseCutoffTime = DateTime.MinValue;
            if (sleepStatus != SleepStatus.Sleep)
            {
                Start();
            }
            OnPauseStateChanged?.Invoke(this, EventArgs.Empty);
        }
        public void Stop()
        {
            if (!_isRunning) return;

            _isRunning = false;
            appObserver.Stop();
            _appTimer.Stop();
            try
            {
                QueueAppDuration(_appTimer.FlushCurrentDuration());
            }
            finally
            {
                _webServer.Stop();
            }
        }

        public void Exit()
        {
            if (_isExiting) return;

            _isExiting = true;
            sleepdiscover.SleepStatusChanged -= Sleepdiscover_SleepStatusChanged;
            try
            {
                Stop();
            }
            finally
            {
                try
                {
                    FlushAndStop();
                }
                finally
                {
                    sleepdiscover.Stop();
                }
            }
        }

        private void FlushAndStop()
        {
            Task pendingWrites;
            lock (_durationQueueLocker)
            {
                _durationQueueStopped = true;
                pendingWrites = _pendingDurationWrites;
            }

            pendingWrites.GetAwaiter().GetResult();
        }

        /// <summary>
        /// 创建程序目录
        /// </summary>
        private void CreateDirectory()
        {
            string dir = Path.Combine(FileHelper.GetRootDirectory(), "Data");
            Directory.CreateDirectory(dir);
        }

        private void UpdateConfigIgnoreProcess()
        {
            if (config == null)
            {
                return;
            }
            ConfigIgnoreProcessList.Clear();
            ConfigIgnoreProcessRegxList.Clear();
            IgnoreProcessCacheList.Clear();

            ConfigIgnoreProcessList = config.Behavior.IgnoreProcessList.Where(m => !IsRegex(m)).ToList();
            ConfigIgnoreProcessRegxList = config.Behavior.IgnoreProcessList.Where(m => IsRegex(m)).ToList();
        }

        private void UpdateConfigProcessWhiteList()
        {
            if (config == null)
            {
                return;
            }
            _configProcessNameWhiteList.Clear();
            _configProcessRegexWhiteList.Clear();

            _configProcessNameWhiteList = config.Behavior.ProcessWhiteList.Where(m => !IsRegex(m)).ToList();
            _configProcessRegexWhiteList = config.Behavior.ProcessWhiteList.Where(m => IsRegex(m)).ToList();
        }

        private bool IsRegex(string str)
        {
            return Regex.IsMatch(str, @"[\.|\*|\?|\{|\\|\[|\^|\|]");
        }

        private void Sleepdiscover_SleepStatusChanged(Enums.SleepStatus sleepStatus)
        {
            if (!_dispatcher.CheckAccess())
            {
                if (!_dispatcher.HasShutdownStarted)
                {
                    _dispatcher.Invoke(() => Sleepdiscover_SleepStatusChanged(sleepStatus));
                }
                return;
            }

            if (_isExiting) return;

            this.sleepStatus = sleepStatus;

            Logger.Info($"[{sleepStatus}]");
            if (sleepStatus == SleepStatus.Sleep)
            {
                //  进入睡眠状态
                Debug.WriteLine("进入睡眠状态");

                //  停止服务
                Stop();
            }
            else
            {
                //  从睡眠状态唤醒
                Debug.WriteLine("从睡眠状态唤醒");

                if (!_isPaused)
                {
                    Start();
                }
            }
            OnPauseStateChanged?.Invoke(this, EventArgs.Empty);
        }


        /// <summary>
        /// 检查应用是否需要记录数据
        /// </summary>
        /// <param name="processName"></param>
        /// <param name="description"></param>
        /// <param name="file"></param>
        private bool IsCheckApp(string processName, string description, string file)
        {
            if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(processName) || DefaultIgnoreProcess.Contains(processName) || IgnoreProcessCacheList.Contains(processName))
            {
                return false;
            }

            //  从名称判断
            if (ConfigIgnoreProcessList.Contains(processName))
            {
                return false;
            }

            //  正则表达式
            foreach (string reg in ConfigIgnoreProcessRegxList)
            {
                if (RegexHelper.IsMatch(processName, reg) || RegexHelper.IsMatch(file, reg))
                {
                    IgnoreProcessCacheList.Add(processName);
                    return false;
                }
            }

            //  应用白名单过滤
            if (config.Behavior.IsWhiteList && config.Behavior.ProcessWhiteList.Count > 0)
            {
                bool isWhite = false;
                //  通过进程名称判断
                if (_configProcessNameWhiteList.Contains(processName))
                {
                    isWhite = true;
                }
                else
                {
                    //  进程名称中匹配不到时尝试正则表达式
                    foreach (string reg in _configProcessRegexWhiteList)
                    {
                        if (RegexHelper.IsMatch(processName, reg) || RegexHelper.IsMatch(file, reg))
                        {
                            isWhite = true;
                            break;
                        }
                    }
                }
                //  白名单中找不到时不统计
                Debug.WriteLine("白名单过滤结果：" + processName + " -> " + isWhite);
                if (!isWhite) return false;
            }

            AppModel app = appData.GetApp(processName);
            if (app == null)
            {
                //  记录应用信息

                //  提取icon
                string iconFile = Iconer.ExtractFromFile(file, processName, description);

                appData.AddApp(new AppModel()
                {
                    Name = processName,
                    Description = description,
                    File = file,
                    CategoryID = 0,
                    IconFile = iconFile,
                });
            }
            else
            {
                if (updadteAppDateTime_ != DateTime.Now.Date)
                {
                    updadteAppDateTime_ = DateTime.Now.Date;
                    updatedAppList.Clear();
                }

                if (!updatedAppList.Contains(processName))
                {
                    //  更新应用信息
                    app.IconFile = Iconer.ExtractFromFile(file, processName, description);

                    if (app.Description != description)
                    {
                        app.Description = description;
                    }
                    if (app.File != file)
                    {
                        app.File = file;
                    }
                    appData.UpdateApp(app);
                    updatedAppList.Add(processName);
                }
            }

            return true;
        }

        #region 判断进程是否在运行中
        /// <summary>
        /// 判断进程是否在运行中
        /// </summary>
        /// <param name="processName"></param>
        /// <returns></returns>
        private bool IsProcessRuning(string processName)
        {
            Process[] processes = Process.GetProcessesByName(processName);
            foreach (Process process in processes)
            {
                process.Dispose();
            }
            return processes.Length > 0;
        }
        #endregion

        #region 处理网站数据记录配置项开关
        /// <summary>
        /// 处理网站数据记录配置项开关
        /// </summary>
        private void HandleWebServiceConfig()
        {
            // 网页统计功能已移除，保持 WebSocket 服务关闭
            _webServer?.Stop();
        }

        public bool TestIgnoreApp(string input, out string matchedRule)
        {
            matchedRule = string.Empty;
            if (string.IsNullOrWhiteSpace(input))
            {
                matchedRule = "输入为空（默认忽略）";
                return true;
            }

            string trimmed = input.Trim().Trim('"');
            string processName = trimmed;
            string filePath = trimmed;

            if (trimmed.Contains("\\") || trimmed.Contains("/"))
            {
                try
                {
                    processName = Path.GetFileNameWithoutExtension(trimmed);
                }
                catch { }
            }
            else if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                processName = trimmed.Substring(0, trimmed.Length - 4);
            }

            if (DefaultIgnoreProcess.Contains(processName))
            {
                matchedRule = $"内置系统进程：{processName}";
                return true;
            }

            var currentConfig = appConfig.GetConfig();
            var ignoreList = currentConfig?.Behavior?.IgnoreProcessList ?? new List<string>();
            var plainIgnores = ignoreList.Where(m => !IsRegex(m)).ToList();
            var regexIgnores = ignoreList.Where(m => IsRegex(m)).ToList();

            if (plainIgnores.Contains(processName))
            {
                matchedRule = $"忽略应用名称：{processName}";
                return true;
            }

            foreach (string reg in regexIgnores)
            {
                if (RegexHelper.IsMatch(processName, reg) || RegexHelper.IsMatch(filePath, reg))
                {
                    matchedRule = $"忽略应用正则：{reg}";
                    return true;
                }
            }

            if (currentConfig?.Behavior?.IsWhiteList == true &&
                currentConfig.Behavior.ProcessWhiteList != null &&
                currentConfig.Behavior.ProcessWhiteList.Count > 0)
            {
                var whiteNames = currentConfig.Behavior.ProcessWhiteList.Where(m => !IsRegex(m)).ToList();
                var whiteRegexes = currentConfig.Behavior.ProcessWhiteList.Where(m => IsRegex(m)).ToList();
                bool isWhite = whiteNames.Contains(processName);
                if (!isWhite)
                {
                    foreach (string reg in whiteRegexes)
                    {
                        if (RegexHelper.IsMatch(processName, reg) || RegexHelper.IsMatch(filePath, reg))
                        {
                            isWhite = true;
                            break;
                        }
                    }
                }
                if (!isWhite)
                {
                    matchedRule = "已开启应用白名单，且未命中白名单规则";
                    return true;
                }
            }

            return false;
        }
        #endregion

        private void _appTimer_OnAppDurationUpdated(object sender, Event.AppDurationUpdatedEventArgs e)
        {
            QueueAppDuration(e);
        }

        private void QueueAppDuration(AppDurationUpdatedEventArgs e)
        {
            if (e == null) return;

            try
            {
                var app = e.App;
                if (!IsCheckApp(app.Process, app.Description, app.ExecutablePath))
                {
                    return;
                }

                var link = config.Links?.FirstOrDefault(item => item.ProcessList != null &&
                    item.ProcessList.Count >= 2 && item.ProcessList.Contains(app.Process));
                var linkedProcesses = link?.ProcessList.Where(process => process != app.Process).ToArray();

                lock (_durationQueueLocker)
                {
                    if (_durationQueueStopped) return;

                    _pendingDurationWrites = _pendingDurationWrites.ContinueWith(
                        _ => PersistAppDuration(e, linkedProcesses), TaskScheduler.Default);
                }

                //  自动分类
                DispatchCateogry(app.Process, app.ExecutablePath);
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
            }
        }

        private void PersistAppDuration(AppDurationUpdatedEventArgs e, string[] linkedProcesses)
        {
            try
            {
                data.UpdateAppDuration(e.App.Process, e.Duration, e.ActiveTime);
                if (linkedProcesses != null)
                {
                    foreach (string process in linkedProcesses)
                    {
                        if (IsProcessRuning(process))
                        {
                            data.UpdateAppDuration(process, e.Duration, e.ActiveTime);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
            }

            if (OnUpdateTime != null && !_dispatcher.HasShutdownStarted)
            {
                //  退出时 Dispatcher 会等待写入队列，通知只能异步投递。
                _dispatcher.BeginInvoke(new Action(() => OnUpdateTime?.Invoke(this, null)));
            }
        }

        #region 浏览器记录
        private void WebSocketEvent_OnWebLog(Models.WebPage.NotifyWeb args)
        {
            if (_isExiting)
            {
                return;
            }
            int effectiveDuration = args.Duration;
            if (_isPaused)
            {
                // 允许接收暂停瞬间前已开始的浏览结算（截断至暂停时刻），拒绝暂停后的新上报
                if (_pauseCutoffTime == DateTime.MinValue ||
                    args.ActiveDateTime > _pauseCutoffTime ||
                    (DateTime.Now - _pauseCutoffTime).TotalSeconds > 5)
                {
                    return;
                }
                int maxDuration = (int)Math.Floor((_pauseCutoffTime - args.ActiveDateTime).TotalSeconds);
                if (maxDuration <= 0)
                {
                    return;
                }
                effectiveDuration = Math.Min(args.Duration, maxDuration);
            }
            try
            {
                if (_webFilter.IsIgnore(args.Url))
                {
                    Debug.WriteLine($"URL已被过滤，{args.Url}");
                    return;
                }

                //  记录数据
                var site = new Models.WebPage.Site()
                {
                    Url = args.Url,
                    Title = args.Title
                };

                _webData.AddUrlBrowseTime(site, effectiveDuration, args.ActiveDateTime);

                //  处理图标
                _ = UpdateFaviconAsync(site, args.Icon);
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
            }
        }
        private async Task UpdateFaviconAsync(Models.WebPage.Site site, string icon)
        {
            try
            {
                string path = await FaviconDownloader.DownloadAsync(icon, ".ico").ConfigureAwait(false);
                if (!string.IsNullOrEmpty(path))
                {
                    _webData.UpdateUrlFavicon(site, path);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
            }
        }
        #endregion

        #region 自动分类
        /// <summary>
        /// 自动分类
        /// </summary>
        /// <param name="processName_">进程名称</param>
        private void DispatchCateogry(string processName_, string executablePath_)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(executablePath_))
                {
                    return;
                }

                AppModel app = appData.GetApp(processName_);
                //  用户已手工指定分类时不再被目录规则覆盖，仅自动归类未分类应用
                if (app == null || app.CategoryID != 0)
                {
                    return;
                }

                string normalizedExe = NormalizePathForPrefix(executablePath_);
                var categoryList = categories.GetCategories()
                    .Where(c => c.IsDirectoryMath && c.DirectoryList != null && c.DirectoryList.Count > 0)
                    .ToList();

                CategoryModel matchedCategory = null;
                int bestPrefixLength = -1;

                foreach (var category in categoryList)
                {
                    foreach (var item in category.DirectoryList)
                    {
                        if (string.IsNullOrWhiteSpace(item))
                        {
                            continue;
                        }
                        string normalizedDir = NormalizePathForPrefix(item).TrimEnd(Path.DirectorySeparatorChar);
                        if (string.IsNullOrEmpty(normalizedDir))
                        {
                            continue;
                        }

                        bool isMatch = normalizedExe.Equals(normalizedDir, StringComparison.OrdinalIgnoreCase) ||
                            (normalizedExe.StartsWith(normalizedDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

                        if (isMatch && normalizedDir.Length > bestPrefixLength)
                        {
                            bestPrefixLength = normalizedDir.Length;
                            matchedCategory = category;
                        }
                    }
                }

                if (matchedCategory != null)
                {
                    app.Category = matchedCategory;
                    if (app.CategoryID != matchedCategory.ID)
                    {
                        app.CategoryID = matchedCategory.ID;
                        appData.UpdateApp(app);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
            }
        }

        private static string NormalizePathForPrefix(string path)
        {
            try
            {
                return Path.GetFullPath(path.Trim().Trim('"')).Replace('/', Path.DirectorySeparatorChar);
            }
            catch
            {
                return path.Trim().Trim('"').Replace('/', Path.DirectorySeparatorChar);
            }
        }
        #endregion
    }
}
