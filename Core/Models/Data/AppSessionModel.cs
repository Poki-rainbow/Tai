using System;

namespace Core.Models.Data
{
    /// <summary>
    /// 一次连续的应用前台使用会话。
    /// </summary>
    public class AppSessionModel
    {
        public int ID { get; set; }
        public int AppModelID { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public int Duration { get; set; }
        public string AppName { get; set; }
        public string AppAlias { get; set; }
        public string AppDescription { get; set; }
        public string IconFile { get; set; }
    }
}
