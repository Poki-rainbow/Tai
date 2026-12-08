using Core.Librarys;
using Core.Servicers.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UI.Controls;
using UI.Controls.Select;
using UI.Models;

namespace UI.ViewModels
{
    public class TimelinePageVM : TimelinePageModel
    {
        // 协调低刺眼度 8 色板，通过 Knuth 乘数散列按 AppID 稳定分配，跨天不变色且减少相邻撞色
        private static readonly string[] Colors =
        {
            "#3B5BDB", "#2B8A9E", "#2F9E7E", "#D9822B", "#6C5CE7", "#C2416C", "#0D9488", "#475569"
        };

        private readonly IData _data;
        private readonly IAppData _appData;
        private readonly MainViewModel _main;
        private int _loadVersion;
        public Command RefreshCommand { get; set; }
        public Command PreviousDayCommand { get; set; }
        public Command TodayCommand { get; set; }
        public Command NextDayCommand { get; set; }

        public Command OpenAppCommand { get; set; }
        public Command SelectSessionCommand { get; set; }
        public Command OpenWebSiteCommand { get; set; }
        public Command CloseHourlyWebSitesCommand { get; set; }
        public Command ToggleAllRecordedCommand { get; set; }

        public TimelinePageVM(IData data, MainViewModel main, IAppData appData, IWebData webData)
        {
            _data = data;
            _main = main;
            _appData = appData;
            RangeModeTabs = new System.Collections.ObjectModel.ObservableCollection<string> { "活跃时段", "全天 24h" };
            RangeModeIndex = 0;
            OpenAppCommand = new Command(value => {
                if (!(value is int)) return;
                var app = _appData.GetApp((int)value);
                if (app == null) return;
                // Commit the displayed day before navigating to the app detail.
                EndDate = EndDate.Date;
                _main.Data = app;
                _main.Uri = nameof(UI.Views.DetailPage);
            });
            SelectSessionCommand = new Command(OnSelectSession);
            OpenWebSiteCommand = new Command(value =>
            {
                var site = value as Core.Models.Db.WebSiteModel;
                if (site == null) return;
                EndDate = EndDate.Date;
                _main.Data = site;
                _main.Uri = nameof(UI.Views.WebSiteDetailPage);
            });
            CloseHourlyWebSitesCommand = new Command(_ => ShowHourlyWebSites = false);
            ToggleAllRecordedCommand = new Command(_ =>
            {
                ShowAllRecorded = !ShowAllRecorded;
                ToggleAllRecordedText = ShowAllRecorded ? "收起全部已记录片段" : "查看全部已记录片段";
            });
            RefreshCommand = new Command(_ => LoadData());
            PreviousDayCommand = new Command(_ => EndDate = EndDate.Date.AddDays(-1));
            TodayCommand = new Command(_ => EndDate = DateTime.Now.Date);
            NextDayCommand = new Command(_ =>
            {
                if (EndDate.Date < DateTime.Now.Date)
                {
                    EndDate = EndDate.Date.AddDays(1);
                }
            });
            EndDate = SharedDateSelection.Date;
            Sessions = new List<TimelineSessionItem>();
            AllRecordedSessions = new List<TimelineSessionItem>();
            HourlyWebSites = new List<TimelineWebSiteItem>();
            Legend = new List<TimelineLegendItem>();
            PropertyChanged += TimelinePageVM_PropertyChanged;
            _main.OnWindowActivated += Main_OnWindowActivated;
            LoadData();
        }

        private void Main_OnWindowActivated(object sender, EventArgs e)
        {
            if (EndDate.Date == DateTime.Now.Date)
            {
                LoadData();
            }
        }

        private void OnSelectSession(object value)
        {
            var session = value as TimelineSessionItem;
            if (session == null) return;
            OpenAppCommand.Execute(session.AppID);
        }

        private void TimelinePageVM_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (SharedDateSelection.IsApplying) return;
            if (e.PropertyName == nameof(EndDate))
            {
                ShowHourlyWebSites = false;
                LoadData();
            }
        }

