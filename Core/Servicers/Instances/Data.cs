using Core.Librarys.SQLite;
using Core.Models;
using Core.Servicers.Interfaces;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Data.Entity;
using System.Windows.Threading;
using Core.Models.Data;
using Core.Librarys;
using Npoi.Mapper;
using System.IO;
using CsvHelper;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;

namespace Core.Servicers.Instances
{
    public class Data : IData
    {
        // 时间轴只用于展示连续的前台使用，过滤极短闪切并合并短暂打断，
        // 不影响 DailyLog / HoursLog 中的完整统计时长。
        private const int TimelineSessionMinimumSeconds = 2;
        private const int TimelineSessionMergeGapSeconds = 2;

        public sealed class AppLastUsedRow
        {
            public int AppModelID { get; set; }
            public DateTime LastUsedTime { get; set; }
        }

        // 只映射会话表实际存储的列。AppSessionModel 还包含展示用的应用字段，
        // 用于此查询会导致 SQLite 在解析不存在的列时抛出 NoMem 错误。
        public sealed class AppSessionStorageRow
        {
            public int ID { get; set; }
            public int AppModelID { get; set; }
            public DateTime StartTime { get; set; }
            public DateTime EndTime { get; set; }
            public int Duration { get; set; }
        }

        private readonly IAppData _appData;
        private readonly IDatabase _database;
        public Data(IAppData appData_, IDatabase database_)
        {
            _appData = appData_;
            _database = database_;
            EnsureAppSessionTable();
        }

        private void EnsureAppSessionTable()
        {
            try
            {
                Directory.CreateDirectory(Path.Combine(FileHelper.GetRootDirectory(), "Data"));
                using (var db = _database.GetWriterContext())
                {
                    db.Database.ExecuteSqlCommand("CREATE TABLE IF NOT EXISTS AppSessionModels (ID INTEGER PRIMARY KEY AUTOINCREMENT, AppModelID INTEGER NOT NULL, StartTime datetime NOT NULL, EndTime datetime NOT NULL, Duration int NOT NULL DEFAULT 0)");
                    db.Database.ExecuteSqlCommand("CREATE INDEX IF NOT EXISTS IX_AppSessionModels_StartTime ON AppSessionModels(StartTime)");
                    db.Database.ExecuteSqlCommand("CREATE INDEX IF NOT EXISTS IX_AppSessionModels_AppModelID ON AppSessionModels(AppModelID)");
                    EnsureIndex(db, "DailyLogModels", "IX_DailyLogModels_Date_AppModelID", "Date, AppModelID");
                    EnsureIndex(db, "HoursLogModels", "IX_HoursLogModels_DataTime_AppModelID", "DataTime, AppModelID");
                    EnsureIndex(db, "WebBrowseLogModels", "IX_WebBrowseLogModels_LogTime_UrlId", "LogTime, UrlId");
                    EnsureIndex(db, "WebUrlModels", "IX_WebUrlModels_Url", "Url");
                }
            }
            catch (Exception e)
            {
                Logger.Error("EnsureAppSessionTable error: " + e);
            }
            finally
            {
                _database.CloseWriter();
            }
        }

        private void EnsureIndex(TaiDbContext db, string table, string index, string columns)
        {
            if (db.Database.SqlQuery<long>("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = @p0", table).Single() > 0)
            {
                db.Database.ExecuteSqlCommand($"CREATE INDEX IF NOT EXISTS {index} ON {table}({columns})");
            }
        }

