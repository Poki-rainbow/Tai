using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UI.Models;

namespace UI.Controls.Timeline
{
    public class TimelineChart : FrameworkElement
    {
        private sealed class HitItem
        {
            public Rect Rect { get; set; }
            public bool IsLabel { get; set; }
            public TimelineSessionItem Session { get; set; }
        }

        private readonly List<HitItem> _hitItems = new List<HitItem>();
        private readonly Dictionary<string, ImageSource> _iconCache = new Dictionary<string, ImageSource>();

        private readonly ToolTip _hoverTip = new ToolTip {
            Placement = PlacementMode.Mouse, HorizontalOffset = 12, VerticalOffset = 16,
            IsHitTestVisible = false, StaysOpen = true
        };
        private TimelineSessionItem _hoverSession;

        public TimelineChart()
        {
            _hoverTip.PlacementTarget = this;
            Unloaded += (sender, e) => CloseHoverTip();
        }

        private void CloseHoverTip()
        {
            _hoverTip.IsOpen = false;
            _hoverSession = null;
            Cursor = Cursors.Arrow;
        }

        public ICommand OpenAppCommand
        {
            get { return (ICommand)GetValue(OpenAppCommandProperty); }
            set { SetValue(OpenAppCommandProperty, value); }
        }
        public static readonly DependencyProperty OpenAppCommandProperty = DependencyProperty.Register(
            "OpenAppCommand", typeof(ICommand), typeof(TimelineChart));

        public ICommand SelectSessionCommand
        {
            get { return (ICommand)GetValue(SelectSessionCommandProperty); }
            set { SetValue(SelectSessionCommandProperty, value); }
        }
        public static readonly DependencyProperty SelectSessionCommandProperty = DependencyProperty.Register(
            "SelectSessionCommand", typeof(ICommand), typeof(TimelineChart));

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (OpenAppAt(e.GetPosition(this))) e.Handled = true;
        }

        private bool OpenAppAt(Point point)
        {
            var hit = _hitItems.LastOrDefault(m => m.Rect.Contains(point));
            if (hit == null) return false;
            if (!hit.IsLabel && SelectSessionCommand != null && SelectSessionCommand.CanExecute(hit.Session))
            {
                CloseHoverTip();
                SelectSessionCommand.Execute(hit.Session);
                return true;
            }
            if (OpenAppCommand == null || !OpenAppCommand.CanExecute(hit.Session.AppID)) return false;
            CloseHoverTip();
            OpenAppCommand.Execute(hit.Session.AppID);
            return true;
        }

        public IEnumerable<TimelineSessionItem> Data
        {
            get { return (IEnumerable<TimelineSessionItem>)GetValue(DataProperty); }
            set { SetValue(DataProperty, value); }
        }
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            "Data", typeof(IEnumerable<TimelineSessionItem>), typeof(TimelineChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public DateTime EndDate
        {
            get { return (DateTime)GetValue(EndDateProperty); }
            set { SetValue(EndDateProperty, value); }
        }
        public static readonly DependencyProperty EndDateProperty = DependencyProperty.Register(
            "EndDate", typeof(DateTime), typeof(TimelineChart),
            new FrameworkPropertyMetadata(DateTime.Now.Date, FrameworkPropertyMetadataOptions.AffectsRender));

        public string EmptyText
        {
            get { return (string)GetValue(EmptyTextProperty); }
            set { SetValue(EmptyTextProperty, value); }
        }
        public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
            "EmptyText", typeof(string), typeof(TimelineChart),
            new FrameworkPropertyMetadata("这一天还没有精确的应用使用记录", FrameworkPropertyMetadataOptions.AffectsRender));

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            CloseHoverTip();
            _hitItems.Clear();
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

            DateTime day = EndDate.Date;
            DateTime nextDay = day.AddDays(1);
            var sessions = (Data ?? Enumerable.Empty<TimelineSessionItem>())
                .Where(m => m.EndTime > day && m.StartTime < nextDay && m.Duration > 0 && m.EndTime > m.StartTime)
                .Select(m => ClipToDay(m, day, nextDay))
                .Where(m => m != null && m.Duration > 0)
                .ToList();
            var foreground = TryFindResource("DefaultTextBrush") as Brush ?? Brushes.DimGray;
            var sub = TryFindResource("SubTextBrush") as Brush ?? Brushes.Gray;

