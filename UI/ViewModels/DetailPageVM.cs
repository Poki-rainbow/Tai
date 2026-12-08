using Core.Librarys;
using Core.Models;
using Core.Models.Config;
using Core.Servicers.Instances;
using Core.Servicers.Interfaces;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using UI.Controls;
using UI.Controls.Charts.Model;
using UI.Controls.Select;
using UI.Models;
using UI.Servicers;

namespace UI.ViewModels
{
    public class DetailPageVM : DetailPageModel
    {
        private readonly IData data;
        private readonly MainViewModel main;
        private readonly IAppConfig appConfig;
        private readonly ICategorys categories;
        private readonly IAppData appData;
        private readonly IInputServicer inputServicer;
        private readonly IUIServicer _uIServicer;

        private ConfigModel config;
        public Command BlockActionCommand { get; set; }
        public Command RefreshCommand { get; set; }
        private MenuItem _setCategoryMenuItem;
        private MenuItem _whiteListMenuItem;
        private bool _isDisposed;
        public DetailPageVM(
            IData data,
            MainViewModel main,
            IAppConfig appConfig,
            ICategorys categories,
            IAppData appData,
            IInputServicer inputServicer,
            IUIServicer uIServicer_)
        {
            this.data = data;
            this.main = main;
            this.appConfig = appConfig;
            this.categories = categories;
            this.appData = appData;
            this.inputServicer = inputServicer;
            _uIServicer = uIServicer_;

            BlockActionCommand = new Command(new Action<object>(OnBlockActionCommand));
            RefreshCommand = new Command(new Action<object>(OnRefreshCommand));

            Init();
        }



        private async void Init()
        {
            App = main.Data as AppModel;

            Date = SharedDateSelection.Date;

            TabbarData = new System.Collections.ObjectModel.ObservableCollection<string>()
            {
                "按天","按周","按月","按年"
            };

            var weekOptions = new List<SelectItemModel>();
            weekOptions.Add(new SelectItemModel()
            {
                Name = "本周"
            });
            weekOptions.Add(new SelectItemModel()
            {
                Name = "上周"
            });

            WeekOptions = weekOptions;

            SelectedWeek = weekOptions[0];

            MonthDate = SharedDateSelection.Date;

            TabbarSelectedIndex = SharedDateSelection.Period;

            Date = SharedDateSelection.Date;

            YearDate = SharedDateSelection.Date;

            ChartDate = SharedDateSelection.Date;

            PropertyChanged += DetailPageVM_PropertyChanged;

            config = appConfig.GetConfig();



            await LoadInfo();
            if (_isDisposed)
            {
                return;
            }

            LoadChartData();

            inputServicer.OnKeyUpInput += InputServicer_OnKeyUpInput;

            //  判断正则忽略
            var regexList = config.Behavior.IgnoreProcessList.Where(m => Regex.IsMatch(m, @"[\.|\*|\?|\{|\\|\[|\^|\|]"));
            foreach (string reg in regexList)
            {
                if (RegexHelper.IsMatch(App.Name, reg) || RegexHelper.IsMatch(App.File, reg))
                {
                    IsRegexIgnore = true;
                    break;
                }
            }

            CreateContextMenu();
        }

