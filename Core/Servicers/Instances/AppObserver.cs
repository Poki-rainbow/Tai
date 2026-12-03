using Core.Event;
using Core.Librarys;
using Core.Models.AppObserver;
using Core.Servicers.Interfaces;
using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Core.Servicers.Instances
{
    public class AppObserver : IAppObserver
    {
        public event AppObserverEventHandler OnAppActiveChanged;

        #region win32 api
        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType,
         IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr
         hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess,
         uint idThread, uint dwFlags);
        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
        private const int DWMWA_CLOAKED = 14;
        #endregion

        //  获得焦点事件
        private readonly WinEventDelegate _foregroundEventDelegate;
        private readonly IAppManager _appManager;
        private readonly IWindowManager _windowManager;
        private readonly Dispatcher _dispatcher;
        private readonly DispatcherTimer _foregroundTimer;
        private IntPtr _hook;
        private IntPtr _lastWindow;
        private bool _lastWindowVisible;
        private bool _retryWindow;
        private bool _isStart;

        public AppObserver(IAppManager appManager_, IWindowManager windowManager)
        {
            _appManager = appManager_;
            _windowManager = windowManager;
            _foregroundEventDelegate = new WinEventDelegate(ForegroundEventCallback);
            _dispatcher = Dispatcher.CurrentDispatcher;
            _foregroundTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _foregroundTimer.Tick += CheckForegroundWindow;
        }

        private void ForegroundEventCallback(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (_isStart && hWinEventHook == _hook)
            {
                PublishForegroundWindow(hwnd, hwnd == _lastWindow && _retryWindow);
            }
        }

        private void CheckForegroundWindow(object sender, EventArgs e)
        {
            // 有些窗口切到前台时不会发出焦点通知，或托盘窗口隐藏后仍占着前台句柄，按实际状态补查。
            IntPtr window = Win32API.GetForegroundWindow();
            bool visible = IsForegroundWindowVisible(window);
            if (_isStart && (window != _lastWindow || visible != _lastWindowVisible || _retryWindow))
            {
                PublishForegroundWindow(window, window == _lastWindow && visible == _lastWindowVisible);
            }
        }

        private void PublishForegroundWindow(IntPtr window, bool retry = false)
        {
            bool visible = IsForegroundWindowVisible(window);
            _lastWindow = window;
            _lastWindowVisible = visible;
            DateTime activeTime = DateTime.Now;
            if (!visible)
            {
                _retryWindow = false;
                OnAppActiveChanged?.Invoke(this, new AppActiveChangedEventArgs(AppInfo.Empty, WindowInfo.Empty, activeTime));
                return;
            }
            var app = _appManager.GetAppInfo(window);
            _retryWindow = app.Type != Enums.AppType.SystemComponent &&
                (string.IsNullOrEmpty(app.Process) || string.IsNullOrEmpty(app.ExecutablePath));
            // 未识别的应用由前台通知或定时补查重试。
            if (retry && _retryWindow)
            {
                return;
            }
            var info = _windowManager.GetWindowInfo(window);
            OnAppActiveChanged?.Invoke(this, new AppActiveChangedEventArgs(app, info, activeTime));
        }

        private static bool IsForegroundWindowVisible(IntPtr window)
        {
            if (window == IntPtr.Zero || !IsWindowVisible(window) || IsIconic(window))
            {
                return false;
            }
            if (Win32API.GetWindowRect(window, out var rect))
            {
                if (rect.Right - rect.Left <= 0 || rect.Bottom - rect.Top <= 0)
                {
                    return false;
                }
            }
            if (DwmGetWindowAttribute(window, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            {
                return false;
            }
            return true;
        }

        public void Start()
        {
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.Invoke(Start);
                return;
            }
            if (_isStart)
            {
                return;
            }
            _isStart = true;
            _lastWindowVisible = false;
            _retryWindow = false;
            _hook = SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, _foregroundEventDelegate, 0, 0, 0);
            PublishForegroundWindow(Win32API.GetForegroundWindow());
            _foregroundTimer.Start();
        }

        public void Stop()
        {
            if (!_dispatcher.CheckAccess())
            {
                _dispatcher.Invoke(Stop);
                return;
            }
            _isStart = false;
            _foregroundTimer.Stop();
            if (_hook != IntPtr.Zero)
            {
                UnhookWinEvent(_hook);
                _hook = IntPtr.Zero;
            }
        }
    }
}