            if (sessions.Count == 0)
            {
                string emptyText = string.IsNullOrWhiteSpace(EmptyText) ? "这一天还没有精确的应用使用记录" : EmptyText;
                var empty = CreateText(emptyText, 13, sub);
                dc.DrawText(empty, new Point(Math.Max(0, (ActualWidth - empty.Width) / 2), 110));
                return;
            }

            var rows = sessions.GroupBy(m => m.AppID)
                .Select(g => new
                {
                    AppID = g.Key,
                    Name = g.First().AppName,
                    Icon = g.First().IconFile,
                    Duration = g.Sum(m => m.Duration),
                    Sessions = g.OrderBy(m => m.StartTime).ToList()
                })
                .OrderByDescending(m => m.Duration)
                .Take(12)
                .ToList();

            double minHour = Math.Floor(sessions.Min(m => Math.Max(day.Ticks, m.StartTime.Ticks) - day.Ticks) / (double)TimeSpan.TicksPerHour);
            double maxHour = Math.Ceiling(sessions.Max(m => Math.Min(nextDay.Ticks, m.EndTime.Ticks) - day.Ticks) / (double)TimeSpan.TicksPerHour);
            minHour = Math.Max(0, minHour);
            maxHour = Math.Min(24, Math.Max(minHour + 1, maxHour));
            ExpandRange(ref minHour, ref maxHour);

