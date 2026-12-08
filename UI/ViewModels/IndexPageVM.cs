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
        // 低刺眼度协调色板（5色 + 柔和中性灰“其他”），去除高饱和彩虹感
        private static readonly string[] AppUsagePieColors =
        {
            "#3B5BDB", "#2B8A9E", "#2F9E7E", "#D9822B", "#6C5CE7"
        };
        private const string OtherSliceColor = "#CBD5E1";
        private const string PrimaryBarColor = "#3B5BDB";
        private const string SecondaryBarColor = "#64748B";
        public Command ToDetailCommand { get; set; }
        public Command OpenAppModelCommand { get; set; }
        public Command GotoAllAppsCommand { get; set; }
        public Command RefreshCommand { get; set; }
        public Command PreviousPeriodCommand { get; set; }
        public Command NextPeriodCommand { get; set; }
        public Command TodayCommand { get; set; }
        public Command OpenCategoryCommand { get; set; }
        private readonly IData data;
        private readonly MainViewModel main;
        private readonly IMain mainServicer;
        private readonly IAppContextMenuServicer appContextMenuServicer;
        private readonly IInputServicer inputServicer;
        private readonly IAppConfig appConfig;
        private readonly IWebData _webData;
        private readonly IWebSiteContextMenuServicer _webSiteContextMenu;
        private readonly ICategorys _categorys;
        private readonly IAppData _appData;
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
            IWebSiteContextMenuServicer webSiteContext_,
            ICategorys categorys_,
            IAppData appData_)
        {
            this.data = data;
            this.main = main;
            this.mainServicer = mainServicer;
            this.appContextMenuServicer = appContextMenuServicer;
            this.inputServicer = inputServicer;
            this.appConfig = appConfig;
            _webData = webData_;
            _webSiteContextMenu = webSiteContext_;
            _categorys = categorys_;
            _appData = appData_;

            ToDetailCommand = new Command(new Action<object>(OnTodetailCommand));
            OpenAppModelCommand = new Command(obj =>
            {
                var app = obj as AppModel;
                if (app == null) return;
                main.Data = app;
                main.Uri = nameof(DetailPage);
            });
            GotoAllAppsCommand = new Command(_ =>
            {
                main.Uri = nameof(DataPage);
            });
            RefreshCommand = new Command(new Action<object>(OnRefreshCommand));
            PreviousPeriodCommand = new Command(_ => ShiftPeriod(-1));
            NextPeriodCommand = new Command(_ => ShiftPeriod(1));
            TodayCommand = new Command(_ =>
            {
                DateTime today = DateTime.Now.Date;
                if (TabbarSelectedIndex == 0) Date = today;
                else if (TabbarSelectedIndex == 1) WeekDate = today;
                else if (TabbarSelectedIndex == 2) MonthDate = today;
                else if (TabbarSelectedIndex == 3) YearDate = today;
            });
            OpenCategoryCommand = new Command(obj =>
            {
                if (!(obj is int catId) || catId <= 0) return;
                var cat = _categorys.GetCategory(catId);
                if (cat == null) return;
                main.Data = new UI.Models.Category.CategoryModel
                {
                    Data = cat,
                    Count = _appData.GetAppsByCategoryID(cat.ID).Count
                };
                main.Uri = nameof(CategoryAppListPage);
            });

            main.OnWindowActivated += Main_OnWindowActivated;
            Init();
        }

        private void Main_OnWindowActivated(object sender, EventArgs e)
        {
            DateTime today = DateTime.Now.Date;
            bool isViewingCurrent =
                (TabbarSelectedIndex == 0 && Date.Date == today) ||
                (TabbarSelectedIndex == 1 && SharedDateSelection.WeekRange(WeekDate)[1] >= today) ||
                (TabbarSelectedIndex == 2 && MonthDate.Year == today.Year && MonthDate.Month == today.Month) ||
                (TabbarSelectedIndex == 3 && YearDate.Year == today.Year);
            if (isViewingCurrent)
            {
                LoadData();
            }
        }

        private void ShiftPeriod(int delta)
        {
            DateTime today = DateTime.Now.Date;
            if (TabbarSelectedIndex == 0)
            {
                DateTime target = Date.Date.AddDays(delta);
                if (delta < 0 || target <= today) Date = target;
            }
            else if (TabbarSelectedIndex == 1)
            {
                DateTime target = WeekDate.Date.AddDays(delta * 7);
                if (delta < 0 || SharedDateSelection.WeekRange(target)[0] <= today) WeekDate = target;
            }
            else if (TabbarSelectedIndex == 2)
            {
                DateTime target = MonthDate.Date.AddMonths(delta);
                if (delta < 0 || new DateTime(target.Year, target.Month, 1) <= new DateTime(today.Year, today.Month, 1)) MonthDate = target;
            }
            else if (TabbarSelectedIndex == 3)
            {
                DateTime target = YearDate.Date.AddYears(delta);
                if (delta < 0 || target.Year <= today.Year) YearDate = target;
            }
        }

        private void OnRefreshCommand(object obj)
        {
            LoadData();
        }

        public override void Dispose()
        {
            PropertyChanged -= IndexPageVM_PropertyChanged;
            inputServicer.OnKeyUpInput -= InputServicer_OnKeyUpInput;
            main.OnWindowActivated -= Main_OnWindowActivated;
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
            int periodIndex = TabbarSelectedIndex;
            DateTime[] dateRange = GetSelectedDateRange();
            UsagePieTitle = "应用使用分布";
            IsLoading = true;
            HasError = false;
            LoadErrorText = string.Empty;

            Task.Run(() =>
            {
                try
                {
                    var rawLogs = data.GetDateRangelogList(dateRange[0], dateRange[1]).ToList();
                    var usageData = MapToChartsData(rawLogs);
                    double totalSeconds = usageData.Sum(m => m.Value);

                    // 1. 计算最活跃时段/日期/月份（不再构建未绑定的柱状图集合）
                    BuildActivityBars(periodIndex, dateRange, out string peakText);

                    // 2. 计算上一周期环比（本周未结束时按已过天数对齐比较）
                    ComputePeriodDelta(periodIndex, dateRange, totalSeconds, out string deltaText, out string deltaColor);

                    // 3. 构建“最常使用”排行榜（Top 8）：进度条与百分比统一以周期总时长为分母，色调克制统一
                    string accentHex = !string.IsNullOrEmpty(StateData.ThemeColor) ? StateData.ThemeColor : PrimaryBarColor;
                    var ranked = new List<RankedAppItem>();
                    for (int i = 0; i < Math.Min(8, usageData.Count); i++)
                    {
                        var item = usageData[i];
                        var log = item.Data as DailyLogModel;
                        double ratio = totalSeconds > 0 ? Math.Min(1.0, Math.Max(0.0, item.Value / totalSeconds)) : 0;
                        double pct = ratio * 100.0;
                        ranked.Add(new RankedAppItem
                        {
                            App = log?.AppModel,
                            Name = item.Name,
                            IconFile = log?.AppModel?.IconFile ?? item.Icon,
                            DurationText = Time.ToString((int)item.Value),
                            PercentText = $"{pct:0.0}%",
                            ProgressRatio = ratio,
                            BarColor = i < 3 ? accentHex : SecondaryBarColor
                        });
                    }

                    // 4. 构建分类占比（超过 5 项时合并为“其他分类”）
                    var allCatGroups = rawLogs
                        .GroupBy(m => new
                        {
                            CategoryID = m.AppModel?.Category != null ? m.AppModel.Category.ID : 0,
                            Name = m.AppModel?.Category != null ? m.AppModel.Category.Name : "未分类",
                            Color = !string.IsNullOrEmpty(m.AppModel?.Category?.Color) ? m.AppModel.Category.Color : "#94A3B8"
                        })
                        .Select(g => new { g.Key.CategoryID, g.Key.Name, g.Key.Color, Total = g.Sum(x => x.Time) })
                        .Where(g => g.Total > 0)
                        .OrderByDescending(g => g.Total)
                        .ToList();

                    var catSummaries = new List<CategorySummaryItem>();
                    int maxCats = allCatGroups.Count > 6 ? 5 : allCatGroups.Count;
                    for (int i = 0; i < maxCats; i++)
                    {
                        var g = allCatGroups[i];
                        double pct = totalSeconds > 0 ? g.Total / totalSeconds * 100.0 : 0;
                        catSummaries.Add(new CategorySummaryItem
                        {
                            CategoryID = g.CategoryID,
                            Name = g.Name,
                            Color = g.Color,
                            SummaryText = $"{Math.Round(pct, 0)}% · {Time.ToString(g.Total)}"
                        });
                    }
                    if (allCatGroups.Count > maxCats)
                    {
                        int restTotal = allCatGroups.Skip(maxCats).Sum(g => g.Total);
                        double pct = totalSeconds > 0 ? restTotal / totalSeconds * 100.0 : 0;
                        catSummaries.Add(new CategorySummaryItem
                        {
                            Name = $"其他 {allCatGroups.Count - maxCats} 个分类",
                            Color = "#94A3B8",
                            SummaryText = $"{Math.Round(pct, 0)}% · {Time.ToString(restTotal)}"
                        });
                    }

                    // 5. 专注摘要
                    string primaryName = ranked.Count > 0 ? ranked[0].Name : "暂无记录";
                    string primarySub = ranked.Count > 0 ? $"{ranked[0].DurationText} · 占 {ranked[0].PercentText}" : "当前周期还没有应用记录";
                    string focusInsight = ranked.Count > 0 ? $"{ranked[0].Name} · {ranked[0].DurationText}（{ranked[0].PercentText}）" : "暂无记录";

                    if (version != _loadVersion)
                    {
                        return;
                    }

                    WeekData = usageData;
                    AppUsagePieData = BuildAppUsagePieData(usageData);
                    UsageTotalTime = totalSeconds > 0 ? Time.ToString((int)totalSeconds) : "0 分钟";
                    PeriodDeltaText = deltaText;
                    PeriodDeltaColor = deltaColor;
                    PrimaryAppName = primaryName;
                    PrimaryAppSubtext = primarySub;
                    ActiveAppCountText = $"{usageData.Count} 个应用";
                    PeakSlotText = peakText;
                    TopRankedApps = ranked;
                    CategorySummaries = catSummaries;
                    FocusInsightText = focusInsight;
                    HasData = usageData.Count > 0;
                    HasError = false;
                    IsLoading = false;
                }
                catch (Exception ex)
                {
                    Logger.Error("IndexPageVM LoadData error: " + ex);
                    if (version != _loadVersion) return;
                    HasError = true;
                    HasData = false;
                    LoadErrorText = "读取本地统计数据失败，请点击重试。";
                    IsLoading = false;
                }
            });
        }

        private void ComputePeriodDelta(int periodIndex, DateTime[] currentRange, double currentSeconds, out string deltaText, out string deltaColor)
        {
            deltaText = string.Empty;
            deltaColor = "#526071";
            try
            {
                DateTime prevStart, prevEnd;
                string label;
                DateTime today = DateTime.Now.Date;

                if (periodIndex == 0)
                {
                    prevStart = currentRange[0].AddDays(-1);
                    prevEnd = prevStart;
                    label = "较前一日";
                }
                else if (periodIndex == 1)
                {
                    prevStart = currentRange[0].AddDays(-7);
                    int elapsedDays = currentRange[1] > today && currentRange[0] <= today
                        ? Math.Max(0, (int)(today - currentRange[0]).TotalDays)
                        : 6;
                    prevEnd = prevStart.AddDays(elapsedDays);
                    label = currentRange[1] > today && currentRange[0] <= today ? "较上周同期" : "较上一周";
                }
                else if (periodIndex == 2)
                {
                    prevStart = currentRange[0].AddMonths(-1);
                    int daysInPrev = DateTime.DaysInMonth(prevStart.Year, prevStart.Month);
                    int elapsedDays = currentRange[1] > today && currentRange[0] <= today
                        ? Math.Min(daysInPrev - 1, Math.Max(0, (int)(today - currentRange[0]).TotalDays))
                        : daysInPrev - 1;
                    prevEnd = prevStart.AddDays(elapsedDays);
                    label = currentRange[1] > today && currentRange[0] <= today ? "较上月同期" : "较上一月";
                }
                else
                {
                    prevStart = currentRange[0].AddYears(-1);
                    prevEnd = currentRange[1].AddYears(-1);
                    label = "较上一年";
                }

                double prevSeconds = data.GetRangeTotalData(prevStart, prevEnd).Sum();
                if (prevSeconds <= 0)
                {
                    deltaText = currentSeconds > 0 ? $"{label} · 无基线" : "暂无对比数据";
                    return;
                }

                double diffSec = currentSeconds - prevSeconds;
                double pct = diffSec / prevSeconds * 100.0;
                if (Math.Abs(pct) < 0.5)
                {
                    deltaText = $"{label} 持平";
                }
                else if (diffSec > 0)
                {
                    deltaText = $"{label} +{pct:0.0}%（+{Time.ToString((int)Math.Round(diffSec))}）";
                    deltaColor = "#B45309";
                }
                else
                {
                    deltaText = $"{label} {pct:0.0}%（-{Time.ToString((int)Math.Round(-diffSec))}）";
                    deltaColor = "#047857";
                }
            }
            catch
            {
                deltaText = string.Empty;
            }
        }

        private List<ActivityBarItem> BuildActivityBars(int periodIndex, DateTime[] dateRange, out string peakText)
        {
            var bars = new List<ActivityBarItem>();
            peakText = "最活跃时段：暂无";

            if (periodIndex == 0)
            {
                // 按天：24 小时柱状图
                var hourly = data.GetCategoryHoursData(dateRange[0]);
                double[] values = new double[24];
                if (hourly != null)
                {
                    foreach (var cat in hourly)
                    {
                        if (cat.Values == null) continue;
                        for (int h = 0; h < Math.Min(24, cat.Values.Length); h++)
                        {
                            values[h] += cat.Values[h];
                        }
                    }
                }
                double maxVal = values.Max();
                int peakHour = maxVal > 0 ? Array.IndexOf(values, maxVal) : -1;
                if (peakHour >= 0)
                {
                    peakText = $"峰值 {peakHour:00}:00-{(peakHour + 1) % 24:00}:00（{Time.ToString((int)maxVal)}）";
                }
                for (int h = 0; h < 24; h++)
                {
                    double height = maxVal > 0 ? Math.Max(4, values[h] / maxVal * 96.0) : 4;
                    string color = values[h] <= 0 ? "#E9EEF5" : (h == peakHour ? "#3B5BDB" : "#91A7FF");
                    bars.Add(new ActivityBarItem
                    {
                        Label = h % 3 == 0 ? h.ToString() : string.Empty,
                        TooltipText = $"{h:00}:00 - {(h + 1) % 24:00}:00：{Time.ToString((int)values[h])}",
                        BarHeight = height,
                        BarColor = color
                    });
                }
                return bars;
            }

            if (periodIndex == 3)
            {
                // 按年：12 个月柱状图
                var yearly = data.GetCategoryYearData(dateRange[0]);
                double[] values = new double[12];
                if (yearly != null)
                {
                    foreach (var cat in yearly)
                    {
                        if (cat.Values == null) continue;
                        for (int m = 0; m < Math.Min(12, cat.Values.Length); m++)
                        {
                            values[m] += cat.Values[m];
                        }
                    }
                }
                double maxVal = values.Max();
                int peakIdx = maxVal > 0 ? Array.IndexOf(values, maxVal) : -1;
                if (peakIdx >= 0)
                {
                    peakText = $"峰值 {peakIdx + 1}月（{Time.ToString((int)maxVal)}）";
                }
                for (int m = 0; m < 12; m++)
                {
                    double height = maxVal > 0 ? Math.Max(4, values[m] / maxVal * 96.0) : 4;
                    string color = values[m] <= 0 ? "#E9EEF5" : (m == peakIdx ? "#3B5BDB" : "#91A7FF");
                    bars.Add(new ActivityBarItem
                    {
                        Label = (m + 1) + "月",
                        TooltipText = $"{m + 1}月：{Time.ToString((int)values[m])}",
                        BarHeight = height,
                        BarColor = color
                    });
                }
                return bars;
            }

            // 按周 / 按月：区间按天柱状图
            var rangeData = data.GetCategoryRangeData(dateRange[0], dateRange[1]);
            int days = Math.Max(1, (int)(dateRange[1].Date - dateRange[0].Date).TotalDays + 1);
            double[] dayValues = new double[days];
            if (rangeData != null)
            {
                foreach (var cat in rangeData)
                {
                    if (cat.Values == null) continue;
                    for (int d = 0; d < Math.Min(days, cat.Values.Length); d++)
                    {
                        dayValues[d] += cat.Values[d];
                    }
                }
            }
            double maxDay = dayValues.Max();
            int peakDay = maxDay > 0 ? Array.IndexOf(dayValues, maxDay) : -1;
            if (peakDay >= 0)
            {
                DateTime pd = dateRange[0].Date.AddDays(peakDay);
                peakText = $"峰值 {pd:MM月dd日}（{Time.ToString((int)maxDay)}）";
            }
            int labelStep = days <= 10 ? 1 : 5;
            for (int d = 0; d < days; d++)
            {
                DateTime cur = dateRange[0].Date.AddDays(d);
                double height = maxDay > 0 ? Math.Max(4, dayValues[d] / maxDay * 96.0) : 4;
                string color = dayValues[d] <= 0 ? "#E9EEF5" : (d == peakDay ? "#3B5BDB" : "#91A7FF");
                bars.Add(new ActivityBarItem
                {
                    Label = (d % labelStep == 0 || d == days - 1) ? cur.ToString("dd") : string.Empty,
                    TooltipText = $"{cur:MM月dd日}：{Time.ToString((int)dayValues[d])}",
                    BarHeight = height,
                    BarColor = color
                });
            }
            return bars;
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
            // 严格控制圆环图最多 6 块（Top 5 + 其余合并），保证高可读性与克制色彩
            int namedCount = source.Count > 6 ? 5 : source.Count;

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
                    Color = i < AppUsagePieColors.Length ? AppUsagePieColors[i] : OtherSliceColor
                });
            }

            if (source.Count > namedCount)
            {
                double otherValue = source.Skip(namedCount).Sum(m => m.Value);
                string otherName = "其他 " + (source.Count - namedCount) + " 个应用";
                string timeText = Time.ToString((int)otherValue);
                result.Add(new ChartsDataModel()
                {
                    Name = otherName,
                    Value = otherValue,
                    Tag = timeText,
                    PopupText = otherName + " " + timeText,
                    Color = OtherSliceColor
                });
            }

            return result;
        }
        #endregion
        #endregion
    }
}
