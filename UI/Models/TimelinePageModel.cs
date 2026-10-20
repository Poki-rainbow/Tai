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
    }

    public class TimelineLegendItem
    {
        public string AppName { get; set; }
        public string Color { get; set; }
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
    }
}
