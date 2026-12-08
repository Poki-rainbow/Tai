using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UI.Controls.Charts.Model;

namespace UI.Controls.Charts
{
    public class ChartsItemTypePie : Canvas
    {
        public List<ChartsDataModel> Data
        {
            get { return (List<ChartsDataModel>)GetValue(DataProperty); }
            set { SetValue(DataProperty, value); }
        }
        public static readonly DependencyProperty DataProperty =
            DependencyProperty.Register("Data", typeof(List<ChartsDataModel>), typeof(ChartsItemTypePie));

        public double MaxValue
        {
            get { return (double)GetValue(MaxValueProperty); }
            set { SetValue(MaxValueProperty, value); }
        }
        public static readonly DependencyProperty MaxValueProperty =
            DependencyProperty.Register("MaxValue", typeof(double), typeof(ChartsItemTypePie));

        public bool ShowLabels
        {
            get { return (bool)GetValue(ShowLabelsProperty); }
            set { SetValue(ShowLabelsProperty, value); }
        }
        public static readonly DependencyProperty ShowLabelsProperty =
            DependencyProperty.Register("ShowLabels", typeof(bool), typeof(ChartsItemTypePie), new PropertyMetadata(false));

        private const double RadiusRatio = .62;
        private const double MinLabelSweep = 7;
        private const int MaxLabelChars = 8;

        private sealed class PieLabel
        {
            public ChartsDataModel Data { get; set; }
            public SolidColorBrush Color { get; set; }
            public Point Anchor { get; set; }
            public Point Outer { get; set; }
            public double DesiredY { get; set; }
            public double Y { get; set; }
            public bool IsRight { get; set; }
        }

        private double _lastAngle = -Math.PI / 2;
        private readonly List<Path> _paths = new List<Path>();
        private TextBlock _centerPercentText;
        private TextBlock _centerNameText;
        private TextBlock _centerSubText;
        private string _defaultCenterPercent;
        private string _defaultCenterName;
        private string _defaultCenterSub;

        public ChartsItemTypePie()
        {
            DefaultStyleKey = typeof(ChartsItemTypePie);
            Loaded += ChartsItemTypePie_Loaded;
            SizeChanged += (s, e) => Render();
        }

        private void ChartsItemTypePie_Loaded(object sender, RoutedEventArgs e)
        {
            Render();
        }

        private void Render()
        {
            _paths.Clear();
            Children.Clear();
            _lastAngle = -Math.PI / 2;

            if (Data == null || ActualWidth <= 0 || ActualHeight <= 0)
            {
                return;
            }

            var visibleData = Data.Where(m => m.Value > 0).ToList();
            MaxValue = visibleData.Sum(m => m.Value);
            if (MaxValue <= 0)
            {
                return;
            }

            double centerX;
            double centerY;
            double radius;
            if (ShowLabels)
            {
                centerX = ActualWidth / 2;
                centerY = ActualHeight / 2;
                radius = Math.Min(ActualWidth, ActualHeight) / 2 * RadiusRatio;
            }
            else
            {
                radius = Math.Max(10, Math.Min(ActualWidth, ActualHeight) / 2 - 4);
                centerX = ActualWidth / 2;
                centerY = ActualHeight / 2;
            }

            var labels = new List<PieLabel>();
            _centerPercentText = null;
            _centerNameText = null;
            _centerSubText = null;

            foreach (var item in visibleData)
            {
                double pct = item.Value / MaxValue * 100.0;
                double angle = pct * 3.6;
                double startAngle = _lastAngle;
                var color = UI.Base.Color.Colors.GetFromString(item.Color);
                var path = CreatePath(angle, color, centerX, centerY, radius);
                if (!ShowLabels && visibleData.Count > 1)
                {
                    path.Stroke = Brushes.White;
                    path.StrokeThickness = 1.6;
                    path.StrokeLineJoin = PenLineJoin.Round;
                }
                path.Tag = new Tuple<string, string, string>(
                    $"{Math.Round(pct, 1)}%",
                    string.IsNullOrEmpty(item.Name) ? "未知" : item.Name,
                    item.Tag ?? string.Empty);
                path.ToolTip = $"{BuildLabelText(item, false)} ({Math.Round(pct, 1)}%)";
                path.MouseEnter += Path_MouseEnter;
                path.MouseLeave += Path_MouseLeave;
                _paths.Add(path);
                Children.Add(path);

                if (ShowLabels && angle >= MinLabelSweep)
                {
                    double middleAngle = startAngle + Math.PI * angle / 360;
                    double cos = Math.Cos(middleAngle);
                    double sin = Math.Sin(middleAngle);
                    labels.Add(new PieLabel()
                    {
                        Data = item,
                        Color = color,
                        Anchor = new Point(centerX + cos * radius, centerY + sin * radius),
                        Outer = new Point(centerX + cos * (radius + 10), centerY + sin * (radius + 10)),
                        DesiredY = centerY + sin * (radius + 16),
                        IsRight = cos >= 0
                    });
                }
            }

            if (ShowLabels)
            {
                RenderLabels(labels, centerX, radius);
            }
            else if (radius >= 45 && visibleData.Count > 0)
            {
                var primary = visibleData.OrderByDescending(m => m.Value).First();
                RenderDonutCenter(primary, centerX, centerY, radius);
            }
        }

