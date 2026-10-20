using Core.Librarys;
using Core.Librarys.Image;
using Core.Models;
using Core.Models.Db;
using Core.Servicers.Interfaces;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using UI.Controls;
using UI.Controls.Charts.Model;
using UI.Controls.Select;
using UI.Models;
using UI.Servicers;
using UI.Views;

namespace UI.ViewModels
{
    public class IndexPageVM : IndexPageModel
    {
        private static readonly string[] AppUsagePieColors =
        {
            "#4F6FDC", "#A9D825", "#51546D", "#FF934A", "#16A7CE",
            "#FFC400", "#F45B85", "#7856B5", "#42BE9C", "#9AA0A6"
        };
        public Command ToDetailCommand { get; set; }
        public Command RefreshCommand { get; set; }
        private readonly IData data;
        private readonly MainViewModel main;
        private readonly IMain mainServicer;
        private readonly IAppContextMenuServicer appContextMenuServicer;
        private readonly IInputServicer inputServicer;
        private readonly IAppConfig appConfig;
        private readonly IWebData _webData;
        private readonly IWebSiteContextMenuServicer _webSiteContextMenu;
        private int _loadVersion;
        public List<SelectItemModel> MoreTypeOptions { get; set; }
        public IndexPageVM(
            IData data,
            MainViewModel main,
            IMain mainServicer,
            IAppContextMenuServicer appContextMenuServicer,
            IInputServicer inputServicer,
            IAppConfig appConfig,
            IWebData webData_,
            IWebSiteContextMenuServicer webSiteContext_)
        {
            this.data = data;
            this.main = main;
            this.mainServicer = mainServicer;
            this.appContextMenuServicer = appContextMenuServicer;
            this.inputServicer = inputServicer;
            this.appConfig = appConfig;
            _webData = webData_;
            _webSiteContextMenu = webSiteContext_;

            ToDetailCommand = new Command(new Action<object>(OnTodetailCommand));
            RefreshCommand = new Command(new Action<object>(OnRefreshCommand));

            Init();
        }

        private void OnRefreshCommand(object obj)
        {
            LoadData();
        }

        public override void Dispose()
        {
            PropertyChanged -= IndexPageVM_PropertyChanged;
            base.Dispose();
        }

        private void Init()
        {
            AppUsagePieData = new List<ChartsDataModel>();
            TabbarData = new System.Collections.ObjectModel.ObservableCollection<string>()
            {
                "按天","按周","按月","按年"
            };

            WeekOptions = new List<SelectItemModel>()
            {
                new SelectItemModel() { Id = 0, Name = "本周" },
                new SelectItemModel() { Id = 1, Name = "上周" }
            };
            ShowType = ShowTypeOptions[0];
            SelectedWeek = WeekOptions[0];
            Date = SharedDateSelection.Date;
            MonthDate = SharedDateSelection.Date;
            YearDate = SharedDateSelection.Date;
            TabbarSelectedIndex = SharedDateSelection.Period;
            AppContextMenu = appContextMenuServicer.GetContextMenu();
            WebSiteContextMenu = _webSiteContextMenu.GetContextMenu();
            PropertyChanged += IndexPageVM_PropertyChanged;
            inputServicer.OnKeyUpInput += InputServicer_OnKeyUpInput;

            LoadData();

            MoreTypeOptions = new List<SelectItemModel>()
            {
                new SelectItemModel()
                {
                    Id=0,
                    Name="应用"
                },
                new SelectItemModel()
                {
                    Id=1,
                    Name="网站"
                }
            };
            MoreType = MoreTypeOptions[0];
        }

        private void InputServicer_OnKeyUpInput(object sender, System.Windows.Forms.Keys key)
        {
            if (key == System.Windows.Forms.Keys.F5)
            {
                //  重新加载数据
                LoadData();
            }
        }

