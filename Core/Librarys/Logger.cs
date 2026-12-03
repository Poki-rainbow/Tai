using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Timer = System.Threading.Timer;
using System.Windows.Forms;

namespace Core.Librarys
{
    public static class Logger
    {
        private const int threshold = 50;

        private static readonly object queueLock = new object();
        private static readonly object writeLock = new object();
        private static readonly string logDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Log");
        private static readonly Timer saveTimer;
        private static List<string> loggers = new List<string>();
        private static DateTime lastCleanupDate;

        static Logger()
        {
            CleanOldLogs(DateTime.Today);
            TimeSpan interval = TimeSpan.FromMinutes(5);
            saveTimer = new Timer(_ => Save(true), null, interval, interval);
        }

        private enum LogLevel
        {
            Info,
            Warn,
            Error,
        }

        public static void Info(string message, [CallerLineNumber] int callerLineNumber = -1, [CallerFilePath] string callerFilePath = null, [CallerMemberName] string callerMemberName = null)
        {
            message = message + "\r\nLine:" + callerLineNumber + ",File:" + callerFilePath + ",name:" + callerMemberName;
            message = Fromat(LogLevel.Info, message);

            lock (queueLock)
            {
                loggers.Add(message);
            }
        }

        public static void Warn(string message, [CallerLineNumber] int callerLineNumber = -1, [CallerFilePath] string callerFilePath = null, [CallerMemberName] string callerMemberName = null)
        {
            message = message + "\r\nLine:" + callerLineNumber + ",File:" + callerFilePath + ",name:" + callerMemberName;
            message = Fromat(LogLevel.Warn, message);

            lock (queueLock)
            {
                loggers.Add(message);
            }
        }
        public static void Error(string message, [CallerLineNumber] int callerLineNumber = -1, [CallerFilePath] string callerFilePath = null, [CallerMemberName] string callerMemberName = null)
        {
            message = message + "\r\nLine:" + callerLineNumber + ",File:" + callerFilePath + ",name:" + callerMemberName;
            message = Fromat(LogLevel.Error, message);

            lock (queueLock)
            {
                loggers.Add(message);
            }
        }

        private static string Fromat(LogLevel logLevel, string message)
        {
            message = HandleMessage(message);
            string logText = $"[{logLevel}] {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")}\r\n{message}\r\n------------------------\r\n\r\n";
            Debug.WriteLine(logText);
            return logText;
        }

        /// <summary>
        /// 将log写入文件
        /// </summary>
        /// <param name="isNow">是否强制立即写入</param>
        public static void Save(bool isNow = false)
        {
            lock (writeLock)
            {
                List<string> batch;
                lock (queueLock)
                {
                    if (loggers.Count == 0 || (!isNow && loggers.Count < threshold))
                    {
                        return;
                    }

                    batch = loggers;
                    loggers = new List<string>();
                }

                try
                {
                    Write(string.Concat(batch));
                }
                catch (Exception ex)
                {
                    lock (queueLock)
                    {
                        loggers.InsertRange(0, batch);
                    }
                    Debug.WriteLine(ex);
                }
            }
        }

        private static void Write(string log_)
        {
            DateTime today = DateTime.Today;
            if (lastCleanupDate != today)
            {
                CleanOldLogs(today);
            }

            Directory.CreateDirectory(logDirectory);
            string loggerName = Path.Combine(logDirectory, today.ToString("yyyy-MM-dd") + ".log");
            if (!File.Exists(loggerName))
            {
                List<string> clientInfo = new List<string>(5);

                //  记录客户端信息
                clientInfo.Add(FromatItem("Core Version", Assembly.GetExecutingAssembly().GetName().Version.ToString()));
                clientInfo.Add(FromatItem("OS Name", SystemCommon.GetWindowsVersionName()));
                clientInfo.Add(FromatItem("Computer Type", GetComputerType()));
                clientInfo.Add(FromatItem("Screen", GetScreenSize()));
                clientInfo.Add("\r\n++++++++++++++++++++++++++++++++++++++++++++++++++\r\n\r\n");

                File.WriteAllText(loggerName, string.Join("\r\n", clientInfo), Encoding.UTF8);
            }
            File.AppendAllText(loggerName, log_, Encoding.UTF8);
        }

        private static void CleanOldLogs(DateTime today)
        {
            lastCleanupDate = today;
            try
            {
                if (!Directory.Exists(logDirectory))
                {
                    return;
                }

                DateTime cutoff = DateTime.UtcNow.AddDays(-30);
                foreach (string file in Directory.EnumerateFiles(logDirectory, "*.log"))
                {
                    try
                    {
                        if (string.Equals(Path.GetExtension(file), ".log", StringComparison.OrdinalIgnoreCase) &&
                            File.GetLastWriteTimeUtc(file) < cutoff)
                        {
                            File.Delete(file);
                        }
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        private static string GetScreenSize()
        {
            return SystemInformation.VirtualScreen.Width + "*" + SystemInformation.VirtualScreen.Height;
        }

        /// <summary>
        /// 获取电脑设备类型
        /// </summary>
        /// <returns>Desktop台式机，Laptop笔记本</returns>
        private static string GetComputerType()
        {
            if (SystemInformation.PowerStatus.BatteryChargeStatus == BatteryChargeStatus.NoSystemBattery)
            {
                return "Desktop";
            }
            else
            {
                return "Laptop";
            }
        }
        private static string FromatItem(string name, string text)
        {
            return $"{name}:{text}";
        }

        private static string HandleMessage(string message)
        {
            message = message.Replace("\\u", "\\\\u");
            return message;
        }
    }
}