        private void RenderDonutCenter(ChartsDataModel primary, double centerX, double centerY, double radius)
        {
            double innerRadius = radius * 0.62;
            var hole = new Ellipse
            {
                Width = innerRadius * 2,
                Height = innerRadius * 2,
                Fill = Brushes.White,
                IsHitTestVisible = false
            };
            SetLeft(hole, centerX - innerRadius);
            SetTop(hole, centerY - innerRadius);
            Children.Add(hole);

            double topPct = MaxValue > 0 ? primary.Value / MaxValue * 100.0 : 0;
            _defaultCenterPercent = $"{Math.Round(topPct, 1)}%";
            _defaultCenterName = string.IsNullOrEmpty(primary.Name) ? "未知" : primary.Name;
            _defaultCenterSub = primary.Tag ?? string.Empty;

            var panel = new StackPanel
            {
                Width = innerRadius * 1.75,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };

            _centerPercentText = new TextBlock
            {
                Text = _defaultCenterPercent,
                FontSize = Math.Max(18, Math.Min(24, innerRadius * 0.36)),
                FontWeight = FontWeights.Bold,
                Foreground = TryFindResource("StandardTextBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                TextAlignment = TextAlignment.Center
            };
            System.Windows.Documents.Typography.SetNumeralAlignment(_centerPercentText, FontNumeralAlignment.Tabular);
            _centerNameText = new TextBlock
            {
                Text = _defaultCenterName,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = TryFindResource("SubTextBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            };
            _centerSubText = new TextBlock
            {
                Text = _defaultCenterSub,
                FontSize = 12,
                Foreground = TryFindResource("MutedTextBrush") as Brush ?? new SolidColorBrush(Color.FromRgb(82, 96, 113)),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            };
            System.Windows.Documents.Typography.SetNumeralAlignment(_centerSubText, FontNumeralAlignment.Tabular);

            panel.Children.Add(_centerPercentText);
            panel.Children.Add(_centerNameText);
            if (!string.IsNullOrEmpty(_defaultCenterSub))
            {
                panel.Children.Add(_centerSubText);
            }

            panel.Measure(new Size(panel.Width, double.PositiveInfinity));
            SetLeft(panel, centerX - panel.Width / 2);
            SetTop(panel, centerY - panel.DesiredSize.Height / 2);
            Children.Add(panel);
        }

        private void RenderLabels(List<PieLabel> labels, double centerX, double radius)
        {
            LayoutLabels(labels.Where(m => !m.IsRight).ToList());
            LayoutLabels(labels.Where(m => m.IsRight).ToList());

            foreach (var item in labels)
            {
                double direction = item.IsRight ? 1 : -1;
                double lineEndX = centerX + direction * (radius + 30);
                var line = new Polyline()
                {
                    Stroke = item.Color,
                    StrokeThickness = 1,
                    Opacity = .8,
                    SnapsToDevicePixels = true
                };
                line.Points.Add(item.Anchor);
                line.Points.Add(item.Outer);
                line.Points.Add(new Point(lineEndX, item.Y));
                Children.Add(line);

                var text = new TextBlock()
                {
                    Text = BuildLabelText(item.Data, true),
                    FontSize = 11,
                    MaxWidth = 145,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = BuildLabelText(item.Data, false)
                };
                text.SetResourceReference(TextBlock.ForegroundProperty, "DefaultTextBrush");
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                SetTop(text, item.Y - text.DesiredSize.Height / 2);
                SetLeft(text, item.IsRight ? lineEndX + 6 : lineEndX - text.DesiredSize.Width - 6);
                Children.Add(text);
            }
        }

        private static string BuildLabelText(ChartsDataModel item, bool truncate)
        {
            string name = item == null || string.IsNullOrEmpty(item.Name) ? "未知" : item.Name;
            if (truncate && name.Length > MaxLabelChars)
            {
                name = name.Substring(0, MaxLabelChars) + "…";
            }
            return string.IsNullOrEmpty(item?.Tag) ? name : name + "  " + item.Tag;
        }

        private void LayoutLabels(List<PieLabel> labels)
        {
            const double spacing = 20;
            const double minY = 10;
            double maxY = Math.Max(minY, ActualHeight - 10);
            labels.Sort((a, b) => a.DesiredY.CompareTo(b.DesiredY));

            for (int i = 0; i < labels.Count; i++)
            {
                double previousY = i == 0 ? minY - spacing : labels[i - 1].Y;
                labels[i].Y = Math.Max(labels[i].DesiredY, previousY + spacing);
            }

            for (int i = labels.Count - 1; i >= 0; i--)
            {
                double nextY = i == labels.Count - 1 ? maxY + spacing : labels[i + 1].Y;
                labels[i].Y = Math.Min(labels[i].Y, nextY - spacing);
            }
        }

        private void Path_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            foreach (var path in _paths)
            {
                path.Opacity = 1;
            }
            if (_centerPercentText != null)
            {
                _centerPercentText.Text = _defaultCenterPercent;
                _centerNameText.Text = _defaultCenterName;
                if (_centerSubText != null) _centerSubText.Text = _defaultCenterSub;
            }
        }

        private void Path_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var selectedPath = sender as Path;
            foreach (var path in _paths)
            {
                if (path != selectedPath)
                {
                    path.Opacity = .28;
                }
            }
            if (_centerPercentText != null && selectedPath?.Tag is Tuple<string, string, string> info)
            {
                _centerPercentText.Text = info.Item1;
                _centerNameText.Text = info.Item2;
                if (_centerSubText != null) _centerSubText.Text = info.Item3;
            }
        }

        private Path CreatePath(double angle, SolidColorBrush color, double centerX, double centerY, double radius)
        {
            double renderAngle = Math.Min(angle, 359.999);
            var startPoint = new Point(
                Math.Cos(_lastAngle) * radius + centerX,
                Math.Sin(_lastAngle) * radius + centerY);

            _lastAngle += Math.PI * renderAngle / 180;
            var endPoint = new Point(
                Math.Cos(_lastAngle) * radius + centerX,
                Math.Sin(_lastAngle) * radius + centerY);

            var figure = new PathFigure()
            {
                StartPoint = new Point(centerX, centerY),
                IsClosed = true
            };
            figure.Segments.Add(new LineSegment(startPoint, true));
            figure.Segments.Add(new ArcSegment()
            {
                Size = new Size(radius, radius),
                IsLargeArc = renderAngle > 180,
                SweepDirection = SweepDirection.Clockwise,
                Point = endPoint
            });
            figure.Segments.Add(new LineSegment(new Point(centerX, centerY), true));

            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            return new Path()
            {
                Data = geometry,
                Fill = color
            };
        }
    }
}
