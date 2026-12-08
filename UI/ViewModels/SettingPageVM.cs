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
        private readonly IAppData _appData;
        private readonly ICategorys _categorys;
        public Command OpenURL { get; set; }
        public Command CheckUpdate { get; set; }
        public Command DelDataCommand { get; set; }
        public Command ExportDataCommand { get; set; }
        public Command TestIgnoreUrlCommand { get; set; }
        public Command BackupDatabaseCommand { get; set; }
        public Command RestoreDatabaseCommand { get; set; }
        public Command ExportMigrationCommand { get; set; }
        public Command ImportMigrationCommand { get; set; }

        public SettingPageVM(IAppConfig appConfig, MainViewModel mainVM, IData data, IWebData webData, IUIServicer uiServicer_, IWebFilter webFilter_, IDatabase database_, IMain main_, IAppData appData_, ICategorys categorys_)
        {
            this.appConfig = appConfig;
            this.mainVM = mainVM;
            this.data = data;
            _webData = webData;
            _uiServicer = uiServicer_;
            _webFilter = webFilter_;
            _database = database_;
            _main = main_;
            _appData = appData_;
            _categorys = categorys_;

            OpenURL = new Command(new Action<object>(OnOpenURL));
            CheckUpdate = new Command(new Action<object>(OnCheckUpdate));
            DelDataCommand = new Command(new Action<object>(OnDelData));
            ExportDataCommand = new Command(new Action<object>(OnExportData));
            TestIgnoreUrlCommand = new Command(new Action<object>(OnTestIgnoreUrl));
            BackupDatabaseCommand = new Command(new Action<object>(OnBackupDatabase));
            RestoreDatabaseCommand = new Command(new Action<object>(OnRestoreDatabase));
            ExportMigrationCommand = new Command(new Action<object>(OnExportMigration));
            ImportMigrationCommand = new Command(new Action<object>(OnImportMigration));

            Init();
        }



        private void OnCheckUpdate(object obj)
        {
            try
            {
                // 本分支禁用上游 Updater.exe 自动覆盖，直接打开本分支 Releases 页面手动核对版本
                Process.Start(new ProcessStartInfo("https://github.com/Poki-rainbow/Tai/releases") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Error(ex.Message);
                mainVM.Toast("无法打开发布页，请手动访问 GitHub Releases", Controls.Window.ToastType.Error, Controls.Base.IconTypes.None);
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
                    string backupPath = await Task.Run(() =>
                    {
                        string path = null;
                        if (IsBackupBeforeDelete)
                        {
                            path = _database.BackupDatabase();
                        }
                        data.ClearRangeAll(DelDataStartMonthDate, DelDataEndMonthDate);
                        _appData.Load();
                        return path;
                    });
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

        private async void OnBackupDatabase(object obj)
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
                    string filePath = dialog.FileName;
                    string savedPath = await Task.Run(() => _database.BackupDatabase(filePath));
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
                    $"即将使用 {Path.GetFileName(dialog.FileName)} 覆盖当前本地数据库。\n覆盖前会自动备份当前库到 Data\\Backups 目录，并等待在途写入完成后安全替换，确认继续吗？");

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
                    // 排空所有在途异步时长写入，确保不会有旧会话回写进恢复后的数据库
                    await _main.FlushPendingWritesAsync();
                    string selectedPath = dialog.FileName;
                    string safetyPath = await Task.Run(() =>
                    {
                        string backup = _database.RestoreDatabase(selectedPath);
                        _appData.Load();
                        _categorys.Load();
                        return backup;
                    });
                    if (!wasPaused)
                    {
                        _main.Resume();
                    }
                    mainVM.Toast($"恢复完成并已刷新缓存（原库已备份为 {Path.GetFileName(safetyPath)}）", Controls.Window.ToastType.Success);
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

        private async void OnExportMigration(object obj)
        {
            try
            {
                SaveFileDialog dialog = new SaveFileDialog
                {
                    Title = "导出换机迁移包",
                    Filter = "Tai 迁移包 (*.zip)|*.zip",
                    FileName = $"tai-migration-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
                };
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    string targetZip = dialog.FileName;
                    string savedPath = await Task.Run(() => _database.ExportMigrationPackage(targetZip));
                    mainVM.Toast($"迁移包导出完成：{Path.GetFileName(savedPath)}", Controls.Window.ToastType.Success);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
                mainVM.Toast("导出迁移包失败：" + ex.Message, Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
            }
        }

        private async void OnImportMigration(object obj)
        {
            try
            {
                OpenFileDialog dialog = new OpenFileDialog
                {
                    Title = "选择要导入的 Tai 迁移包",
                    Filter = "Tai 迁移包 (*.zip)|*.zip"
                };
                if (dialog.ShowDialog() != DialogResult.OK) return;

                bool isConfirm = await _uiServicer.ShowConfirmDialogAsync(
                    "导入换机迁移包",
                    $"即将从 {Path.GetFileName(dialog.FileName)} 恢复数据库、配置与应用图标。\n导入前会自动排空在途写入并备份本机现有数据，确认继续吗？");
                if (!isConfirm) return;

                bool wasPaused = _main.IsPaused;
                if (!wasPaused) _main.Pause();

                try
                {
                    await _main.FlushPendingWritesAsync();
                    string selectedZip = dialog.FileName;
                    string safetyPath = await Task.Run(() =>
                    {
                        string backup = _database.ImportMigrationPackage(selectedZip);
                        appConfig.Load();
                        _appData.Load();
                        _categorys.Load();
                        return backup;
                    });
                    if (!wasPaused) _main.Resume();
                    mainVM.Toast($"迁移包导入完成并已刷新缓存（原库已备份为 {Path.GetFileName(safetyPath)}）", Controls.Window.ToastType.Success);
                }
                catch
                {
                    if (!wasPaused) _main.Resume();
                    throw;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex.ToString());
                mainVM.Toast("导入迁移包失败：" + ex.Message, Controls.Window.ToastType.Error, Controls.Base.IconTypes.IncidentTriangle);
            }
        }

        private async void OnExportData(object obj)
        {
            try
            {
                FolderBrowserDialog dialog = new FolderBrowserDialog();
                dialog.Description = "请选择导出位置";
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    string selectedPath = dialog.SelectedPath;
                    DateTime startMonth = ExportDataStartMonthDate;
                    DateTime endMonth = ExportDataEndMonthDate;
                    await Task.Run(() => data.ExportToExcel(selectedPath, startMonth, endMonth));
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
