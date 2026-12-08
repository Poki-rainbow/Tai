using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using UI.Controls.Navigation.Models;

namespace UI.Controls.Tabbar
{
    public class Tabbar : Control
    {

        public Color SelectedTextColor
        {
            get { return (Color)GetValue(SelectedTextColorProperty); }
            set { SetValue(SelectedTextColorProperty, value); }
        }
        public static readonly DependencyProperty SelectedTextColorProperty =
            DependencyProperty.Register("SelectedTextColor", typeof(Color), typeof(Tabbar));
        public int SelectedIndex
        {
            get { return (int)GetValue(SelectedIndexProperty); }
            set { SetValue(SelectedIndexProperty, value); }
        }
        public static readonly DependencyProperty SelectedIndexProperty =
            DependencyProperty.Register("SelectedIndex", typeof(int), typeof(Tabbar), new PropertyMetadata((int)0, new PropertyChangedCallback(OnSelectedItemChanged)));

        private static void OnSelectedItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = d as Tabbar;
            if (e.NewValue != e.OldValue)
            {
                control.ScrollToActive(int.Parse(e.OldValue.ToString()));
            }
        }


        public ObservableCollection<string> Data
        {
            get
            {
                return (ObservableCollection<string>)GetValue(DataProperty);
            }
            set
            {
                SetValue(DataProperty, value);
            }
        }
        public static readonly DependencyProperty DataProperty =
            DependencyProperty.Register("Data", typeof(ObservableCollection<string>), typeof(Tabbar));


        //private StackPanel ItemsPanel;
        private List<TextBlock> ItemsDictionary;
        private Grid ItemsContainer;
        //  选中标记块
        private Border ActiveBlock;
        //  动画
        Storyboard storyboard;
        DoubleAnimation scrollAnimation;
        ColorAnimation fontColorAnimation;
        ColorAnimation oldFontColorAnimation;
        public Tabbar()
        {
            DefaultStyleKey = typeof(Tabbar);
            ItemsDictionary = new List<TextBlock>();
            KeyDown += Tabbar_KeyDown;
            SizeChanged += (s, e) =>
            {
                if (IsLoaded && ItemsDictionary.Count > 0 && SelectedIndex >= 0 && SelectedIndex < ItemsDictionary.Count)
                {
                    ActiveBlock.Width = Math.Max(0, ItemsDictionary[SelectedIndex].ActualWidth);
                    ScrollToActive(SelectedIndex, true);
                }
            };
        }

        private void Tabbar_KeyDown(object sender, KeyEventArgs e)
        {
            if (Data == null || Data.Count == 0) return;
            if (e.Key == Key.Left && SelectedIndex > 0)
            {
                SelectedIndex--;
                e.Handled = true;
            }
            else if (e.Key == Key.Right && SelectedIndex < Data.Count - 1)
            {
                SelectedIndex++;
                e.Handled = true;
            }
        }



        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            //ItemsPanel = GetTemplateChild("ItemsPanel") as StackPanel;
            ActiveBlock = GetTemplateChild("ActiveBlock") as Border;
            ItemsContainer = GetTemplateChild("ItemsContainer") as Grid;