        private void LoadData()
        {
            int version = ++_loadVersion;
            DateTime end = EndDate.Date;
            DateTime start = end;
            TimelineTitle = end.ToString("MM月dd日时间轴");
            SelectedDateText = end == DateTime.Now.Date
                ? end.ToString("yyyy年MM月dd日 dddd") + " · 今天"
                : end.ToString("yyyy年MM月dd日 dddd");

            Task.Run(() =>
            {
                try
                {
                    var records = _data.GetAppSessions(start, end);

                    DateTime dayStart = start.Date;
                    DateTime dayEnd = end.Date.AddDays(1);
                    var clippedItems = new List<TimelineSessionItem>();
                    foreach (var m in records)
                    {
                        if (m.Duration <= 0 || m.EndTime <= m.StartTime) continue;
                        DateTime from = m.StartTime < dayStart ? dayStart : m.StartTime;
                        DateTime to = m.EndTime > dayEnd ? dayEnd : m.EndTime;
                        if (to <= from) continue;
                        double fullSpan = (m.EndTime - m.StartTime).TotalSeconds;
                        int clippedDuration = (from == m.StartTime && to == m.EndTime)
                            ? m.Duration
                            : (int)Math.Round(Math.Min(m.Duration, fullSpan) * (to - from).TotalSeconds / fullSpan);
                        if (clippedDuration <= 0) continue;
                        uint hash = unchecked((uint)m.AppModelID * 2654435761u);
                        string stableColor = Colors[hash % (uint)Colors.Length];
                        clippedItems.Add(new TimelineSessionItem()
                        {
                            AppID = m.AppModelID,
                            AppName = !string.IsNullOrEmpty(m.AppAlias) ? m.AppAlias
                                : !string.IsNullOrEmpty(m.AppDescription) ? m.AppDescription
                                : string.IsNullOrEmpty(m.AppName) ? "未知应用" : m.AppName,
                            IconFile = m.IconFile,
                            StartTime = from,
                            EndTime = to,
                            Duration = clippedDuration,
                            Color = stableColor
                        });
                    }

                    var mergedAll = MergeTimelineSessions(clippedItems);
                    var sessions = mergedAll.Where(m => m.Duration > 60).OrderBy(m => m.StartTime).ToList();

                    var visibleAppIds = new HashSet<int>(sessions
                        .GroupBy(m => m.AppID)
                        .OrderByDescending(g => g.Sum(x => x.Duration))
                        .Take(12)
                        .Select(g => g.Key));

                    int hiddenShortSegmentCount = mergedAll.Count(m => m.Duration <= 60);
                    int totalAppCount = mergedAll.Select(m => m.AppID).Distinct().Count();
                    int hiddenAppCount = Math.Max(0, totalAppCount - visibleAppIds.Count);
                    int totalRecordedSec = mergedAll.Sum(m => m.Duration);
                    var longestBlock = mergedAll.OrderByDescending(m => m.Duration).FirstOrDefault();

                    var allRecorded = clippedItems
                        .OrderByDescending(m => m.StartTime)
                        .Select(m => new TimelineSessionItem
                        {
                            AppID = m.AppID,
                            AppName = m.AppName,
                            IconFile = m.IconFile,
                            StartTime = m.StartTime,
                            EndTime = m.EndTime,
                            Duration = m.Duration,
                            Color = m.Color,
                            TimeRangeText = $"{m.StartTime:HH:mm:ss} - {m.EndTime:HH:mm:ss}",
                            DurationText = Time.ToString(m.Duration),
                            IsHiddenInChart = m.Duration <= 60 || !visibleAppIds.Contains(m.AppID)
                        })
                        .ToList();

                    var legend = sessions
                        .GroupBy(m => new { m.AppID, m.AppName, m.Color })
                        .Select(g => new TimelineLegendItem()
                        {
                            AppName = g.Key.AppName,
                            Color = g.Key.Color,
                            DurationText = Time.ToString(g.Sum(m => m.Duration))
                        })
                        .OrderByDescending(m => sessions.Where(s => s.AppName == m.AppName).Sum(s => s.Duration))
                        .ToList();

                    if (version != _loadVersion)
                    {
                        return;
                    }

                    HasError = false;
                    LoadErrorText = string.Empty;
                    Sessions = sessions;
                    AllRecordedSessions = allRecorded;
                    HasRecordedSessions = allRecorded.Count > 0;
                    Legend = legend;
                    ChartHeight = Math.Max(260, Math.Min(12, Math.Max(1, legend.Count)) * 46 + 96);

                    if (allRecorded.Count == 0)
                    {
                        DayFocusSummary = "当日暂无应用使用片段";
                        EmptyChartText = "这一天还没有精确的应用使用记录";
                        HiddenSummaryText = string.Empty;
                        TimelineHint = "暂无已记录的使用片段。";
                        ShowAllRecorded = false;
                        ToggleAllRecordedText = "查看全部已记录片段";
                    }
                    else
                    {
                        string longestText = longestBlock != null
                            ? $"最长连续：{longestBlock.AppName} {Time.ToString(longestBlock.Duration)}"
                            : string.Empty;
                        DayFocusSummary = $"当日总记录 {Time.ToString(totalRecordedSec)} · {totalAppCount} 个应用" +
                                          (string.IsNullOrEmpty(longestText) ? string.Empty : " · " + longestText);

                        if (sessions.Count == 0)
                        {
                            EmptyChartText = $"当天共有 {allRecorded.Count} 条已记录片段，均不超过 1 分钟而被默认折叠";
                            HiddenSummaryText = $"已折叠 {hiddenShortSegmentCount} 个短片段（≤1分钟）";
                            TimelineHint = "点击右侧可展开查看全部原始已记录片段。";
                        }
                        else
                        {
                            EmptyChartText = "这一天还没有精确的应用使用记录";
                            HiddenSummaryText = (hiddenShortSegmentCount > 0 || hiddenAppCount > 0)
                                ? $"默认视图已折叠 {hiddenShortSegmentCount} 个短片段、{hiddenAppCount} 个次要应用"
                                : $"共 {allRecorded.Count} 条原始片段，均已呈现";
                            TimelineHint = "同一应用间隔不超过 1 分钟的片段自动合并显示，时长不含间隔。";
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("TimelinePageVM LoadData error: " + ex);
                    if (version != _loadVersion) return;
                    HasError = true;
                    LoadErrorText = "读取时间轴数据失败，请点击重试。";
                }
            });
        }

        internal static List<TimelineSessionItem> MergeTimelineSessions(IEnumerable<TimelineSessionItem> source)
        {
            const int mergeGapSeconds = 60;
            var merged = new List<TimelineSessionItem>();
            foreach (var appSessions in source.Where(m => m.Duration > 0 && m.EndTime > m.StartTime)
                .GroupBy(m => m.AppID))
            {
                TimelineSessionItem previous = null;
                foreach (var session in appSessions.OrderBy(m => m.StartTime))
                {
                    var gap = previous == null ? -1 : (session.StartTime - previous.EndTime).TotalSeconds;
                    if (previous != null && gap >= 0 && gap <= mergeGapSeconds
                        && previous.StartTime.Date == session.StartTime.Date)
                    {
                        previous.EndTime = session.EndTime;
                        previous.Duration += session.Duration;
                        continue;
                    }
                    previous = new TimelineSessionItem {
                        AppID = session.AppID, AppName = session.AppName, IconFile = session.IconFile,
                        StartTime = session.StartTime, EndTime = session.EndTime,
                        Duration = session.Duration, Color = session.Color
                    };
                    merged.Add(previous);
                }
            }
            return merged.OrderBy(m => m.StartTime).ToList();
        }

        internal static List<TimelineSessionItem> NormalizeTimelineSessions(IEnumerable<TimelineSessionItem> source)
        {
            return MergeTimelineSessions(source).Where(m => m.Duration > 60).OrderBy(m => m.StartTime).ToList();
        }

        public override void Dispose()
        {
            PropertyChanged -= TimelinePageVM_PropertyChanged;
            _main.OnWindowActivated -= Main_OnWindowActivated;
            base.Dispose();
        }
    }
}
