using Core.Servicers.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UI.Controls;
using UI.Controls.Base;
using UI.Controls.Navigation.Models;
using UI.Controls.Window;
using UI.Models;
using UI.Views;

namespace UI.ViewModels
{
    public class MainViewModel : MainWindowModel
    {
        private readonly IServiceProvider serviceProvider;
        private readonly IAppConfig appConfig;
        private readonly IMain _main;
        public Command OnSelectedCommand { get; set; }
        public Command GotoPageCommand { get; set; }
        public Command TogglePauseCommand { get; set; }
        public event EventHandler OnWindowActivated;

        private DateTime _lastActivatedRefresh = DateTime.MinValue;
        public void NotifyWindowActivated()
        {
            if ((DateTime.Now - _lastActivatedRefresh).TotalSeconds < 3) return;
            _lastActivatedRefresh = DateTime.Now;
            OnWindowActivated?.Invoke(this, EventArgs.Empty);
        }

        private string[] pages = { nameof(IndexPage), nameof(TimelinePage), nameof(ChartPage), nameof(DataPage), nameof(CategoryPage) };
        public MainViewModel(
            IServiceProvider serviceProvider,
            IAppConfig appConfig,
            IMain main
            )
        {
            this.serviceProvider = serviceProvider;
            this.appConfig = appConfig;
            _main = main;

            ServiceProvider = serviceProvider;

            OnSelectedCommand = new Command(new Action<object>(OnSelectedCommandHandle));
            GotoPageCommand = new Command(new Action<object>(OnGotoPageCommand));
            TogglePauseCommand = new Command(_ =>
            {
                if (_main.IsPaused) _main.Resume();
                else _main.Pause();
            });

            _main.OnPauseStateChanged += (s, e) => SyncPauseBadge();
            SyncPauseBadge();

            Items = new System.Collections.ObjectModel.ObservableCollection<Controls.Navigation.Models.NavigationItemModel>();

            PropertyChanged += MainViewModel_PropertyChanged;

            InitNavigation();
        }

        private void SyncPauseBadge()
        {
            bool paused = _main.IsPaused;
            bool sleeping = _main.IsSleeping;
            IsPaused = paused;
            if (paused)
            {
                PauseStatusText = "已暂停";
                PauseBadgeBg = "#FEF2F2";
                PauseBadgeFg = "#DC2626";
            }
            else if (sleeping)
            {
                PauseStatusText = "空闲暂挂";
                PauseBadgeBg = "#FFFBEB";
                PauseBadgeFg = "#B45309";
            }
            else
            {
                PauseStatusText = "统计中";
                PauseBadgeBg = "#ECFDF5";
                PauseBadgeFg = "#047857";
            }
        }

        private void MainViewModel_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Uri))
            {
                if (Uri == nameof(IndexPage))
                {
                    Data = null;
                }
                IsSettingsActive = Uri == nameof(SettingPage);
                if (IsSettingsActive)
                {
                    NavSelectedItem = null;
                }
                else
                {
                    var matched = Items?.FirstOrDefault(m => m.Uri == Uri);
                    if (matched != null && NavSelectedItem != matched)
                    {
                        NavSelectedItem = matched;
                    }
                }
            }
        }

        public void LoadDefaultPage()
        {
            int startPageIndex = appConfig.GetConfig().General.StartPage;
            if (startPageIndex < 0 || startPageIndex >= Items.Count)
            {
                startPageIndex = 0;
            }
            NavSelectedItem = Items[startPageIndex];
            Uri = NavSelectedItem.Uri;
        }


        private void OnGotoPageCommand(object obj)
        {
            Uri = obj.ToString();
        }

        private void OnSelectedCommandHandle(object obj)
        {
            if (NavSelectedItem != null && !string.IsNullOrEmpty(NavSelectedItem.Uri))
            {
                Uri = NavSelectedItem.Uri;
            }
        }

        private void InitNavigation()
        {
            IndexUriList = new List<string>();
            IndexUriList.AddRange(pages);

            Items.Add(new Controls.Navigation.Models.NavigationItemModel()
            {
                UnSelectedIcon = Controls.Base.IconTypes.Home,
                SelectedIcon = IconTypes.HomeSolid,
                Title = "概览",
                Uri = nameof(IndexPage),
                ID = -1

            });
            Items.Add(new Controls.Navigation.Models.NavigationItemModel()
            {
                UnSelectedIcon = Controls.Base.IconTypes.History,
                SelectedIcon = IconTypes.SetHistoryStatus,
                Title = "时间轴",
                ID = 1,
                Uri = nameof(TimelinePage),

            });
            Items.Add(new Controls.Navigation.Models.NavigationItemModel()
            {
                UnSelectedIcon = Controls.Base.IconTypes.ZeroBars,
                SelectedIcon = IconTypes.FourBars,
                Title = "统计",
                ID = 2,
                Uri = nameof(ChartPage),

            });
            Items.Add(new Controls.Navigation.Models.NavigationItemModel()
            {
                UnSelectedIcon = Controls.Base.IconTypes.Calendar,
                SelectedIcon = IconTypes.CalendarSolid,
                Title = "应用列表",
                ID = 3,
                Uri = nameof(DataPage),

            });
            Items.Add(new Controls.Navigation.Models.NavigationItemModel()
            {
                UnSelectedIcon = Controls.Base.IconTypes.EndPoint,
                SelectedIcon = IconTypes.EndPointSolid,
                Title = "分类",
                ID = 4,
                Uri = nameof(CategoryPage),

            });
        }

        public void Toast(string content, ToastType type = ToastType.Info, IconTypes icon = IconTypes.Accept)
        {
            ToastContent = content;
            ToastIcon = icon;
            ToastType = type;
            IsShowToast = true;

        }

        /// <summary>
        /// 显示一条错误的提醒消息
        /// </summary>
        /// <param name="message_">消息内容</param>
        public void Error(string message_)
        {
            Toast(message_, ToastType.Error, IconTypes.Error);
        }
        /// <summary>
        /// 显示一条普通提醒消息
        /// </summary>
        /// <param name="message_">消息内容</param>
        public void Info(string message_)
        {
            Toast(message_, ToastType.Info, IconTypes.Info);
        }
        /// <summary>
        /// 显示一条成功的提醒消息
        /// </summary>
        /// <param name="message_">消息内容</param>
        public void Success(string message_)
        {
            Toast(message_, ToastType.Success, IconTypes.Accept);
        }
    }
}