        private void CreateContextMenu()
        {
            AppContextMenu = new System.Windows.Controls.ContextMenu();
            AppContextMenu.Opened += AppContextMenu_Opened;
            MenuItem open = new MenuItem();
            open.Header = "启动应用";
            open.Click += (e, c) =>
            {
                OnInfoMenuActionCommand("open exe");
            };

            MenuItem copyProcessName = new MenuItem();
            copyProcessName.Header = "复制应用进程名称";
            copyProcessName.Click += (e, c) =>
            {
                OnInfoMenuActionCommand("copy processname");
            };

            MenuItem copyProcessFile = new MenuItem();
            copyProcessFile.Header = "复制应用文件路径";
            copyProcessFile.Click += (e, c) =>
            {
                OnInfoMenuActionCommand("copy process file");
            };

            MenuItem openDir = new MenuItem();
            openDir.Header = "打开应用所在目录";
            openDir.Click += (e, c) =>
            {
                OnInfoMenuActionCommand("open dir");
            };

            MenuItem reLoadData = new MenuItem();
            reLoadData.Header = "刷新";
            reLoadData.Click += (e, c) =>
            {
                LoadChartData();
    
            };

            MenuItem clear = new MenuItem();
            clear.Header = "清空统计";
            clear.Click += ClearAppData_Click;

            _setCategoryMenuItem = new MenuItem();
            _setCategoryMenuItem.Header = "设置分类";
            MenuItem editAlias = new MenuItem();
            editAlias.Header = "编辑别名";
            editAlias.Click += EditAlias_ClickAsync;

            _whiteListMenuItem = new MenuItem();
            _whiteListMenuItem.Click += (e, c) =>
            {
                if (config.Behavior.ProcessWhiteList.Contains(App.Name))
                {
                    config.Behavior.ProcessWhiteList.Remove(App.Name);
                    appConfig.Save();
                    main.Toast($"已从白名单移除此应用 {App.Description}", Controls.Window.ToastType.Success);
                }
                else
                {
                    config.Behavior.ProcessWhiteList.Add(App.Name);
                    appConfig.Save();
                    main.Toast($"已添加至白名单 {App.Description}", Controls.Window.ToastType.Success);
                }
            };

            AppContextMenu.Items.Add(open);
            AppContextMenu.Items.Add(new Separator());
            AppContextMenu.Items.Add(reLoadData);
            AppContextMenu.Items.Add(new Separator());
            AppContextMenu.Items.Add(_setCategoryMenuItem);
            AppContextMenu.Items.Add(editAlias);
            AppContextMenu.Items.Add(new Separator());
            AppContextMenu.Items.Add(copyProcessName);
            AppContextMenu.Items.Add(copyProcessFile);
            AppContextMenu.Items.Add(openDir);
            AppContextMenu.Items.Add(new Separator());
            AppContextMenu.Items.Add(clear);
            AppContextMenu.Items.Add(_whiteListMenuItem);
        }

        private async void EditAlias_ClickAsync(object sender, RoutedEventArgs e)
        {
            var app = appData.GetApp(App.ID);
            try
            {
                string input = await _uIServicer.ShowInputModalAsync("修改别名", "请输入别名", app.Alias, (val) =>
                {
                    if (val.Length > 15)
                    {
                        main.Error("别名最大长度为15位字符");
                        return false;
                    }
                    return true;
                });

                //  开始更新别名
                app.Alias = input;
                appData.UpdateApp(app);
                App = app;

                main.Success("别名已更新");
            }
            catch
            {
                //  输入取消，无需处理异常
            }
        }


        private async void ClearAppData_Click(object sender, RoutedEventArgs e)
        {
            bool isConfirm = await _uIServicer.ShowConfirmDialogAsync("清空确认", "是否确定清空此应用的所有统计数据？");
            if (isConfirm)
            {
                data.Clear(App.ID);
                LoadChartData();
    
                main.Toast("操作已执行", Controls.Window.ToastType.Success, Controls.Base.IconTypes.Accept);
            }
        }

        private void AppContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            _setCategoryMenuItem.Items.Clear();

            foreach (var category in categories.GetCategories())
            {
                var categoryMenu = new MenuItem();
                categoryMenu.Header = category.Name;
                categoryMenu.IsChecked = App.CategoryID == category.ID;
                categoryMenu.Click += (s, ea) =>
                {
                    UpdateCategory(category);
                };
                _setCategoryMenuItem.Items.Add(categoryMenu);
            }

            _setCategoryMenuItem.IsEnabled = _setCategoryMenuItem.Items.Count > 0;

            if (config.Behavior.ProcessWhiteList.Contains(App.Name))
            {
                _whiteListMenuItem.Header = "从白名单移除";
            }
            else
            {
                _whiteListMenuItem.Header = "添加到白名单";
            }
        }

