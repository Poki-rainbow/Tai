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

        public ChartsItemTypePie()
        {
            DefaultStyleKey = typeof(ChartsItemTypePie);
            Loaded += ChartsItemTypePie_Loaded;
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
                radius = ActualHeight / 2;
                centerX = radius;
                centerY = radius;
            }

            var labels = new List<PieLabel>();
            foreach (var item in visibleData)
            {
                double angle = item.Value / MaxValue * 360;
                double startAngle = _lastAngle;
                var color = UI.Base.Color.Colors.GetFromString(item.Color);
                var path = CreatePath(angle, color, centerX, centerY, radius);
                path.ToolTip = BuildLabelText(item, false);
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
        }

        private void Path_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var selectedPath = sender as Path;
            foreach (var path in _paths)
            {
                if (path != selectedPath)
                {
                    path.Opacity = .2;
                }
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
