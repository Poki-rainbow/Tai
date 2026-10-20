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
            "#4F6FDC", "#00B8C4", "#F12887", "#FFC400", "#6D28D9",
            "#FF934A", "#42BE9C", "#16A7CE", "#7856B5", "#E35D6A"
        };

        private readonly IData _data;
        private int _loadVersion;
        public Command RefreshCommand { get; set; }
        public Command PreviousDayCommand { get; set; }
        public Command TodayCommand { get; set; }
        public Command NextDayCommand { get; set; }

        public Command OpenAppCommand { get; set; }

        public TimelinePageVM(IData data, MainViewModel main, IAppData appData)
        {
            _data = data;
            OpenAppCommand = new Command(value => {
                if (!(value is int)) return;
                var app = appData.GetApp((int)value);
                if (app == null) return;
                // Commit the displayed day before navigating to the app detail.
                EndDate = EndDate.Date;
                main.Data = app;
                main.Uri = nameof(UI.Views.DetailPage);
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
            Legend = new List<TimelineLegendItem>();
            PropertyChanged += TimelinePageVM_PropertyChanged;
            LoadData();
        }

        private void TimelinePageVM_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (SharedDateSelection.IsApplying) return;
            if (e.PropertyName == nameof(EndDate))
            {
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

                var sessions = NormalizeTimelineSessions(records.Select(m => new TimelineSessionItem()
                {
                    AppID = m.AppModelID,
                    AppName = !string.IsNullOrEmpty(m.AppAlias) ? m.AppAlias
                        : !string.IsNullOrEmpty(m.AppDescription) ? m.AppDescription
                        : string.IsNullOrEmpty(m.AppName) ? "未知应用" : m.AppName,
                    IconFile = m.IconFile,
                    StartTime = m.StartTime,
                    EndTime = m.EndTime,
                    Duration = m.Duration,
                    Color = colorMap[m.AppModelID]
                }));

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
                Legend = legend;
                ChartHeight = Math.Max(300, Math.Min(12, legend.Count) * 42 + 115);
                TimelineHint = sessions.Count == 0
                    ? "暂无超过 1 分钟的使用记录。"
                    : "同一应用间隔不超过 1 分钟的片段合并显示，隐藏累计使用不超过 1 分钟的记录；时长不含间隔，最多显示 12 个应用。";
            });
        }

        internal static List<TimelineSessionItem> NormalizeTimelineSessions(IEnumerable<TimelineSessionItem> source)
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
            return merged.Where(m => m.Duration > 60).OrderBy(m => m.StartTime).ToList();
        }

        public override void Dispose()
        {
            PropertyChanged -= TimelinePageVM_PropertyChanged;
            base.Dispose();
        }
    }
}