        /// <summary>
        /// 更新分类
        /// </summary>
        private void UpdateCategory(CategoryModel category_)
        {
            Task.Run(() =>
            {
                var app = appData.GetApp(App.ID);
                app.CategoryID = category_.ID;
                app.Category = category_;
                appData.UpdateApp(app);

                if (Category == null || category_.ID != Category.Id)
                {
                    Category = Categorys.Where(m => m.Id == category_.ID).FirstOrDefault();
                }
            });
        }

        private void InputServicer_OnKeyUpInput(object sender, System.Windows.Forms.Keys key)
        {
            if (key == System.Windows.Forms.Keys.F5)
            {
                //  刷新
                LoadChartData();
    
            }
        }

        private void OnRefreshCommand(object obj)
        {
            //  刷新
            LoadChartData();

        }

        private void OnInfoMenuActionCommand(string action_)
        {
            switch (action_)
            {
                case "copy processname":
                    Clipboard.SetText(App.Name);

                    break;
                case "copy process file":
                    Clipboard.SetText(App.File);
                    break;
                case "open dir":
                    if (File.Exists(App.File))
                    {
                        System.Diagnostics.Process.Start("explorer.exe", "/select, " + App.File);
                    }
                    else
                    {
                        main.Toast("应用文件似乎不存在", Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
                    }
                    break;
                case "open exe":
                    if (File.Exists(App.File))
                    {
                        System.Diagnostics.Process.Start(App.File);
                    }
                    else
                    {
                        main.Toast("应用似乎不存在", Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
                    }
                    break;
                    //case "geticon":
                    //    string iconFile = Iconer.ExtractFromFile(App.File, App.Name, App.Description, false);
                    //    if (string.IsNullOrEmpty(iconFile))
                    //    {
                    //        main.Toast("图标获取失败", Controls.Window.ToastType.Error, Controls.Base.IconTypes.Blocked);
                    //        return;
                    //    }
                    //    var app = appData.GetApp(App.ID);
                    //    if (app != null)
                    //    {
                    //        app.IconFile = iconFile;
                    //        appData.UpdateApp(app);
                    //        main.Toast("图标已更新", Controls.Window.ToastType.Success, Controls.Base.IconTypes.Accept);
                    //    }

                    //    break;
            }
        }

        private void OnBlockActionCommand(object obj)
        {
            if (obj.ToString() == "block")
            {
                config.Behavior.IgnoreProcessList.Add(App.Name);
                IsIgnore = true;
                main.Toast("应用已忽略", Controls.Window.ToastType.Success);
            }
            else
            {
                config.Behavior.IgnoreProcessList.Remove(App.Name);
                IsIgnore = false;
                main.Toast("已取消忽略", Controls.Window.ToastType.Success);
            }

            appConfig.Save();
        }

        private void DetailPageVM_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (SharedDateSelection.IsApplying) return;

            if (e.PropertyName == nameof(Category))
            {
                if (App.Category == null && Category != null || Category != null && App.Category.Name != Category.Name)
                {
                    App.Category = Category.Data as CategoryModel;

                    var app = appData.GetApp(App.ID);
                    if (app != null)
                    {
                        app.CategoryID = App.Category.ID;
                        appData.UpdateApp(app);
                    }
                }

            }

            //  处理图表数据加载
            if (e.PropertyName == nameof(ChartDate))
            {
                LoadDayData();
            }
            if (e.PropertyName == nameof(TabbarSelectedIndex))
            {
                LoadChartData();

            }
        }

        private void LoadChartData() { LoadDayData(); }

        private void LoadCategorys(string categoryName)
        {
            var list = new List<SelectItemModel>();
            foreach (var item in categories.GetCategories())
            {
                var option = new SelectItemModel()
                {
                    Id = item.ID,
                    Data = item,
                    Img = item.IconFile,
                    Name = item.Name,
                };
                list.Add(option);
                if (categoryName == option.Name)
                {
                    Category = option;
                }
            }

            Categorys = list;

        }

        private async Task LoadInfo()
        {
            await Task.Run(() =>
            {
                if (App != null)
                {

                    //  判断是否是忽略的进程
                    IsIgnore = config.Behavior.IgnoreProcessList.Contains(App.Name);

                    LoadCategorys(App.Category?.Name);

                    //  读取关联应用数据
                    var link = config.Links.Where(m => m.ProcessList.Contains(App.Name)).FirstOrDefault();
                    if (link != null)
                    {
                        LinkApps = appData.GetAllApps().Where(m => link.ProcessList.Contains(m.Name) && m.Name != App.Name).ToList();
                    }
                }
            }
            );
        }

        private void LoadDayData() { LoadUsageSessions(ChartDate.Date, ChartDate.Date.AddDays(1)); }
        private int usageLoadVersion;
        private async void LoadUsageSessions(DateTime start, DateTime end)
        {
            if (App == null) return;
            int version = ++usageLoadVersion;
            int appId = App.ID;
            UsageSummary = "正在加载使用记录…";
            UsageEmptyMessage = "";
            UsageSessions = new List<AppUsageSessionRow>();
            UsageTimeline = new List<TimelineSessionItem>();
            var result = await Task.Run(() =>
            {
                long total = 0;
                var rows = new List<AppUsageSessionRow>();
                var clipped = new List<TimelineSessionItem>();
                foreach (var session in data.GetAppSessions(start, end.AddDays(-1))
                    .Where(x => x.AppModelID == appId && x.Duration > 0 && x.EndTime > x.StartTime)
                    .OrderByDescending(x => x.StartTime))
                {
                    var from = session.StartTime < start ? start : session.StartTime;
                    var to = session.EndTime > end ? end : session.EndTime;
                    if (to <= from) continue;
                    // Retain recorded active duration; exclude any portion outside the selected range.
                    var seconds = (long)Math.Round(Math.Min(session.Duration, (session.EndTime - session.StartTime).TotalSeconds)
                        * (to - from).TotalSeconds / (session.EndTime - session.StartTime).TotalSeconds);
                    if (seconds <= 0) continue;
                    clipped.Add(new TimelineSessionItem { AppID = appId, StartTime = from, EndTime = to, Duration = (int)seconds, AppName = string.IsNullOrEmpty(App.Alias) ? (string.IsNullOrEmpty(App.Description) ? App.Name : App.Description) : App.Alias, IconFile = App.IconFile, Color = "#3524EB" });
                }
                var timeline = TimelinePageVM.NormalizeTimelineSessions(clipped);
                foreach (var session in timeline.OrderByDescending(x => x.StartTime))
                {
                    var from = session.StartTime;
                    var to = session.EndTime;
                    var seconds = session.Duration;
                    total += seconds;
                    rows.Add(new AppUsageSessionRow {
                        DateLabel = from.ToString("yyyy年MM月dd日  dddd"),
                        TimeRange = from.ToString("HH:mm:ss") + " — " + to.ToString(from.Date == to.Date ? "HH:mm:ss" : "MM月dd日 HH:mm:ss"),
                        DurationLabel = FormatUsageDuration(seconds)
                    });
                }
                return new { Rows = rows, Total = total, Timeline = timeline };
            });
            if (_isDisposed || version != usageLoadVersion) return;
            UsageSessions = result.Rows;
            UsageTimeline = result.Timeline;
            UsageSummary = "共 " + result.Rows.Count + " 段使用 · 显示时长 " + FormatUsageDuration(result.Total);
            UsageEmptyMessage = result.Rows.Count == 0 ? "此时间范围内暂无超过 1 分钟的使用记录" : "";
        }

        public override void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }
            _isDisposed = true;
            inputServicer.OnKeyUpInput -= InputServicer_OnKeyUpInput;
            PropertyChanged -= DetailPageVM_PropertyChanged;
            if (AppContextMenu != null)
            {
                AppContextMenu.Opened -= AppContextMenu_Opened;
            }
            base.Dispose();
        }
        private static string FormatUsageDuration(long seconds)
        {
            return (seconds >= 3600 ? (seconds / 3600) + "小时" : "")
                + (seconds >= 60 ? (seconds % 3600 / 60) + "分钟" : "") + (seconds % 60) + "秒";
        }
    }
}
