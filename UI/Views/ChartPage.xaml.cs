using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using UI.Controls.Charts.Model;
using UI.ViewModels;

namespace UI.Views
{
    /// <summary>
    /// ChartPage.xaml 的交互逻辑
    /// </summary>
    public partial class ChartPage : Page
    {
        public ChartPage(ChartPageVM vm)
        {
            InitializeComponent();
            DataContext = vm;
        }

        private void ChartPage_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateAdaptiveLayout();
        }

        private void ChartPage_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateAdaptiveLayout();
        }

        private void UpdateAdaptiveLayout()
        {
            if (AppContentRoot == null)
            {
                return;
            }

            // The page has a 20px outer margin on both sides. Use all remaining
            // room so maximized windows do not leave a large unused area.
            double availableWidth = Math.Max(320, ActualWidth - 40);
            AppSummaryGrid.Width = availableWidth;

            // Two large cards need enough room for the chart and the pie labels.
            // Below this breakpoint WrapPanel naturally moves the pie to a new row.
            TimeChartSection.Width = availableWidth - 10;

            FrequentChartSection.Width = availableWidth - 10;
        }
    }
}
