using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using UI.Controls.Charts.Model;
using UI.Controls.Select;

namespace UI.Models
{
    public class ActivityBarItem
    {
        public string Label { get; set; }
        public string TooltipText { get; set; }
        public double BarHeight { get; set; }
        public string BarColor { get; set; }
    }

    public class RankedAppItem
    {
        public Core.Models.AppModel App { get; set; }
        public string Name { get; set; }
        public string IconFile { get; set; }
        public string DurationText { get; set; }
        public string PercentText { get; set; }
        public double ProgressRatio { get; set; }
        public string BarColor { get; set; }
    }

    public class CategorySummaryItem
    {
        public int CategoryID { get; set; }
        public string Name { get; set; }
        public string Color { get; set; }
        public string SummaryText { get; set; }
    }

    public class IndexPageModel : ModelBase
    {
        private ObservableCollection<string> TabbarData_;
        /// <summary>
        /// tabbar data
        /// </summary>
        public ObservableCollection<string> TabbarData
        {
            get { return TabbarData_; }
            set { TabbarData_ = value; OnPropertyChanged(); }
        }

        private int TabbarSelectedIndex_;
        /// <summary>
        /// tabbar selected item index
        /// </summary>
        public int TabbarSelectedIndex
        {
            get { return TabbarSelectedIndex_; }
            set
            {
                TabbarSelectedIndex_ = value;
                OnPropertyChanged();
            }
        }

        private DateTime Date_;
        public DateTime Date { get { return Date_; } set { Date_ = value; OnPropertyChanged(); } }

        private List<SelectItemModel> WeekOptions_;
        public List<SelectItemModel> WeekOptions { get { return WeekOptions_; } set { WeekOptions_ = value; OnPropertyChanged(); } }

        private SelectItemModel SelectedWeek_;
        public SelectItemModel SelectedWeek { get { return SelectedWeek_; } set { SelectedWeek_ = value; OnPropertyChanged(); } }

        private string WeekDateStr_;
        public string WeekDateStr { get { return WeekDateStr_; } set { WeekDateStr_ = value; OnPropertyChanged(); } }

        private DateTime MonthDate_;
        public DateTime MonthDate { get { return MonthDate_; } set { MonthDate_ = value; OnPropertyChanged(); } }

        private DateTime YearDate_;
        public DateTime YearDate { get { return YearDate_; } set { YearDate_ = value; OnPropertyChanged(); } }

        private string UsagePieTitle_;
        public string UsagePieTitle { get { return UsagePieTitle_; } set { UsagePieTitle_ = value; OnPropertyChanged(); } }

        private string UsageTotalLabel_;
        public string UsageTotalLabel { get { return UsageTotalLabel_; } set { UsageTotalLabel_ = value; OnPropertyChanged(); } }

        private string UsageTotalTime_;
        public string UsageTotalTime { get { return UsageTotalTime_; } set { UsageTotalTime_ = value; OnPropertyChanged(); } }

        private string PeakSlotText_;
        public string PeakSlotText { get { return PeakSlotText_; } set { PeakSlotText_ = value; OnPropertyChanged(); } }

        private string ActiveAppCountText_;
        public string ActiveAppCountText { get { return ActiveAppCountText_; } set { ActiveAppCountText_ = value; OnPropertyChanged(); } }

        private string FocusInsightText_;
        public string FocusInsightText { get { return FocusInsightText_; } set { FocusInsightText_ = value; OnPropertyChanged(); } }

        private string PrimaryAppName_;
        public string PrimaryAppName { get { return PrimaryAppName_; } set { PrimaryAppName_ = value; OnPropertyChanged(); } }

        private string PrimaryAppSubtext_;
        public string PrimaryAppSubtext { get { return PrimaryAppSubtext_; } set { PrimaryAppSubtext_ = value; OnPropertyChanged(); } }

        private string PeriodDeltaText_;
        public string PeriodDeltaText { get { return PeriodDeltaText_; } set { PeriodDeltaText_ = value; OnPropertyChanged(); } }

