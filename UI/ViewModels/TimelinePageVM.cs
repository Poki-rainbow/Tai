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
        private static readonly string[] Colors =
        {
            "#3B5BDB", "#0CA678", "#6366F1", "#F59E0B", "#06B6D4",
            "#EC4899", "#8B5CF6", "#14B8A6", "#64748B", "#E11D48"
        };

        private static readonly HashSet<string> BrowserProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc",
            "360chrome", "360se", "qqbrowser", "sogouexplorer", "chromium",
            "centbrowser", "floorp", "zen", "browser", "iexplore"
        };

        private readonly IData _data;
        private readonly IWebData _webData;
        private readonly IAppData _appData;
        private readonly MainViewModel _main;
        private int _loadVersion;
        private int _webSiteLoadVersion;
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
            _webData = webData;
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
            LoadData();
        }

        private void OnSelectSession(object value)
        {
            var session = value as TimelineSessionItem;
            if (session == null) return;

            var app = _appData.GetApp(session.AppID);
            if (app == null) return;

            if (!IsBrowserProcess(app.Name))
            {
                OpenAppCommand.Execute(session.AppID);
                return;
            }

            DateTime hourStart = new DateTime(session.StartTime.Year, session.StartTime.Month, session.StartTime.Day, session.StartTime.Hour, 0, 0);
            DateTime effectiveEnd = session.EndTime > session.StartTime ? session.EndTime.AddSeconds(-1) : session.StartTime;
            DateTime hourEnd = new DateTime(effectiveEnd.Year, effectiveEnd.Month, effectiveEnd.Day, effectiveEnd.Hour, 59, 59);
            if (hourEnd < hourStart)
            {
                hourEnd = hourStart.AddHours(1).AddSeconds(-1);
            }

            int version = ++_webSiteLoadVersion;
            int selectedAppId = session.AppID;
            string title = $"{session.AppName} · {hourStart:HH:mm} - {hourEnd:HH:mm} 所在小时的网站统计（不重复计入应用总时长）";

            Task.Run(() =>
            {
                var sites = _webData.GetDateRangeWebSiteList(hourStart, hourEnd, 15, -1, true) ?? new List<Core.Models.Db.WebSiteModel>();
                var items = sites.Select(s => new TimelineWebSiteItem
                {
                    Site = s,
                    Title = string.IsNullOrWhiteSpace(s.Title) ? s.Domain : s.Title,
                    Domain = s.Domain,
                    DurationText = Time.ToString(s.Duration)
                }).ToList();

                System.Windows.Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
                {
                    if (version != _webSiteLoadVersion) return;
                    SelectedBrowserAppID = selectedAppId;
                    HourlyWebSitesTitle = title;
                    HourlyWebSites = items;
                    HasHourlyWebSites = items.Count > 0;
                    HourlyWebSitesEmptyText = items.Count == 0 ? "该小时暂无浏览器扩展上报的网站记录。" : string.Empty;
                    ShowHourlyWebSites = true;
                }));
            });
        }

        private static bool IsBrowserProcess(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return false;
            return BrowserProcessNames.Contains(processName.Trim());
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
                var records = _data.GetAppSessions(start, end);
                var appIDs = records.Select(m => m.AppModelID).Distinct().OrderBy(m => m).ToList();
                var colorMap = new Dictionary<int, string>();
                for (int i = 0; i < appIDs.Count; i++)
                {
                    colorMap[appIDs[i]] = Colors[i % Colors.Length];
                }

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
                        Color = colorMap[m.AppModelID]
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

                var allRecorded = mergedAll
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

                Sessions = sessions;
                AllRecordedSessions = allRecorded;
                HasRecordedSessions = allRecorded.Count > 0;
                Legend = legend;
                ChartHeight = Math.Max(300, Math.Min(12, legend.Count) * 42 + 115);

                if (allRecorded.Count == 0)
                {
                    EmptyChartText = "这一天还没有精确的应用使用记录";
                    HiddenSummaryText = string.Empty;
                    TimelineHint = "暂无已记录的使用片段。";
                    ShowAllRecorded = false;
                    ToggleAllRecordedText = "查看全部已记录片段";
                }
                else if (sessions.Count == 0)
                {
                    EmptyChartText = $"当天共有 {allRecorded.Count} 条已记录片段，均不超过 1 分钟而被默认折叠";
                    HiddenSummaryText = $"已隐藏 {hiddenShortSegmentCount} 个短片段、{hiddenAppCount} 个应用";
                    TimelineHint = "点击右侧按钮可展开查看全部已记录片段。";
                }
                else
                {
                    EmptyChartText = "这一天还没有精确的应用使用记录";
                    if (hiddenShortSegmentCount > 0 || hiddenAppCount > 0)
                    {
                        HiddenSummaryText = $"默认视图已隐藏 {hiddenShortSegmentCount} 个短片段、{hiddenAppCount} 个应用";
                    }
                    else
                    {
                        HiddenSummaryText = $"共 {allRecorded.Count} 条已记录片段，已全部显示";
                    }
                    TimelineHint = "同一应用间隔不超过 1 分钟的片段合并显示，隐藏累计使用不超过 1 分钟的记录；时长不含间隔，最多显示 12 个应用。";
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
            base.Dispose();
        }
    }
}