        private void OnTodetailCommand(object obj)
        {
            var data = obj as ChartsDataModel;

            if (data != null)
            {
                if (data.Data is DailyLogModel)
                {
                    var model = data.Data as DailyLogModel;
                    if (model != null && model.AppModel != null)
                    {
                        main.Data = model.AppModel;
                        main.Uri = nameof(DetailPage);
                    }
                }
                else if (data.Data is WebSiteModel)
                {
                    main.Data = data.Data;
                    main.Uri = nameof(WebSiteDetailPage);
                }

            }
        }

        private void IndexPageVM_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (SharedDateSelection.IsApplying) return;
            if (e.PropertyName == nameof(TabbarSelectedIndex)
                || e.PropertyName == nameof(ShowType)
                || e.PropertyName == nameof(Date)
                || e.PropertyName == nameof(WeekDate)
                || e.PropertyName == nameof(MonthDate)
                || e.PropertyName == nameof(YearDate))
            {
                LoadData();
            }
        }

        #region 读取数据

        private void LoadData()
        {
            int version = ++_loadVersion;
            int showTypeId = ShowType?.Id ?? 0;
            DateTime[] dateRange = GetSelectedDateRange();
            UsagePieTitle = showTypeId == 0 ? "应用使用占比" : "网站使用占比";
            IsLoading = true;

            Task.Run(() =>
            {
                List<ChartsDataModel> usageData = showTypeId == 0
                    ? MapToChartsData(data.GetDateRangelogList(dateRange[0], dateRange[1]))
                    : MapToChartsData(_webData.GetDateRangeWebSiteList(dateRange[0], dateRange[1]));

                if (version != _loadVersion)
                {
                    return;
                }

                WeekData = usageData;
                AppUsagePieData = BuildAppUsagePieData(usageData);
                UsageTotalTime = Time.ToHoursString(usageData.Sum(m => m.Value)) + " 小时";
                IsLoading = false;
            });
        }

        private DateTime[] GetSelectedDateRange()
        {
            if (TabbarSelectedIndex == 1)
            {
                var range = SharedDateSelection.WeekRange(WeekDate);
                WeekDateStr = range[0].ToString("yyyy年MM月dd日") + " 到 " + range[1].ToString("yyyy年MM月dd日");
                UsageTotalLabel = "所选周使用总时间";
                return range;
            }
            if (TabbarSelectedIndex == 2)
            {
                UsageTotalLabel = MonthDate.ToString("yyyy年MM月") + "使用总时间";
                return Time.GetMonthDate(MonthDate);
            }
            if (TabbarSelectedIndex == 3)
            {
                UsageTotalLabel = YearDate.ToString("yyyy年") + "使用总时间";
                return Time.GetYearDate(YearDate);
            }

            UsageTotalLabel = Date.Date == DateTime.Now.Date
                ? "今日使用总时间"
                : Date.ToString("yyyy年MM月dd日") + "使用总时间";
            return new[] { Date.Date, Date.Date };
        }

        #region 今日数据
        private void LoadTodayData()
        {
            IsLoading = true;

            Task.Run(() =>
            {
                var list = data.GetDateRangelogList(DateTime.Now.Date, DateTime.Now.Date);
                var res = MapToChartsData(list);

                IsLoading = false;
                WeekData = res;
                AppUsagePieData = BuildAppUsagePieData(res);
            });
        }

        private void LoadTodayMoreData()
        {
            IsLoading = true;
            Task.Run(() =>
            {
                var appMoreData = data.GetDateRangelogList(DateTime.Now.Date, DateTime.Now.Date, MoreNum, FrequentUseNum);
                var webMoreData = _webData.GetDateRangeWebSiteList(DateTime.Now.Date, DateTime.Now.Date, MoreNum, FrequentUseNum);

                IsLoading = false;
                AppMoreData = MapToChartsData(appMoreData);
                WebMoreData = MapToChartsData(webMoreData);
            });
        }
        #endregion