        public void UpdateAppDuration(string process_, int duration_, DateTime startTime_)
        {
            //  过滤无效值
            if (string.IsNullOrEmpty(process_) || duration_ <= 0 || startTime_ == DateTime.MinValue) return;

            Logger.Info($"UpdateAppDuration,process:{process_},duration:{duration_},start:{startTime_}");
            var startDataTime = new DateTime(startTime_.Year, startTime_.Month, startTime_.Day, startTime_.Hour, 0, 0);
            var endTime = startDataTime;
            var durationHoursData = new Dictionary<DateTime, int>();
            int remaining = duration_;
            int available = 3600 - startTime_.Minute * 60 - startTime_.Second;
            while (true)
            {
                int duration = Math.Min(remaining, available);
                durationHoursData.Add(endTime, duration);
                remaining -= duration;
                if (remaining == 0)
                {
                    break;
                }

                endTime = endTime.AddHours(1);
                available = 3600;
            }

            var durationDayData = durationHoursData.GroupBy(m => m.Key.Date)
                .ToDictionary(m => m.Key, m => m.Sum(item => item.Value));
            var endDayTime = endTime.Date;

            try
            {
                using (var db = _database.GetWriterContext())
                {
                    var app = db.App.Where(m => m.Name == process_).FirstOrDefault();
                    if (app == null)
                    {
                        return;
                    }

                    // 未提交的事务在释放时回滚会话与汇总。
                    using (var transaction = db.Database.BeginTransaction())
                    {
                        if (duration_ >= TimelineSessionMinimumSeconds)
                        {
                            DateTime sessionEndTime = startTime_.AddSeconds(duration_);
                            var previousSession = db.Database.SqlQuery<AppSessionStorageRow>(
                                "SELECT ID, AppModelID, StartTime, EndTime, Duration FROM AppSessionModels WHERE AppModelID = @p0 ORDER BY EndTime DESC LIMIT 1",
                                app.ID).FirstOrDefault();
                            TimeSpan gap = previousSession == null
                                ? TimeSpan.MaxValue
                                : startTime_ - previousSession.EndTime;

                            if (previousSession != null && gap >= TimeSpan.Zero && gap.TotalSeconds <= TimelineSessionMergeGapSeconds)
                            {
                                db.Database.ExecuteSqlCommand(
                                    "UPDATE AppSessionModels SET EndTime = @p0, Duration = @p1 WHERE ID = @p2",
                                    sessionEndTime, previousSession.Duration + duration_, previousSession.ID);
                            }
                            else
                            {
                                db.Database.ExecuteSqlCommand(
                                    "INSERT INTO AppSessionModels (AppModelID, StartTime, EndTime, Duration) VALUES (@p0, @p1, @p2, @p3)",
                                    app.ID, startTime_, sessionEndTime, duration_);
                            }
                        }

                        //  更新app累计总时长
                        app.TotalTime += duration_;

                        //  更新每日数据
                        var dailyLogs = db.DailyLog.Where(m => m.Date >= startTime_.Date && m.Date <= endDayTime && m.AppModelID == app.ID).ToList();
                        foreach (var item in durationDayData)
                        {
                            var log = dailyLogs.Where(m => m.Date == item.Key).FirstOrDefault();
                            if (log == null)
                            {
                                //数据库中没有时则创建
                                db.DailyLog.Add(new DailyLogModel()
                                {
                                    Date = item.Key,
                                    AppModelID = app.ID,
                                    Time = item.Value,
                                });
                            }
                            else
                            {
                                int time = log.Time + item.Value;
                                log.Time = time > 86400 ? 86400 : time;
                            }
                        }
                        //  更新时段数据
                        var hoursLogs = db.HoursLog.Where(m => m.DataTime >= startDataTime && m.DataTime <= endTime && m.AppModelID == app.ID).ToList();
                        foreach (var item in durationHoursData)
                        {
                            var log = hoursLogs.Where(m => m.DataTime == item.Key).FirstOrDefault();
                            if (log == null)
                            {
                                //  没有记录时创建
                                db.HoursLog.Add(new HoursLogModel()
                                {
                                    DataTime = item.Key,
                                    AppModelID = app.ID,
                                    Time = item.Value
                                });
                            }
                            else
                            {
                                int time = log.Time + item.Value;
                                log.Time = time > 3600 ? 3600 : time;
                            }
                        }
                        db.SaveChanges();
                        transaction.Commit();
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Error($"UpdateAppDuration error!Process:{process_},Duration:{duration_},StartDateTime:{startTime_}.\r\nError:\r\n{e}");
            }
            finally
            {
                _database.CloseWriter();
            }
        }

        public List<DailyLogModel> GetTodaylogList()
        {
            using (var db = _database.GetReaderContext())
            {
                var today = DateTime.Now.Date;
                var res = db.DailyLog.Where(m => m.Date == today && m.AppModelID != 0);
                return res.ToList();
            }
        }

        public List<AppSessionModel> GetAppSessions(DateTime start, DateTime end)
        {
            DateTime startTime = start.Date;
            DateTime endTime = end.Date.AddDays(1);
            try
            {
                using (var db = _database.GetReaderContext())
                {
                    const string sql = @"SELECT s.ID, s.AppModelID, s.StartTime, s.EndTime, s.Duration,
                                                a.Name AS AppName, a.Alias AS AppAlias,
                                                a.Description AS AppDescription, a.IconFile AS IconFile
                                         FROM AppSessionModels s
                                         LEFT JOIN AppModels a ON a.ID = s.AppModelID
                                         WHERE s.EndTime > @p0 AND s.StartTime < @p1
                                         ORDER BY s.StartTime";
                    return db.Database.SqlQuery<AppSessionModel>(sql, startTime, endTime).ToList();
                }
            }
            catch (Exception e)
            {
                Logger.Error("GetAppSessions error: " + e);
                return new List<AppSessionModel>();
            }
        }

        public Dictionary<int, DateTime> GetAppLastUsedTimes()
        {
            try
            {
                using (var db = _database.GetReaderContext())
                {
                    const string sql = @"SELECT AppModelID, MAX(EndTime) AS LastUsedTime
                                         FROM AppSessionModels
                                         GROUP BY AppModelID";
                    return db.Database.SqlQuery<AppLastUsedRow>(sql)
                        .ToList()
                        .ToDictionary(m => m.AppModelID, m => m.LastUsedTime);
                }
            }
            catch (Exception e)
            {
                Logger.Error("GetAppLastUsedTimes error: " + e);
                return new Dictionary<int, DateTime>();
            }
        }

        public IEnumerable<DailyLogModel> GetDateRangelogList(DateTime start, DateTime end, int take = -1, int skip = -1)
        {

            IEnumerable<AppModel> apps = _appData.GetAllApps();

            using (var db = _database.GetReaderContext())
            {
                var data = db.DailyLog
                .Where(m => m.Date >= start && m.Date <= end && m.AppModelID != 0)
                .GroupBy(m => m.AppModelID)
                .Select(m => new
                {
                    Time = m.Sum(a => a.Time),
                    Date = m.FirstOrDefault().Date,
                    AppID = m.FirstOrDefault().AppModelID
                });
                if (skip > 0 && take > 0)
                {
                    data = data.OrderByDescending(m => m.Time).Skip(skip).Take(take);
                }
                else if (skip > 0)
                {
                    data = data.OrderByDescending(m => m.Time).Skip(skip);
                }
                else if (take > 0)
                {
                    data = data.OrderByDescending(m => m.Time).Take(take);
                }
                else
                {
                    data = data.OrderByDescending(m => m.Time);
                }



                //: db.DailyLog
                //.Where(m => m.Date >= start && m.Date <= end && m.AppModelID != 0)
                //.GroupBy(m => m.AppModelID)
                //.Select(m => new
                //{
                //    Time = m.Sum(a => a.Time),
                //    Date = m.FirstOrDefault().Date,
                //    AppID = m.FirstOrDefault().AppModelID
                //})
                //.OrderByDescending(m => m.Time)
                //.Take(take);

                var res = data
                .ToList()
                .Select(m => new DailyLogModel
                {
                    Time = m.Time,
                    Date = m.Date,
                    AppModelID = m.AppID
                }).ToList();

                foreach (var log in res)
                {
                    log.AppModel = _appData.GetApp(log.AppModelID);
                }

                return res;
            }
        }

        public IEnumerable<DailyLogModel> GetThisWeeklogList()
        {
            DateTime weekStartDate = DateTime.Now, weekEndDate = DateTime.Now;
            if (DateTime.Now.DayOfWeek == DayOfWeek.Monday)
            {
                weekStartDate = DateTime.Now.Date;
                weekEndDate = DateTime.Now.Date.AddDays(6);
            }
            else
            {
                int weekNum = (int)DateTime.Now.DayOfWeek;
                if (weekNum == 0)
                {
                    weekNum = 7;
                }
                weekNum -= 1;
                weekStartDate = DateTime.Now.Date.AddDays(-weekNum);
                weekEndDate = weekStartDate.Date.AddDays(6);
            }

            return GetDateRangelogList(weekStartDate, weekEndDate);
        }

        public IEnumerable<DailyLogModel> GetLastWeeklogList()
        {
            DateTime weekStartDate = DateTime.Now, weekEndDate = DateTime.Now;

            int weekNum = (int)DateTime.Now.DayOfWeek;
            if (weekNum == 0)
            {
                weekNum = 7;
            }


            weekStartDate = DateTime.Now.Date.AddDays(-6 - weekNum);
            weekEndDate = weekStartDate.AddDays(6);

            return GetDateRangelogList(weekStartDate, weekEndDate);
        }

        public List<DailyLogModel> GetProcessMonthLogList(int appID, DateTime month)
        {
            //var app = appData.GetApp(processName);
            //if (app == null)
            //{
            //    return new List<DailyLogModel>();
            //}
            using (var db = _database.GetReaderContext())
            {

                var res = db.DailyLog.Include(m => m.AppModel).Where(
                m =>
                m.Date.Year == month.Year
                && m.Date.Month == month.Month
                && m.AppModelID == appID
                );
                if (res != null)
                {
                    return res.ToList();
                }
                return new List<DailyLogModel>();
            }
        }


        public void Clear(int appID, DateTime month)
        {
            DateTime rangeStart = new DateTime(month.Year, month.Month, 1, 0, 0, 0);
            DateTime rangeEndExclusive = rangeStart.AddMonths(1);

            try
            {
                using (var db = _database.GetWriterContext())
                using (var tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        db.Database.ExecuteSqlCommand(
                            "DELETE FROM DailyLogModels WHERE AppModelID = @p0 AND Date >= @p1 AND Date < @p2",
                            appID, rangeStart, rangeEndExclusive);
                        db.Database.ExecuteSqlCommand(
                            "DELETE FROM HoursLogModels WHERE AppModelID = @p0 AND DataTime >= @p1 AND DataTime < @p2",
                            appID, rangeStart, rangeEndExclusive);
                        TrimOrDeleteSessionsInRange(db, rangeStart, rangeEndExclusive, appID);
                        RecalculateAppTotalTime(db, appID);
                        tx.Commit();
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
            finally
            {
                _database.CloseWriter();
            }
        }

        public DailyLogModel GetProcess(int appID, DateTime day)
        {


            using (var db = _database.GetReaderContext())
            {


                var res = db.DailyLog.Where(m =>
            m.AppModelID == appID
            && m.Date.Year == day.Year
            && m.Date.Month == day.Month
            && m.Date.Day == day.Day);
                if (res != null)
                {
                    return res.FirstOrDefault();
                }
                return null;
            }
        }

        public struct CategoryHoursDataModel
        {
            public int Total { get; set; }
            public int CategoryID { get; set; }
            public DateTime Time { get; set; }

        }

        public List<ColumnDataModel> GetCategoryHoursData(DateTime date)
        {
            using (var db = _database.GetReaderContext())
            {
                //  查出有数据的分类

                //var categorys = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,HoursLogModels.DataTime as Time from HoursLogModels join AppModels on AppModels.ID=HoursLogModels.AppModelID where AppModels.CategoryID<>0 and HoursLogModels.DataTime>='" + date.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and HoursLogModels.DataTime<= '" + date.Date.ToString("yyyy-MM-dd 23:59:59") + "' GROUP BY AppModels.CategoryID ").ToArray();


                //var data = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,HoursLogModels.DataTime as Time from HoursLogModels join AppModels on AppModels.ID=HoursLogModels.AppModelID where AppModels.CategoryID<>0 and HoursLogModels.DataTime>='" + date.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and HoursLogModels.DataTime<= '" + date.Date.ToString("yyyy-MM-dd 23:59:59") + "' GROUP BY AppModels.CategoryID,HoursLogModels.DataTime ").ToArray();
                var categorys = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,HoursLogModels.DataTime as Time from HoursLogModels join AppModels on AppModels.ID=HoursLogModels.AppModelID where  HoursLogModels.DataTime>='" + date.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and HoursLogModels.DataTime<= '" + date.Date.ToString("yyyy-MM-dd 23:59:59") + "' GROUP BY AppModels.CategoryID ").OrderByDescending(m => m.CategoryID).ToArray();


                var data = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,HoursLogModels.DataTime as Time from HoursLogModels join AppModels on AppModels.ID=HoursLogModels.AppModelID where  HoursLogModels.DataTime>='" + date.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and HoursLogModels.DataTime<= '" + date.Date.ToString("yyyy-MM-dd 23:59:59") + "' GROUP BY AppModels.CategoryID,HoursLogModels.DataTime ").ToArray();

                List<ColumnDataModel> list = new List<ColumnDataModel>();
                foreach (var category in categorys)
                {
                    list.Add(new ColumnDataModel()
                    {
                        CategoryID = category.CategoryID,
                        Values = new double[24]
                    });
                }

                for (int i = 0; i < 24; i++)
                {
                    string hours = i < 10 ? "0" + i : i.ToString();
                    var time = date.ToString($"yyyy-MM-dd {hours}:00:00");
                    foreach (var category in categorys)
                    {
                        var log = data.Where(m => m.CategoryID == category.CategoryID && m.Time.ToString("yyyy-MM-dd HH:00:00") == time).FirstOrDefault();

                        var item = list.Where(m => m.CategoryID == category.CategoryID).FirstOrDefault();

                        item.Values[i] = log.Total;
                    }
                }
                return list;
            }
        }

        public List<ColumnDataModel> GetCategoryRangeData(DateTime start, DateTime end)
        {
            using (var db = _database.GetReaderContext())
            {
                //  查出有数据的分类

                //var categorys = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,DailyLogModels.Date as Time from DailyLogModels join AppModels on AppModels.ID=DailyLogModels.AppModelID where AppModels.CategoryID<>0 and DailyLogModels.Date>='" + start.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DailyLogModels.Date<= '" + end.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY AppModels.CategoryID").ToArray();


                //var data = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,DailyLogModels.Date as Time from DailyLogModels join AppModels on AppModels.ID=DailyLogModels.AppModelID where AppModels.CategoryID<>0 and DailyLogModels.Date>='" + start.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DailyLogModels.Date<= '" + end.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY AppModels.CategoryID,DailyLogModels.Date ").ToArray();
                var categorys = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,DailyLogModels.Date as Time from DailyLogModels join AppModels on AppModels.ID=DailyLogModels.AppModelID where  DailyLogModels.Date>='" + start.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DailyLogModels.Date<= '" + end.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY AppModels.CategoryID").OrderByDescending(m => m.CategoryID).ToArray();


                var data = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,DailyLogModels.Date as Time from DailyLogModels join AppModels on AppModels.ID=DailyLogModels.AppModelID where  DailyLogModels.Date>='" + start.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DailyLogModels.Date<= '" + end.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY AppModels.CategoryID,DailyLogModels.Date ").ToArray();

                var ts = end - start;
                var days = ts.TotalDays + 1;


                List<ColumnDataModel> list = new List<ColumnDataModel>();


                foreach (var category in categorys)
                {
                    list.Add(new ColumnDataModel()
                    {
                        CategoryID = category.CategoryID,
                        Values = new double[(int)days]
                    });
                }



                for (int i = 0; i < days; i++)
                {
                    string day = i < 10 ? "0" + i : i.ToString();
                    var time = start.AddDays(i).ToString($"yyyy-MM-dd 00:00:00");
                    Debug.WriteLine(time);
                    foreach (var category in categorys)
                    {
                        var log = data.Where(m => m.CategoryID == category.CategoryID && m.Time.ToString("yyyy-MM-dd 00:00:00") == time).FirstOrDefault();

                        var item = list.Where(m => m.CategoryID == category.CategoryID).FirstOrDefault();

                        item.Values[i] = log.Total;
                    }
                }
                return list;
            }
        }

        public List<ColumnDataModel> GetCategoryYearData(DateTime date)
        {
            using (var db = _database.GetReaderContext())
            {
                //  查出有数据的分类

                var dateArr = Time.GetYearDate(date);

                //var categorys = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,DailyLogModels.Date as Time from DailyLogModels join AppModels on AppModels.ID=DailyLogModels.AppModelID where AppModels.CategoryID<>0 and DailyLogModels.Date>='" + dateArr[0].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DailyLogModels.Date<= '" + dateArr[1].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY AppModels.CategoryID").ToArray();


                //var data = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,DailyLogModels.Date as Time from DailyLogModels join AppModels on AppModels.ID=DailyLogModels.AppModelID where AppModels.CategoryID<>0 and DailyLogModels.Date>='" + dateArr[0].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DailyLogModels.Date<= '" + dateArr[1].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY AppModels.CategoryID,DailyLogModels.Date ").ToArray();

                var categorys = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,DailyLogModels.Date as Time from DailyLogModels join AppModels on AppModels.ID=DailyLogModels.AppModelID where  DailyLogModels.Date>='" + dateArr[0].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DailyLogModels.Date<= '" + dateArr[1].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY AppModels.CategoryID").OrderByDescending(m => m.CategoryID).ToArray();


                var data = db.Database.SqlQuery<CategoryHoursDataModel>("select sum(Time) as Total,AppModels.CategoryID,DailyLogModels.Date as Time from DailyLogModels join AppModels on AppModels.ID=DailyLogModels.AppModelID where DailyLogModels.Date>='" + dateArr[0].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DailyLogModels.Date<= '" + dateArr[1].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY AppModels.CategoryID,DailyLogModels.Date ").ToArray();
                //var ts = end - start;
                //var days = ts.TotalDays + 1;


                List<ColumnDataModel> list = new List<ColumnDataModel>();


                foreach (var category in categorys)
                {
                    list.Add(new ColumnDataModel()
                    {
                        CategoryID = category.CategoryID,
                        Values = new double[12]
                    });
                }



                for (int i = 1; i < 13; i++)
                {
                    string month = i < 10 ? "0" + i : i.ToString();
                    var dayArr = Time.GetMonthDate(new DateTime(date.Year, i, 1));

                    Debug.WriteLine(dayArr);
                    foreach (var category in categorys)
                    {
                        var total = data.Where(m => m.CategoryID == category.CategoryID && m.Time >= dayArr[0] && m.Time <= dayArr[1]).Sum(m => m.Total);

                        var item = list.Where(m => m.CategoryID == category.CategoryID).FirstOrDefault();

                        item.Values[i - 1] = total;
                    }
                }
                return list;
            }
        }

        public struct ColumnItemDataModel
        {
            public int Total { get; set; }
            public int AppID { get; set; }
            public DateTime Time { get; set; }

        }

        public List<ColumnDataModel> GetAppDayData(int appID, DateTime date)
        {
            using (var db = _database.GetReaderContext())
            {

                var data = db.Database.SqlQuery<ColumnItemDataModel>("select sum(Time) as Total,AppModelID as AppID,DataTime as Time from HoursLogModels  where AppModelID=" + appID + " and DataTime>='" + date.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and DataTime<= '" + date.Date.ToString("yyyy-MM-dd 23:59:59") + "' GROUP BY AppModelID,DataTime ").ToArray();


                List<ColumnDataModel> list = new List<ColumnDataModel>();


                list.Add(new ColumnDataModel()
                {
                    AppId = appID,
                    Values = new double[24]
                });

                var item = list[0];

                for (int i = 0; i < 24; i++)
                {
                    string hours = i < 10 ? "0" + i : i.ToString();
                    var time = date.ToString($"yyyy-MM-dd {hours}:00:00");

                    var log = data.Where(m => m.Time.ToString("yyyy-MM-dd HH:00:00") == time).FirstOrDefault();



                    item.Values[i] = log.Total;
                }
                return list;
            }
        }

        public List<ColumnDataModel> GetAppRangeData(int appID, DateTime start, DateTime end)
        {
            using (var db = _database.GetReaderContext())
            {
                //  查出有数据的分类

                var data = db.Database.SqlQuery<ColumnItemDataModel>("select sum(Time) as Total,AppModelID as AppID,Date as Time from DailyLogModels where AppModelID=" + appID + " and Date>='" + start.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and Date<= '" + end.Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY Date ").ToArray();


                var ts = end - start;
                var days = ts.TotalDays + 1;


                List<ColumnDataModel> list = new List<ColumnDataModel>();



                list.Add(new ColumnDataModel()
                {
                    AppId = appID,
                    Values = new double[(int)days]
                });


                var item = list[0];

                for (int i = 0; i < days; i++)
                {
                    string day = i < 10 ? "0" + i : i.ToString();
                    var time = start.AddDays(i).ToString($"yyyy-MM-dd 00:00:00");

                    var log = data.Where(m => m.Time.ToString("yyyy-MM-dd 00:00:00") == time).FirstOrDefault();

                    item.Values[i] = log.Total;
                }
                return list;
            }
        }

        public List<ColumnDataModel> GetAppYearData(int appID, DateTime date)
        {
            using (var db = _database.GetReaderContext())
            {
                //  查出有数据的分类

                var dateArr = Time.GetYearDate(date);


                var data = db.Database.SqlQuery<ColumnItemDataModel>("select sum(Time) as Total,AppModelID as AppID,Date as Time from DailyLogModels  where  AppModelID=" + appID + " and Date>='" + dateArr[0].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and Date<= '" + dateArr[1].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY Date").ToArray();




                List<ColumnDataModel> list = new List<ColumnDataModel>();


                list.Add(new ColumnDataModel()
                {
                    AppId = appID,
                    Values = new double[12]
                });


                var item = list[0];

                for (int i = 1; i < 13; i++)
                {
                    string month = i < 10 ? "0" + i : i.ToString();
                    var dayArr = Time.GetMonthDate(new DateTime(date.Year, i, 1));

                    Debug.WriteLine(dayArr);

                    var total = data.Where(m => m.Time >= dayArr[0] && m.Time <= dayArr[1]).Sum(m => m.Total);


                    item.Values[i - 1] = total;
                }
                return list;
            }
        }

        public void GetClearRangeSummary(DateTime start, DateTime end, out int dailyCount, out int hoursCount, out int sessionCount)
        {
            DateTime rangeStart = new DateTime(start.Year, start.Month, 1, 0, 0, 0);
            DateTime rangeEndExclusive = new DateTime(end.Year, end.Month, 1, 0, 0, 0).AddMonths(1);
            using (var db = _database.GetReaderContext())
            {
                dailyCount = db.Database.SqlQuery<int>(
                    "SELECT COUNT(*) FROM DailyLogModels WHERE Date >= @p0 AND Date < @p1",
                    rangeStart, rangeEndExclusive).FirstOrDefault();
                hoursCount = db.Database.SqlQuery<int>(
                    "SELECT COUNT(*) FROM HoursLogModels WHERE DataTime >= @p0 AND DataTime < @p1",
                    rangeStart, rangeEndExclusive).FirstOrDefault();
                sessionCount = db.Database.SqlQuery<int>(
                    "SELECT COUNT(*) FROM AppSessionModels WHERE EndTime > @p0 AND StartTime < @p1",
                    rangeStart, rangeEndExclusive).FirstOrDefault();
            }
        }

        public void ClearRangeAll(DateTime start, DateTime end)
        {
            DateTime rangeStart = new DateTime(start.Year, start.Month, 1, 0, 0, 0);
            DateTime rangeEndExclusive = new DateTime(end.Year, end.Month, 1, 0, 0, 0).AddMonths(1);

            try
            {
                using (var db = _database.GetWriterContext())
                using (var tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        var affectedAppIds = db.Database.SqlQuery<int>(
                            @"SELECT DISTINCT AppModelID FROM DailyLogModels WHERE Date >= @p0 AND Date < @p1
                              UNION
                              SELECT DISTINCT AppModelID FROM HoursLogModels WHERE DataTime >= @p0 AND DataTime < @p1
                              UNION
                              SELECT DISTINCT AppModelID FROM AppSessionModels WHERE EndTime > @p0 AND StartTime < @p1",
                            rangeStart, rangeEndExclusive).ToList();

                        db.Database.ExecuteSqlCommand(
                            "DELETE FROM DailyLogModels WHERE Date >= @p0 AND Date < @p1",
                            rangeStart, rangeEndExclusive);
                        db.Database.ExecuteSqlCommand(
                            "DELETE FROM HoursLogModels WHERE DataTime >= @p0 AND DataTime < @p1",
                            rangeStart, rangeEndExclusive);
                        TrimOrDeleteSessionsInRange(db, rangeStart, rangeEndExclusive, null);

                        foreach (int appId in affectedAppIds)
                        {
                            RecalculateAppTotalTime(db, appId);
                        }

                        tx.Commit();
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
            finally
            {
                _database.CloseWriter();
            }
        }

        public void ClearRange(DateTime start, DateTime end)
        {
            ClearRangeAll(start, end);
        }

        private static void TrimOrDeleteSessionsInRange(TaiDbContext db, DateTime rangeStart, DateTime rangeEndExclusive, int? appId)
        {
            List<AppSessionStorageRow> overlapping;
            if (appId.HasValue)
            {
                overlapping = db.Database.SqlQuery<AppSessionStorageRow>(
                    "SELECT ID, AppModelID, StartTime, EndTime, Duration FROM AppSessionModels WHERE AppModelID = @p0 AND EndTime > @p1 AND StartTime < @p2",
                    appId.Value, rangeStart, rangeEndExclusive).ToList();
            }
            else
            {
                overlapping = db.Database.SqlQuery<AppSessionStorageRow>(
                    "SELECT ID, AppModelID, StartTime, EndTime, Duration FROM AppSessionModels WHERE EndTime > @p0 AND StartTime < @p1",
                    rangeStart, rangeEndExclusive).ToList();
            }

            foreach (var s in overlapping)
            {
                bool startsBefore = s.StartTime < rangeStart;
                bool endsAfter = s.EndTime > rangeEndExclusive;
                double totalSpan = (s.EndTime - s.StartTime).TotalSeconds;

                if (!startsBefore && !endsAfter)
                {
                    db.Database.ExecuteSqlCommand("DELETE FROM AppSessionModels WHERE ID = @p0", s.ID);
                    continue;
                }

                if (startsBefore && !endsAfter)
                {
                    int keptDuration = totalSpan > 0
                        ? (int)Math.Round(s.Duration * (rangeStart - s.StartTime).TotalSeconds / totalSpan)
                        : 0;
                    if (keptDuration > 0)
                    {
                        db.Database.ExecuteSqlCommand(
                            "UPDATE AppSessionModels SET EndTime = @p0, Duration = @p1 WHERE ID = @p2",
                            rangeStart, keptDuration, s.ID);
                    }
                    else
                    {
                        db.Database.ExecuteSqlCommand("DELETE FROM AppSessionModels WHERE ID = @p0", s.ID);
                    }
                }
                else if (!startsBefore && endsAfter)
                {
                    int keptDuration = totalSpan > 0
                        ? (int)Math.Round(s.Duration * (s.EndTime - rangeEndExclusive).TotalSeconds / totalSpan)
                        : 0;
                    if (keptDuration > 0)
                    {
                        db.Database.ExecuteSqlCommand(
                            "UPDATE AppSessionModels SET StartTime = @p0, Duration = @p1 WHERE ID = @p2",
                            rangeEndExclusive, keptDuration, s.ID);
                    }
                    else
                    {
                        db.Database.ExecuteSqlCommand("DELETE FROM AppSessionModels WHERE ID = @p0", s.ID);
                    }
                }
                else
                {
                    int beforeDuration = totalSpan > 0
                        ? (int)Math.Round(s.Duration * (rangeStart - s.StartTime).TotalSeconds / totalSpan)
                        : 0;
                    int afterDuration = totalSpan > 0
                        ? (int)Math.Round(s.Duration * (s.EndTime - rangeEndExclusive).TotalSeconds / totalSpan)
                        : 0;
                    if (beforeDuration > 0)
                    {
                        db.Database.ExecuteSqlCommand(
                            "UPDATE AppSessionModels SET EndTime = @p0, Duration = @p1 WHERE ID = @p2",
                            rangeStart, beforeDuration, s.ID);
                    }
                    else
                    {
                        db.Database.ExecuteSqlCommand("DELETE FROM AppSessionModels WHERE ID = @p0", s.ID);
                    }
                    if (afterDuration > 0)
                    {
                        db.Database.ExecuteSqlCommand(
                            "INSERT INTO AppSessionModels (AppModelID, StartTime, EndTime, Duration) VALUES (@p0, @p1, @p2, @p3)",
                            s.AppModelID, rangeEndExclusive, s.EndTime, afterDuration);
                    }
                }
            }
        }

        private static void RecalculateAppTotalTime(TaiDbContext db, int appId)
        {
            db.Database.ExecuteSqlCommand(
                "UPDATE AppModels SET TotalTime = COALESCE((SELECT SUM(Time) FROM DailyLogModels WHERE AppModelID = @p0), 0) WHERE ID = @p0",
                appId);
        }

        public void ExportToExcel(string dir, DateTime start, DateTime end)
        {
            start = new DateTime(start.Year, start.Month, 1, 0, 0, 0);
            end = new DateTime(end.Year, end.Month, DateTime.DaysInMonth(end.Year, end.Month), 23, 59, 59);

            using (var db = _database.GetReaderContext())
            {
                var day = db.DailyLog.Where(m => m.Date >= start.Date && m.Date <= end.Date)
                    .ToList()
                    .Select(m => new
                    {
                        日期 = m.Date,
                        应用 = m.AppModel != null ? m.AppModel.Name : "未知",
                        描述 = m.AppModel != null ? m.AppModel.Description : "未知",
                        时长 = m.Time,
                        分类 = m.AppModel != null && m.AppModel.Category != null ? m.AppModel.Category.Name : "未知"
                    });

                var hours = db.HoursLog.Where(m => m.DataTime >= start && m.DataTime <= end)
                    .ToList()
                    .Select(m => new
                    {
                        时段 = m.DataTime,
                        应用 = m.AppModel != null ? m.AppModel.Name : "未知",
                        描述 = m.AppModel != null ? m.AppModel.Description : "未知",
                        时长 = m.Time,
                        分类 = m.AppModel != null && m.AppModel.Category != null ? m.AppModel.Category.Name : "未知"
                    });
                var mapper = new Mapper();
                mapper.Put(day, "每日");
                mapper.Put(hours, "时段");

                string name = $"Tai数据({start.ToString("yyyy年MM月")}-{end.ToString("yyyy年MM月")})";
                if (start.Year == end.Year && start.Month == end.Month)
                {
                    name = $"Tai数据({start.ToString("yyyy年MM月")})";
                }
                mapper.Save(Path.Combine(dir, $"{name}.xlsx"));

                //  导出csv
                using (var writer = new StreamWriter(Path.Combine(dir, $"{name}-每日.csv"), false, System.Text.Encoding.UTF8))
                using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                {
                    csv.WriteRecords(day);
                }

                using (var writer = new StreamWriter(Path.Combine(dir, $"{name}-时段.csv"), false, System.Text.Encoding.UTF8))
                using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                {
                    csv.WriteRecords(hours);
                }
            }
        }

        public int GetDateRangeAppCount(DateTime start, DateTime end)
        {
            IEnumerable<AppModel> apps = _appData.GetAllApps();

            using (var db = _database.GetReaderContext())
            {
                var res = db.DailyLog
                .Where(m => m.Date >= start && m.Date <= end && m.AppModelID != 0)
                .GroupBy(m => m.AppModelID)
                .Count();

                return res;
            }
        }

        public IEnumerable<HoursLogModel> GetTimeRangelogList(DateTime time)
        {
            time = new DateTime(time.Year, time.Month, time.Day, time.Hour, 0, 0);
            using (var db = _database.GetReaderContext())
            {
                var res = db.HoursLog.Where(m => m.DataTime == time).ToList();

                foreach (var log in res)
                {
                    log.AppModel = _appData.GetApp(log.AppModelID);
                }

                return res;
            }
        }

        public struct TimeDataModel
        {
            public int Total { get; set; }
            public DateTime Time { get; set; }
        }
        public double[] GetRangeTotalData(DateTime start, DateTime end)
        {
            using (var db = _database.GetReaderContext())
            {
                if (start.Date == end.Date)
                {
                    //  获取24小时
                    var data = db.Database.SqlQuery<TimeDataModel>("select sum(Time) as Total,DataTime as Time from HoursLogModels where  HoursLogModels.DataTime>='" + start.Date.ToString("yyyy-MM-dd 00:00:00") + "' and HoursLogModels.DataTime<= '" + start.Date.ToString("yyyy-MM-dd 23:59:59") + "' GROUP BY DataTime ").ToArray();

                    double[] result = new double[24];
                    for (int i = 0; i < 24; i++)
                    {
                        string hours = i < 10 ? "0" + i : i.ToString();
                        var time = start.ToString($"yyyy-MM-dd {hours}:00:00");
                        var log = data.Where(m => m.Time.ToString("yyyy-MM-dd HH:00:00") == time).FirstOrDefault();
                        result[i] = log.Total;
                    }
                    return result;
                }
                else
                {
                    //  获取日期
                    var ts = end.Date - start.Date;
                    int days = (int)ts.TotalDays + 1;


                    var data = db.Database.SqlQuery<TimeDataModel>("select sum(Time) as Total,Date as Time from DailyLogModels where  DailyLogModels.Date>='" + start.Date.ToString("yyyy-MM-dd 00:00:00") + "' and DailyLogModels.Date<= '" + end.Date.ToString("yyyy-MM-dd 23:59:59") + "' GROUP BY Date ").ToArray();

                    double[] result = new double[days];
                    for (int i = 0; i < days; i++)
                    {
                        var time = start.Date.AddDays(i).ToString($"yyyy-MM-dd 00:00:00");
                        var log = data.Where(m => m.Time.ToString("yyyy-MM-dd 00:00:00") == time).FirstOrDefault();
                        result[i] = log.Total;
                    }

                    return result;
                }
            }
        }

        public double[] GetMonthTotalData(DateTime date)
        {
            using (var db = _database.GetReaderContext())
            {
                var dateArr = Time.GetYearDate(date);
                var data = db.Database.SqlQuery<TimeDataModel>("select sum(Time) as Total,Date as Time from DailyLogModels  where   Date>='" + dateArr[0].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' and Date<= '" + dateArr[1].Date.ToString("yyyy-MM-dd HH:mm:ss") + "' GROUP BY Date").ToArray();
                double[] result = new double[12];

                for (int i = 1; i < 13; i++)
                {
                    string month = i < 10 ? "0" + i : i.ToString();
                    var dayArr = Time.GetMonthDate(new DateTime(date.Year, i, 1));
                    var total = data.Where(m => m.Time >= dayArr[0] && m.Time <= dayArr[1]).Sum(m => m.Total);

                    result[i - 1] = total;
                }
                return result;
            }
        }

        public void Clear(int appID_)
        {
            try
            {
                using (var db = _database.GetWriterContext())
                using (var tx = db.Database.BeginTransaction())
                {
                    try
                    {
                        db.Database.ExecuteSqlCommand("DELETE FROM DailyLogModels WHERE AppModelID = @p0", appID_);
                        db.Database.ExecuteSqlCommand("DELETE FROM HoursLogModels WHERE AppModelID = @p0", appID_);
                        db.Database.ExecuteSqlCommand("DELETE FROM AppSessionModels WHERE AppModelID = @p0", appID_);
                        db.Database.ExecuteSqlCommand("UPDATE AppModels SET TotalTime = 0 WHERE ID = @p0", appID_);
                        tx.Commit();
                    }
                    catch
                    {
                        tx.Rollback();
                        throw;
                    }
                }
            }
            finally
            {
                _database.CloseWriter();
            }
        }
    }
}