        private string PeriodDeltaColor_ = "#526071";
        public string PeriodDeltaColor { get { return PeriodDeltaColor_; } set { PeriodDeltaColor_ = value; OnPropertyChanged(); } }

        private string LoadErrorText_;
        public string LoadErrorText { get { return LoadErrorText_; } set { LoadErrorText_ = value; OnPropertyChanged(); } }

        private bool HasData_;
        public bool HasData { get { return HasData_; } set { HasData_ = value; OnPropertyChanged(); } }

        private bool HasError_;
        public bool HasError { get { return HasError_; } set { HasError_ = value; OnPropertyChanged(); } }

        private List<ActivityBarItem> ActivityBars_;
        public List<ActivityBarItem> ActivityBars { get { return ActivityBars_; } set { ActivityBars_ = value; OnPropertyChanged(); } }

        private List<RankedAppItem> TopRankedApps_;
        public List<RankedAppItem> TopRankedApps { get { return TopRankedApps_; } set { TopRankedApps_ = value; OnPropertyChanged(); } }

        private List<CategorySummaryItem> CategorySummaries_;
        public List<CategorySummaryItem> CategorySummaries { get { return CategorySummaries_; } set { CategorySummaries_ = value; OnPropertyChanged(); } }


        private List<ChartsDataModel> WeekData_;
        /// <summary>
        /// week data
        /// </summary>
        public List<ChartsDataModel> WeekData
        {
            get { return WeekData_; }
            set { WeekData_ = value; OnPropertyChanged(); }
        }

        private List<ChartsDataModel> AppUsagePieData_;
        /// <summary>
        /// 今日或本周的应用使用时长占比
        /// </summary>
        public List<ChartsDataModel> AppUsagePieData
        {
            get { return AppUsagePieData_; }
            set { AppUsagePieData_ = value; OnPropertyChanged(); }
        }

        private bool IsLoading_;
        public bool IsLoading { get { return IsLoading_; } set { IsLoading_ = value; OnPropertyChanged(); } }

        private ContextMenu AppContextMenu_;
        public ContextMenu AppContextMenu { get { return AppContextMenu_; } set { AppContextMenu_ = value; OnPropertyChanged(); } }

        private int FrequentUseNum_;
        /// <summary>
        /// 最为频繁条数
        /// </summary>
        public int FrequentUseNum { get { return FrequentUseNum_; } set { FrequentUseNum_ = value; OnPropertyChanged(); } }
        private int MoreNum_;
        /// <summary>
        /// 更多条数
        /// </summary>
        public int MoreNum { get { return MoreNum_; } set { MoreNum_ = value; OnPropertyChanged(); } }

        private List<ChartsDataModel> WebFrequentUseData_;
        /// <summary>
        /// 网页最为频繁数据
        /// </summary>
        public List<ChartsDataModel> WebFrequentUseData
        {
            get { return WebFrequentUseData_; }
            set { WebFrequentUseData_ = value; OnPropertyChanged(); }
        }
        private SelectItemModel MoreType_;
        /// <summary>
        /// 更多展示数据类型（0=应用/1=网页）
        /// </summary>
        public SelectItemModel MoreType { get { return MoreType_; } set { MoreType_ = value; OnPropertyChanged(); } }

        private List<ChartsDataModel> AppMoreData_;
        /// <summary>
        /// 应用更多数据
        /// </summary>
        public List<ChartsDataModel> AppMoreData
        {
            get { return AppMoreData_; }
            set { AppMoreData_ = value; OnPropertyChanged(); }
        }
        private List<ChartsDataModel> WebMoreData_;
        /// <summary>
        /// 网页更多数据
        /// </summary>
        public List<ChartsDataModel> WebMoreData
        {
            get { return WebMoreData_; }
            set { WebMoreData_ = value; OnPropertyChanged(); }
        }
        private ContextMenu WebSiteContextMenu_;
        /// <summary>
        /// 网站右键菜单
        /// </summary>
        public ContextMenu WebSiteContextMenu { get { return WebSiteContextMenu_; } set { WebSiteContextMenu_ = value; OnPropertyChanged(); } }
    }
}
