using Core.Librarys;
using Core.Models.Config;
using Core.Models.Config.Link;
using Core.Servicers.Instances;
using Core.Servicers.Interfaces;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using UI.Controls;
using UI.Models;
using UI.Servicers;

namespace UI.ViewModels
{
    public class SettingPageVM : SettingPageModel
    {
        private ConfigModel config;
        private readonly IAppConfig appConfig;
        private readonly MainViewModel mainVM;
        private readonly IData data;
        private readonly IWebData _webData;
        private readonly IUIServicer _uiServicer;
        private readonly IWebFilter _webFilter;
        private readonly IDatabase _database;
        private readonly IMain _main;
        public Command OpenURL { get; set; }
        public Command CheckUpdate { get; set; }
        public Command DelDataCommand { get; set; }
        public Command ExportDataCommand { get; set; }
        public Command TestIgnoreUrlCommand { get; set; }
        public Command BackupDatabaseCommand { get; set; }
        public Command RestoreDatabaseCommand { get; set; }

        public SettingPageVM(IAppConfig appConfig, MainViewModel mainVM, IData data, IWebData webData, IUIServicer uiServicer_, IWebFilter webFilter_, IDatabase database_, IMain main_)
        {
            this.appConfig = appConfig;
            this.mainVM = mainVM;
            this.data = data;
            _webData = webData;
            _uiServicer = uiServicer_;
            _webFilter = webFilter_;
            _database = database_;
            _main = main_;

            OpenURL = new Command(new Action<object>(OnOpenURL));
            CheckUpdate = new Command(new Action<object>(OnCheckUpdate));
            DelDataCommand = new Command(new Action<object>(OnDelData));
            ExportDataCommand = new Command(new Action<object>(OnExportData));
            TestIgnoreUrlCommand = new Command(new Action<object>(OnTestIgnoreUrl));
            BackupDatabaseCommand = new Command(new Action<object>(OnBackupDatabase));
            RestoreDatabaseCommand = new Command(new Action<object>(OnRestoreDatabase));

            Init();
        }



        private void OnCheckUpdate(object obj)
        {
            try
            {
                CheckUpdateBtnVisibility = System.Windows.Visibility.Collapsed;
                string updaterExePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    "Updater.exe");
                string updaterCacheExePath = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Update",
                    "Updater.exe");
                string updateDirPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Update");
                if (!Directory.Exists(updateDirPath))
                {
                    Directory.CreateDirectory(updateDirPath);
                }

                if (!File.Exists(updaterExePath))
                {
                    mainVM.Toast("升级程序似乎已被删除，请手动前往发布页查看新版本", Controls.Window.ToastType.Error, Controls.Base.IconTypes.None);
                    return;
                }
                File.Copy(updaterExePath, updaterCacheExePath, true);

