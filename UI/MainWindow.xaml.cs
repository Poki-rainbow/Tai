using Core;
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
using UI.Controls.Window;
using UI.Servicers;

namespace UI
{
    /// <summary>
    /// MainWindow.xaml 的交互逻辑
    /// </summary>
    public partial class MainWindow : DefaultWindow
    {
        public MainWindow()
        {
            InitializeComponent();
            Activated += MainWindow_Activated;
            PreviewKeyDown += MainWindow_PreviewKeyDown;
        }

        private void MainWindow_Activated(object sender, EventArgs e)
        {
            if (DataContext is UI.ViewModels.MainViewModel vm)
            {
                vm.NotifyWindowActivated();
            }
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (DataContext is UI.ViewModels.MainViewModel vm)
                {
                    if (vm.Uri != nameof(UI.Views.DataPage))
                    {
                        vm.Uri = nameof(UI.Views.DataPage);
                    }
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
                    {
                        FocusSearchBox(this);
                    }));
                    e.Handled = true;
                }
            }
        }

        private static bool FocusSearchBox(DependencyObject parent)
        {
            if (parent == null) return false;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is TextBox tb && tb.Name == "ASearchBox" && tb.IsVisible)
                {
                    tb.Focus();
                    tb.SelectAll();
                    return true;
                }
                if (FocusSearchBox(child)) return true;
            }
            return false;
        }
    }
}
