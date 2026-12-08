using System;
using System.Collections.Generic;
using UI.Controls.Select;

namespace UI.Models
{
    public class TimelineSessionItem
    {
        public int AppID { get; set; }
        public string AppName { get; set; }
        public string IconFile { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public int Duration { get; set; }
        public string Color { get; set; }
        public string TimeRangeText { get; set; }
        public string DurationText { get; set; }
        public bool IsHiddenInChart { get; set; }
    }

    public class TimelineLegendItem
    {
        public string AppName { get; set; }
        public string Color { get; set; }
        public string DurationText { get; set; }
    }

    public class TimelineWebSiteItem
    {
        public Core.Models.Db.WebSiteModel Site { get; set; }
        public string Title { get; set; }
        public string Domain { get; set; }
        public string DurationText { get; set; }
    }

    public class TimelinePageModel : ModelBase
    {
        private DateTime EndDate_;
        public DateTime EndDate { get { return EndDate_; } set { EndDate_ = value; OnPropertyChanged(); } }

        private List<SelectItemModel> RangeOptions_;
        public List<SelectItemModel> RangeOptions { get { return RangeOptions_; } set { RangeOptions_ = value; OnPropertyChanged(); } }

        private SelectItemModel SelectedRange_;
        public SelectItemModel SelectedRange { get { return SelectedRange_; } set { SelectedRange_ = value; OnPropertyChanged(); } }

        private List<TimelineSessionItem> Sessions_;
        public List<TimelineSessionItem> Sessions { get { return Sessions_; } set { Sessions_ = value; OnPropertyChanged(); } }

        private List<TimelineLegendItem> Legend_;
        public List<TimelineLegendItem> Legend { get { return Legend_; } set { Legend_ = value; OnPropertyChanged(); } }

        private string TimelineTitle_;
        public string TimelineTitle { get { return TimelineTitle_; } set { TimelineTitle_ = value; OnPropertyChanged(); } }

        private string TimelineHint_;
        public string TimelineHint { get { return TimelineHint_; } set { TimelineHint_ = value; OnPropertyChanged(); } }

        private string SelectedDateText_;
        public string SelectedDateText { get { return SelectedDateText_; } set { SelectedDateText_ = value; OnPropertyChanged(); } }

        private double ChartHeight_ = 420;
        public double ChartHeight { get { return ChartHeight_; } set { ChartHeight_ = value; OnPropertyChanged(); } }

        private string EmptyChartText_ = "这一天还没有精确的应用使用记录";
        public string EmptyChartText { get { return EmptyChartText_; } set { EmptyChartText_ = value; OnPropertyChanged(); } }

        private string HiddenSummaryText_;
        public string HiddenSummaryText { get { return HiddenSummaryText_; } set { HiddenSummaryText_ = value; OnPropertyChanged(); } }

        private bool HasRecordedSessions_;
        public bool HasRecordedSessions { get { return HasRecordedSessions_; } set { HasRecordedSessions_ = value; OnPropertyChanged(); } }

        private bool ShowAllRecorded_;
        public bool ShowAllRecorded { get { return ShowAllRecorded_; } set { ShowAllRecorded_ = value; OnPropertyChanged(); } }

        private string ToggleAllRecordedText_ = "查看全部已记录片段";
        public string ToggleAllRecordedText { get { return ToggleAllRecordedText_; } set { ToggleAllRecordedText_ = value; OnPropertyChanged(); } }

        private List<TimelineSessionItem> AllRecordedSessions_;
        public List<TimelineSessionItem> AllRecordedSessions { get { return AllRecordedSessions_; } set { AllRecordedSessions_ = value; OnPropertyChanged(); } }

        private bool ShowHourlyWebSites_;
        public bool ShowHourlyWebSites { get { return ShowHourlyWebSites_; } set { ShowHourlyWebSites_ = value; OnPropertyChanged(); } }

        private string HourlyWebSitesTitle_;
        public string HourlyWebSitesTitle { get { return HourlyWebSitesTitle_; } set { HourlyWebSitesTitle_ = value; OnPropertyChanged(); } }

        private string HourlyWebSitesEmptyText_;
        public string HourlyWebSitesEmptyText { get { return HourlyWebSitesEmptyText_; } set { HourlyWebSitesEmptyText_ = value; OnPropertyChanged(); } }

        private bool HasHourlyWebSites_;
        public bool HasHourlyWebSites { get { return HasHourlyWebSites_; } set { HasHourlyWebSites_ = value; OnPropertyChanged(); } }

        private int SelectedBrowserAppID_;
        public int SelectedBrowserAppID { get { return SelectedBrowserAppID_; } set { SelectedBrowserAppID_ = value; OnPropertyChanged(); } }

        private List<TimelineWebSiteItem> HourlyWebSites_;
        public List<TimelineWebSiteItem> HourlyWebSites { get { return HourlyWebSites_; } set { HourlyWebSites_ = value; OnPropertyChanged(); } }

        private System.Collections.ObjectModel.ObservableCollection<string> RangeModeTabs_;
        public System.Collections.ObjectModel.ObservableCollection<string> RangeModeTabs { get { return RangeModeTabs_; } set { RangeModeTabs_ = value; OnPropertyChanged(); } }

        private int RangeModeIndex_;
        public int RangeModeIndex { get { return RangeModeIndex_; } set { RangeModeIndex_ = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowFullDay)); } }

        public bool ShowFullDay => RangeModeIndex == 1;

        private string DayFocusSummary_;
        public string DayFocusSummary { get { return DayFocusSummary_; } set { DayFocusSummary_ = value; OnPropertyChanged(); } }

        private bool HasError_;
        public bool HasError { get { return HasError_; } set { HasError_ = value; OnPropertyChanged(); } }

        private string LoadErrorText_;
        public string LoadErrorText { get { return LoadErrorText_; } set { LoadErrorText_ = value; OnPropertyChanged(); } }
    }
}
