using Core.Enums;
using Core.Event;
using Core.Librarys;
using Core.Servicers.Interfaces;
using Microsoft.Win32;
using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Core.Servicers.Instances
{
    /// <summary>
    /// 基于 Windows 原生 GetLastInputInfo 的零钩子空闲/锁屏/休眠监测服务。
    /// 彻底移除全局键鼠钩子（WH_KEYBOARD_LL / WH_MOUSE_LL），避免杀毒误报与全局输入延迟，
    /// 并确保所有状态切换在主 Dispatcher 线程串行归并。
    /// </summary>
    public class Sleepdiscover : ISleepdiscover
    {
        public event SleepdiscoverEventHandler SleepStatusChanged;

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        private static readonly int[] IdleMinutesOptions = { 3, 5, 10, 15, 30 };

        private readonly IAppConfig _appConfig;
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly DispatcherTimer _pollTimer;

        private SleepStatus _status = SleepStatus.Wake;
        private DateTime _playSoundStartTime = DateTime.MinValue;
        private bool _isStarted;
        private bool _isSessionLocked;
        private bool _isSuspended;
        private bool _eventsHooked;

        public Sleepdiscover(IAppConfig appConfig)
        {
            _appConfig = appConfig;
            _pollTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromSeconds(5)
            };
            _pollTimer.Tick += PollTimer_Tick;

            if (_appConfig != null)
            {
                _appConfig.ConfigChanged += AppConfig_ConfigChanged;
            }
        }

        private int GetIdleMinutes()
        {
            var cfg = _appConfig?.GetConfig();
            int index = cfg?.Behavior?.SleepIdleMinutesOption ?? 1;
            if (index < 0 || index >= IdleMinutesOptions.Length)
            {
                index = 1;
            }
            return IdleMinutesOptions[index];
        }

        private void AppConfig_ConfigChanged(Models.Config.ConfigModel oldConfig, Models.Config.ConfigModel newConfig)
        {
            // 下一次 5 秒轮询会自动读取最新空闲阈值，无需重建定时器
        }

        public void Start()
        {
            if (!_dispatcher.CheckAccess())
            {
                if (!_dispatcher.HasShutdownStarted)
                {
                    _dispatcher.Invoke(Start);
                }
                return;
            }

            if (_isStarted) return;
            _isStarted = true;
            _playSoundStartTime = DateTime.MinValue;

            if (!_eventsHooked)
            {
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
                SystemEvents.SessionSwitch += SystemEvents_SessionSwitch;
                _eventsHooked = true;
            }

            _pollTimer.Start();
        }

        public void Stop()
        {
            if (!_dispatcher.CheckAccess())
            {
                if (!_dispatcher.HasShutdownStarted)
                {
                    _dispatcher.Invoke(Stop);
                }
                return;
            }

            _isStarted = false;
            _pollTimer.Stop();

            if (_eventsHooked)
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                SystemEvents.SessionSwitch -= SystemEvents_SessionSwitch;
                _eventsHooked = false;
            }
        }

        private void SystemEvents_SessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (_dispatcher.HasShutdownStarted) return;
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_isStarted) return;
                if (e.Reason == SessionSwitchReason.SessionLock ||
                    e.Reason == SessionSwitchReason.RemoteDisconnect ||
                    e.Reason == SessionSwitchReason.ConsoleDisconnect)
                {
                    _isSessionLocked = true;
                    Logger.Info($"会话锁定或断开（{e.Reason}），立即暂停统计");
                    EnterSleep();
                }
                else if (e.Reason == SessionSwitchReason.SessionUnlock ||
                    e.Reason == SessionSwitchReason.RemoteConnect ||
                    e.Reason == SessionSwitchReason.ConsoleConnect)
                {
                    _isSessionLocked = false;
                    if (!_isSuspended)
                    {
                        Logger.Info($"会话解锁或重连（{e.Reason}），恢复统计");
                        WakeUp();
                    }
                }
            }));
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (_dispatcher.HasShutdownStarted) return;
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_isStarted) return;
                if (e.Mode == PowerModes.Suspend)
                {
                    _isSuspended = true;
                    Logger.Info("设备进入休眠，暂停统计");
                    EnterSleep();
                }
                else if (e.Mode == PowerModes.Resume)
                {
                    _isSuspended = false;
                    if (!_isSessionLocked)
                    {
                        Logger.Info("设备从休眠恢复，继续统计");
                        WakeUp();
                    }
                }
            }));
        }

        private void PollTimer_Tick(object sender, EventArgs e)
        {
            if (!_isStarted) return;

            // 锁屏或休眠期间强制保持 Sleep，不被任何输入误唤醒
            if (_isSessionLocked || _isSuspended)
            {
                EnterSleep();
                return;
            }

            double idleSeconds = GetSystemIdleSeconds();
            double thresholdSeconds = GetIdleMinutes() * 60.0;

            if (_status == SleepStatus.Sleep)
            {
                // 检测到新键鼠输入（空闲时长回落到阈值以内）即刻唤醒
                if (idleSeconds < 10)
                {
                    Logger.Info("检测到键鼠输入，自动唤醒统计");
                    WakeUp();
                }
                return;
            }

            // 当前处于 Wake 状态：检查是否超过空闲阈值
            if (idleSeconds < thresholdSeconds)
            {
                _playSoundStartTime = DateTime.MinValue;
                return;
            }

            // 超过空闲阈值时，若正在播放音频则宽限最多 2 小时（如看视频/听课）
            bool isPlayingSound = false;
            try
            {
                isPlayingSound = Win32API.IsWindowsPlayingSound();
            }
            catch { }

            if (isPlayingSound)
            {
                if (_playSoundStartTime == DateTime.MinValue)
                {
                    _playSoundStartTime = DateTime.Now;
                    return;
                }
                if ((DateTime.Now - _playSoundStartTime).TotalHours < 2)
                {
                    return;
                }
                _playSoundStartTime = DateTime.MinValue;
            }

            Logger.Info($"键鼠无操作已达 {Math.Round(idleSeconds / 60.0, 1)} 分钟，进入空闲暂挂");
            EnterSleep();
        }

        private static double GetSystemIdleSeconds()
        {
            var info = new LASTINPUTINFO
            {
                cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO))
            };
            if (!GetLastInputInfo(ref info))
            {
                return 0;
            }
            uint elapsedMs = unchecked((uint)Environment.TickCount - info.dwTime);
            return elapsedMs / 1000.0;
        }

        private void EnterSleep()
        {
            if (_status == SleepStatus.Sleep) return;
            _status = SleepStatus.Sleep;
            SleepStatusChanged?.Invoke(_status);
        }

        private void WakeUp()
        {
            if (_status == SleepStatus.Wake) return;
            _status = SleepStatus.Wake;
            _playSoundStartTime = DateTime.MinValue;
            SleepStatusChanged?.Invoke(_status);
        }
    }
}