            CreateAnimations();
            Render();
        }


        private void AddItem(string item, int col)
        {
            if (ItemsContainer != null)
            {
                var control = new TextBlock();
                control.TextAlignment = TextAlignment.Center;
                control.Text = item;
                control.Padding = new Thickness(6, 4, 6, 4);
                control.FontSize = 13;
                control.Cursor = Cursors.Hand;
                control.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569"));
                control.VerticalAlignment = VerticalAlignment.Center;
                control.MouseLeftButtonUp += (e, c) =>
                {
                    int index = Data.IndexOf(item);
                    if (SelectedIndex != index)
                    {
                        SelectedIndex = index;
                    }
                    Focus();
                };
                if (Data.IndexOf(item) == Data.Count - 1)
                {
                    control.Loaded += (e, c) =>
                    {
                        if (SelectedIndex >= 0 && SelectedIndex < ItemsDictionary.Count)
                        {
                            ActiveBlock.Width = Math.Max(0, ItemsDictionary[SelectedIndex].ActualWidth);
                        }
                        ScrollToActive(SelectedIndex, true);
                        Reset();
                    };
                }
                Grid.SetColumn(control, col);
                ItemsContainer.Children.Add(control);
                ItemsDictionary.Add(control);
            }
        }



        private void Render()
        {
            if (Data != null)
            {
                ItemsContainer.Children.Clear();
                ItemsContainer.ColumnDefinitions.Clear();
                ItemsDictionary.Clear();

                for (int i = 0; i < Data.Count; i++)
                {
                    var item = Data[i];

                    ItemsContainer.ColumnDefinitions.Add(new ColumnDefinition()
                    {
                        Width = new GridLength(1, GridUnitType.Star)
                    });

                    AddItem(item, i);

                }
                //foreach (var item in Data)
                //{

                //    AddItem(item);
                //}

            }
        }

        #region create animations
        private void CreateAnimations()
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var duration = SystemParameters.ClientAreaAnimation
                ? new Duration(TimeSpan.FromMilliseconds(180))
                : new Duration(TimeSpan.Zero);

            storyboard = new Storyboard();
            scrollAnimation = new DoubleAnimation
            {
                EasingFunction = ease,
                Duration = duration
            };

            Storyboard.SetTarget(scrollAnimation, ActiveBlock);
            Storyboard.SetTargetProperty(scrollAnimation, new PropertyPath("RenderTransform.Children[0].X"));

            fontColorAnimation = new ColorAnimation { Duration = duration };
            Storyboard.SetTargetProperty(fontColorAnimation, new PropertyPath("(TextBlock.Foreground).(SolidColorBrush.Color)"));

            oldFontColorAnimation = new ColorAnimation
            {
                To = (Color)ColorConverter.ConvertFromString("#475569"),
                Duration = duration
            };
            Storyboard.SetTargetProperty(oldFontColorAnimation, new PropertyPath("(TextBlock.Foreground).(SolidColorBrush.Color)"));

            storyboard.Children.Add(scrollAnimation);
            storyboard.Children.Add(fontColorAnimation);
        }
        #endregion
        private void ScrollToActive(int oldSelectedIndex = 0, bool instant = false)
        {
            if (SelectedIndex < 0 || SelectedIndex >= ItemsDictionary.Count || ItemsDictionary.Count == 0 || !IsLoaded)
            {
                return;
            }
            if (oldSelectedIndex < 0 || oldSelectedIndex >= ItemsDictionary.Count)
            {
                oldSelectedIndex = SelectedIndex;
            }

            var item = ItemsDictionary[SelectedIndex];
            var oldSelectedItem = ItemsDictionary[oldSelectedIndex];

            ActiveBlock.Width = Math.Max(0, item.ActualWidth);
            Point relativePoint = item.TransformToAncestor(ItemsContainer).Transform(new Point(0, 0));
            double scrollX = relativePoint.X < 0 ? 0 : relativePoint.X;

            var dur = (instant || !SystemParameters.ClientAreaAnimation)
                ? new Duration(TimeSpan.Zero)
                : new Duration(TimeSpan.FromMilliseconds(180));
            scrollAnimation.Duration = dur;
            fontColorAnimation.Duration = dur;
            oldFontColorAnimation.Duration = dur;
            scrollAnimation.To = scrollX;

            fontColorAnimation.To = SelectedTextColor;
            Storyboard.SetTarget(fontColorAnimation, item);

            if (oldSelectedIndex != SelectedIndex)
            {
                oldSelectedItem.FontWeight = FontWeights.Normal;
                Storyboard.SetTarget(oldFontColorAnimation, oldSelectedItem);
                if (!storyboard.Children.Contains(oldFontColorAnimation))
                {
                    storyboard.Children.Add(oldFontColorAnimation);
                }
            }
            else
            {
                storyboard.Children.Remove(oldFontColorAnimation);
            }
            item.FontWeight = FontWeights.SemiBold;
            storyboard.Begin();
        }

        private void Reset()
        {
            for (int i = 0; i < ItemsDictionary.Count; i++)
            {
                var text = ItemsDictionary[i];
                if (i == SelectedIndex)
                {
                    text.Foreground = new SolidColorBrush(SelectedTextColor);
                    text.FontWeight = FontWeights.SemiBold;
                }
                else
                {
                    text.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569"));
                    text.FontWeight = FontWeights.Normal;
                }
            }
        }
    }
}
