using System;
using System.Reflection;

namespace UI.Models
{
    // One browsing selection for the window. Settings/export/delete ranges are independent.
    public static class SharedDateSelection
    {
        public static DateTime Date { get; private set; } = DateTime.Today;
        public static int Period { get; private set; }
        [ThreadStatic] private static bool applying;
        public static bool IsApplying => applying;
        private static ModelBase active;
        private static readonly string[] DateProperties =
            { "Date", "ChartDate", "DayDate", "WeekDate", "MonthDate", "YearDate", "EndDate" };

        private static PropertyInfo Property(ModelBase model, string name) => model.GetType().GetProperty(name);

        private static bool SupportsDates(ModelBase model) => model != null &&
            (Property(model, "EndDate") != null || Property(model, "TabbarSelectedIndex") != null &&
            (Property(model, "Date") != null || Property(model, "ChartDate") != null || Property(model, "DayDate") != null));

        public static DateTime[] WeekRange(DateTime date)
        {
            var monday = date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
            return new[] { monday, monday.AddDays(6) };
        }

        public static void Observe(ModelBase model, string name)
        {
            if (applying || !ReferenceEquals(active, model)) return;
            if (name == "TabbarSelectedIndex")
            {
                Period = (int)Property(model, name).GetValue(model);
            }
            else if (Array.IndexOf(DateProperties, name) >= 0)
            {
                var value = (DateTime)Property(model, name).GetValue(model);
                if (value == DateTime.MinValue) return;
                Date = value.Date;
                if (name == "EndDate" || model is DetailPageModel && name == "ChartDate") Period = 0;
            }
            else return;
            SetFields(model);
        }

        private static void SetFields(ModelBase model)
        {
            applying = true;
            try
            {
                foreach (var name in DateProperties)
                {
                    var property = Property(model, name);
                    if (property != null && property.CanWrite && (DateTime)property.GetValue(model) != Date)
                        property.SetValue(model, Date);
                }
                var period = Property(model, "TabbarSelectedIndex");
                if (period != null && (int)period.GetValue(model) != Period)
                    period.SetValue(model, Period);
            }
            finally { applying = false; }
        }

        public static void Activate(ModelBase model)
        {
            active = SupportsDates(model) ? model : null;
            if (active == null) return;
            SetFields(model);
            // Notify once after all filter fields are consistent, including cached back-navigation pages.
            active = null;
            try
            {
                if (Property(model, "EndDate") != null) model.OnPropertyChanged("EndDate");
                else
                {
                    if (model is DetailPageModel) model.OnPropertyChanged("Date");
                    model.OnPropertyChanged("TabbarSelectedIndex");
                }
            }
            finally { active = model; }
        }
    }
}
