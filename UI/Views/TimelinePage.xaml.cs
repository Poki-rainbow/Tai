using System.Windows.Controls;
using UI.ViewModels;

namespace UI.Views
{
    public partial class TimelinePage : Page
    {
        public TimelinePage(TimelinePageVM vm)
        {
            InitializeComponent();
            DataContext = vm;
        }
    }
}