                File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Newtonsoft.Json.dll"), Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Update",
                    "Newtonsoft.Json.dll"), true);

                ProcessHelper.Run(updaterCacheExePath, new string[] { Version });
            }
            catch (Exception ex)
            {
                CheckUpdateBtnVisibility = System.Windows.Visibility.Visible;

                Logger.Error(ex.Message);
                mainVM.Toast("无法正确启动检查更新程序", Controls.Window.ToastType.Error, Controls.Base.IconTypes.None);
            }
        }

        private void OnOpenURL(object obj)
        {
            Process.Start(new ProcessStartInfo(obj.ToString()));
        }

        private void Init()
        {
            config = appConfig.GetConfig();

            Data = config.General;

            TabbarData = new System.Collections.ObjectModel.ObservableCollection<string>()
            {
                "常规","关联","行为","数据","关于"
            };

            PropertyChanged += SettingPageVM_PropertyChanged;

            Version = Assembly.GetExecutingAssembly().GetName().Version.ToString();

            DelDataStartMonthDate = DateTime.Now;
            DelDataEndMonthDate = DateTime.Now;

            ExportDataStartMonthDate = DateTime.Now;
            ExportDataEndMonthDate = DateTime.Now;
        }



        private void SettingPageVM_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Data))
            {
                if (TabbarSelectedIndex == 0)
                {
                    config.General = Data as GeneralModel;
                }
                else if (TabbarSelectedIndex == 1)
                {
                    if (Data != null)
                    {
                        var newData = new List<LinkModel>();
                        foreach (var item in Data as IEnumerable<object>)
                        {
                            newData.Add(item as LinkModel);
                            Debug.WriteLine(item.ToString());
                        }
                        config.Links = newData;
                    }

                }
                else if (TabbarSelectedIndex == 2)
                {
                    config.Behavior = Data as BehaviorModel;
                }

                appConfig.Save();
            }

            if (e.PropertyName == nameof(TabbarSelectedIndex))
            {
                if (TabbarSelectedIndex == 0)
                {
                    //  常规
                    Data = config.General;
                }
                else if (TabbarSelectedIndex == 1)
                {
                    //  关联
                    Data = config.Links;
                }
                else if (TabbarSelectedIndex == 2)
                {
                    //  行为
                    Data = config.Behavior;
                }
            }
        }

        private void OnTestIgnoreUrl(object obj)
        {
            if (string.IsNullOrWhiteSpace(TestIgnoreUrl))
            {
                TestIgnoreResult = "请输入进程名（如 WeChat）或完整 exe 路径，例如 C:\\Windows\\System32\\notepad.exe";
                return;
            }

            bool isIgnore = _main.TestIgnoreApp(TestIgnoreUrl, out string matchedRule);
            if (isIgnore)
            {
                TestIgnoreResult = $"结果：将被忽略 | 命中规则：{matchedRule}";
            }
            else
            {
                TestIgnoreResult = "结果：将被正常统计 | 未命中任何忽略规则（且满足白名单要求）";
            }
        }

        private async void OnDelData(object obj)
        {
            if (DelDataStartMonthDate > DelDataEndMonthDate)
            {
                mainVM.Toast("时间范围选择错误", Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
                return;
            }

            string rangeText = $"{DelDataStartMonthDate:yyyy年MM月} 至 {DelDataEndMonthDate:yyyy年MM月}";
            int dailyCount = 0;
            int hoursCount = 0;
            int sessionCount = 0;
            try
            {
                data.GetClearRangeSummary(DelDataStartMonthDate, DelDataEndMonthDate, out dailyCount, out hoursCount, out sessionCount);
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
                mainVM.Toast("统计删除范围失败", Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
                return;
            }

            string backupTip = IsBackupBeforeDelete
                ? "执行前将自动备份整库到 Data\\Backups 目录并校验完整性。"
                : "未勾选自动备份，删除后将无法通过 Excel 恢复时间轴明细！";

            string message = $"即将删除 {rangeText} 的数据：\n" +
                             $"• 应用每日汇总：{dailyCount} 条\n" +
                             $"• 应用小时汇总：{hoursCount} 条\n" +
                             $"• 时间轴使用片段：{sessionCount} 条\n\n" +
                             backupTip + "\n确认继续执行吗？";

            bool isConfirm = await _uiServicer.ShowConfirmDialogAsync("删除影响预览", message);
            if (isConfirm)
            {
                try
                {
                    string backupPath = null;
                    if (IsBackupBeforeDelete)
                    {
                        backupPath = _database.BackupDatabase();
                    }
                    data.ClearRangeAll(DelDataStartMonthDate, DelDataEndMonthDate);
                    mainVM.Toast(
                        string.IsNullOrEmpty(backupPath) ? "操作已完成" : $"已备份并完成删除（{Path.GetFileName(backupPath)}）",
                        Controls.Window.ToastType.Success);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex.ToString());
                    mainVM.Toast("删除中止：" + ex.Message, Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
                }
            }
        }

        private void OnBackupDatabase(object obj)
        {
            try
            {
                SaveFileDialog dialog = new SaveFileDialog
                {
                    Title = "选择数据库备份保存位置",
                    Filter = "SQLite 数据库 (*.db)|*.db",
                    FileName = $"tai-backup-{DateTime.Now:yyyyMMdd-HHmmss}.db"
                };
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    string savedPath = _database.BackupDatabase(dialog.FileName);
                    mainVM.Toast($"备份完成并校验通过：{Path.GetFileName(savedPath)}", Controls.Window.ToastType.Success);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
                mainVM.Toast("备份失败：" + ex.Message, Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
            }
        }

        private async void OnRestoreDatabase(object obj)
        {
            try
            {
                OpenFileDialog dialog = new OpenFileDialog
                {
                    Title = "选择要恢复的数据库备份文件",
                    Filter = "SQLite 数据库 (*.db)|*.db|所有文件 (*.*)|*.*"
                };
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                bool isConfirm = await _uiServicer.ShowConfirmDialogAsync(
                    "恢复数据库确认",
                    $"即将使用 {Path.GetFileName(dialog.FileName)} 覆盖当前本地数据库。\n覆盖前会自动备份当前库到 Data\\Backups 目录。\n恢复完成后请重启 Tai 以刷新全部缓存，确认继续吗？");

                if (!isConfirm)
                {
                    return;
                }

                bool wasPaused = _main.IsPaused;
                if (!wasPaused)
                {
                    _main.Pause();
                }

                try
                {
                    string safetyPath = _database.RestoreDatabase(dialog.FileName);
                    mainVM.Toast($"恢复完成，原库已备份为 {Path.GetFileName(safetyPath)}，请重启 Tai 生效", Controls.Window.ToastType.Success);
                }
                catch
                {
                    if (!wasPaused)
                    {
                        _main.Resume();
                    }
                    throw;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
                mainVM.Toast("恢复失败：" + ex.Message, Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
            }
        }

        private void OnExportData(object obj)
        {
            try
            {
                FolderBrowserDialog dialog = new FolderBrowserDialog();
                dialog.Description = "请选择导出位置";
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    data.ExportToExcel(dialog.SelectedPath, ExportDataStartMonthDate, ExportDataEndMonthDate);
                    mainVM.Toast("导出数据完成", Controls.Window.ToastType.Success);
                }
            }
            catch (Exception ec)
            {
                Logger.Error(ec.ToString());
                mainVM.Toast("导出数据失败", Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
            }
        }
    }
}