        #region 本周数据
        private void LoadThisWeekData()
        {
            IsLoading = true;

            Task.Run(() =>
               {
                   var list = data.GetThisWeeklogList();
                   var res = MapToChartsData(list);

                   IsLoading = false;
                   WeekData = res;
                   AppUsagePieData = BuildAppUsagePieData(res);
               });



        }
        private void LoadThisWeekMoreData()
        {
            IsLoading = true;
            Task.Run(() =>
            {
                var week = Time.GetThisWeekDate();
                var appMoreData = data.GetDateRangelogList(week[0], week[1], MoreNum, FrequentUseNum);
                var webMoreData = _webData.GetDateRangeWebSiteList(week[0], week[1], MoreNum, FrequentUseNum);

                IsLoading = false;
                AppMoreData = MapToChartsData(appMoreData);
                WebMoreData = MapToChartsData(webMoreData);
            });
        }
        #endregion

        #region 上周数据
        private void LoadLastWeekData()
        {
            //IsLoading = true;
            //var task = Task.Run(() =>
            // {
            //     var list = data.GetLastWeeklogList();
            //     var res = MapToChartsData(list);
            //     IsLoading = false;
            //     return res;
            // });
            //WeekData = await task;
            IsLoading = true;
            Task.Run(() =>
            {
                var list = data.GetLastWeeklogList();
                var res = MapToChartsData(list);
                IsLoading = false;
                WeekData = res;
            });

        }
        #endregion

        #region 处理数据
        private List<ChartsDataModel> MapToChartsData(IEnumerable<Core.Models.DailyLogModel> list)
        {
            var resData = new List<ChartsDataModel>();

            foreach (var item in list)
            {
                var bindModel = new ChartsDataModel();
                bindModel.Data = item;
                bindModel.Name = !string.IsNullOrEmpty(item.AppModel?.Alias) ? item.AppModel.Alias : string.IsNullOrEmpty(item.AppModel?.Description) ? item.AppModel.Name : item.AppModel.Description;
                bindModel.Value = item.Time;
                bindModel.Tag = Time.ToString(item.Time);
                bindModel.PopupText = item.AppModel?.File;
                bindModel.Icon = item.AppModel?.IconFile;
                bindModel.DateTime = item.Date;
                resData.Add(bindModel);
            }

            return resData;
        }
        private List<ChartsDataModel> MapToChartsData(IEnumerable<Core.Models.Db.WebSiteModel> list)
        {
            var resData = new List<ChartsDataModel>();

            foreach (var item in list)
            {
                var bindModel = new ChartsDataModel();
                bindModel.Data = item;
                bindModel.Name = !string.IsNullOrEmpty(item.Alias) ? item.Alias : item.Title;
                bindModel.Value = item.Duration;
                bindModel.Tag = Time.ToString(item.Duration);
                bindModel.PopupText = item.Domain;
                bindModel.Icon = item.IconFile;
                resData.Add(bindModel);
            }

            return resData;
        }

        private List<ChartsDataModel> BuildAppUsagePieData(List<ChartsDataModel> appUsageData)
        {
            var source = (appUsageData ?? new List<ChartsDataModel>())
                .OrderByDescending(m => m.Value)
                .ToList();
            var result = new List<ChartsDataModel>();
            int namedCount = source.Count > 9 ? 8 : source.Count;

            for (int i = 0; i < namedCount; i++)
            {
                var item = source[i];
                string timeText = Time.ToString((int)item.Value);
                result.Add(new ChartsDataModel()
                {
                    Data = item.Data,
                    Name = item.Name,
                    Value = item.Value,
                    Tag = timeText,
                    PopupText = item.Name + " " + timeText,
                    Icon = item.Icon,
                    Color = AppUsagePieColors[i % AppUsagePieColors.Length]
                });
            }

            if (source.Count > namedCount)
            {
                double otherValue = source.Skip(namedCount).Sum(m => m.Value);
                string otherName = "其他" + (source.Count - namedCount) + "个应用";
                string timeText = Time.ToString((int)otherValue);
                result.Add(new ChartsDataModel()
                {
                    Name = otherName,
                    Value = otherValue,
                    Tag = timeText,
                    PopupText = otherName + " " + timeText,
                    Color = AppUsagePieColors[result.Count % AppUsagePieColors.Length]
                });
            }

            return result;
        }
        #endregion
        #endregion
    }
}