            double labelWidth = Math.Min(220, Math.Max(155, ActualWidth * 0.22));
            double plotLeft = labelWidth;
            double plotRight = Math.Max(plotLeft + 80, ActualWidth - 18);
            double plotWidth = plotRight - plotLeft;
            double firstRowY = 58;
            double rowHeight = 42;
            double trackHeight = 14;
            var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(32, 100, 100, 115)), 1);

            int tickStep = GetTickStep(maxHour - minHour, plotWidth);
            int firstTick = (int)Math.Ceiling(minHour / tickStep) * tickStep;
            for (int hour = firstTick; hour <= maxHour; hour += tickStep)
            {
                double x = ToX(hour, minHour, maxHour, plotLeft, plotWidth);
                dc.DrawLine(gridPen, new Point(x, 34), new Point(x, firstRowY + rows.Count * rowHeight - 12));
                var text = CreateText(hour.ToString("00") + ":00", 11, sub);
                dc.DrawText(text, new Point(Math.Max(plotLeft, Math.Min(plotRight - text.Width, x - text.Width / 2)), 10));
            }

            for (int row = 0; row < rows.Count; row++)
            {
                var item = rows[row];
                double centerY = firstRowY + row * rowHeight;
                ImageSource icon = LoadIcon(item.Icon);
                if (icon != null)
                {
                    dc.DrawImage(icon, new Rect(5, centerY - 10, 20, 20));
                }
                else
                {
                    dc.DrawRoundedRectangle(UI.Base.Color.Colors.GetFromString(item.Sessions[0].Color), null,
                        new Rect(7, centerY - 8, 16, 16), 4, 4);
                }

                dc.DrawText(CreateText(TrimText(item.Name, 20), 12, foreground), new Point(34, centerY - 16));
                dc.DrawText(CreateText(Core.Librarys.Time.ToString(item.Duration), 10, sub), new Point(34, centerY + 2));
                _hitItems.Add(new HitItem {
                    Rect = new Rect(0, centerY - 20, labelWidth - 8, 40),
                    Session = item.Sessions[0], IsLabel = true
                });
                foreach (var session in item.Sessions)
                {
                    DateTime clippedStart = session.StartTime < day ? day : session.StartTime;
                    DateTime clippedEnd = session.EndTime > nextDay ? nextDay : session.EndTime;
                    double startHour = (clippedStart - day).TotalHours;
                    double endHour = (clippedEnd - day).TotalHours;
                    double x = ToX(startHour, minHour, maxHour, plotLeft, plotWidth);
                    double naturalWidth = plotWidth * (endHour - startHour) / (maxHour - minHour);
                    double width = Math.Min(Math.Max(3, naturalWidth), plotRight - x);
                    if (width <= 0) continue;
                    var rect = new Rect(x, centerY - trackHeight / 2, width, trackHeight);
                    dc.DrawRoundedRectangle(UI.Base.Color.Colors.GetFromString(session.Color), null, rect, 3, 3);
                    _hitItems.Add(new HitItem
                    {
                        Rect = new Rect(rect.X - 2, rect.Y - 4, rect.Width + 4, rect.Height + 8),
                        Session = session
                    });
                }
            }
        }

        private static TimelineSessionItem ClipToDay(TimelineSessionItem session, DateTime day, DateTime nextDay)
        {
            DateTime clippedStart = session.StartTime < day ? day : session.StartTime;
            DateTime clippedEnd = session.EndTime > nextDay ? nextDay : session.EndTime;
            if (clippedEnd <= clippedStart) return null;
            if (clippedStart == session.StartTime && clippedEnd == session.EndTime) return session;

            double fullSpan = (session.EndTime - session.StartTime).TotalSeconds;
            double clippedSpan = (clippedEnd - clippedStart).TotalSeconds;
            int clippedDuration = fullSpan > 0
                ? (int)Math.Round(Math.Min(session.Duration, fullSpan) * clippedSpan / fullSpan)
                : 0;
            if (clippedDuration <= 0) return null;

            return new TimelineSessionItem
            {
                AppID = session.AppID,
                AppName = session.AppName,
                IconFile = session.IconFile,
                Color = session.Color,
                StartTime = clippedStart,
                EndTime = clippedEnd,
                Duration = clippedDuration
            };
        }

        private static void ExpandRange(ref double minHour, ref double maxHour)
        {
            const double minimumSpan = 4;
            double span = maxHour - minHour;
            if (span >= minimumSpan) return;
            double missing = minimumSpan - span;
            minHour = Math.Max(0, minHour - Math.Ceiling(missing / 2));
            maxHour = Math.Min(24, minHour + minimumSpan);
            minHour = Math.Max(0, maxHour - minimumSpan);
        }

        private static int GetTickStep(double hours, double width)
        {
            int targetTicks = Math.Max(2, (int)(width / 115));
            double rough = hours / targetTicks;
            if (rough <= 1) return 1;
            if (rough <= 2) return 2;
            if (rough <= 3) return 3;
            if (rough <= 4) return 4;
            return 6;
        }

        private static double ToX(double hour, double minHour, double maxHour, double left, double width)
        {
            return left + width * (hour - minHour) / (maxHour - minHour);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point point = e.GetPosition(this);
            var hit = _hitItems.LastOrDefault(m => m.Rect.Contains(point));
            if (hit != null && hit.IsLabel)
            {
                CloseHoverTip();
                Cursor = OpenAppCommand == null ? Cursors.Arrow : Cursors.Hand;
            }
            else UpdateHoverTip(hit == null ? null : hit.Session);
        }

        private void UpdateHoverTip(TimelineSessionItem session)
        {
            if (session == null) { CloseHoverTip(); return; }
            Cursor = Cursors.Hand;
            if (ReferenceEquals(_hoverSession, session) && _hoverTip.IsOpen) return;
            _hoverTip.IsOpen = false;
            _hoverSession = session;
            _hoverTip.Content = session.AppName + "\n"
                + session.StartTime.ToString("yyyy年MM月dd日 HH:mm:ss") + " — "
                + session.EndTime.ToString(session.StartTime.Date == session.EndTime.Date ? "HH:mm:ss" : "MM月dd日 HH:mm:ss")
                + "\n实际使用 " + Core.Librarys.Time.ToString(session.Duration);
            _hoverTip.IsOpen = true;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            CloseHoverTip();
        }

        private ImageSource LoadIcon(string iconFile)
        {
            if (string.IsNullOrWhiteSpace(iconFile)) return null;
            if (_iconCache.ContainsKey(iconFile)) return _iconCache[iconFile];
            try
            {
                string path = iconFile;
                if (!Uri.IsWellFormedUriString(path, UriKind.Absolute))
                {
                    path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);
                }
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.DecodePixelWidth = 32;
                bitmap.EndInit();
                bitmap.Freeze();
                _iconCache[iconFile] = bitmap;
                return bitmap;
            }
            catch
            {
                _iconCache[iconFile] = null;
                return null;
            }
        }

        private static string TrimText(string text, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(text)) return "未知应用";
            return text.Length <= maxLength ? text : text.Substring(0, maxLength - 1) + "…";
        }

        private static FormattedText CreateText(string text, double size, Brush brush)
        {
            return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Microsoft YaHei UI"), size, brush);
        }
    }
}
