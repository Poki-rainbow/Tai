using Core.Enums;
using Core.Event;
using Core.Models.AppObserver;
using Core.Servicers.Interfaces;
using System;
using System.Diagnostics;

namespace Core.Servicers.Instances
{
    public class AppTimerServicer : IAppTimerServicer
    {
        public event AppTimerEventHandler OnAppDurationUpdated;

        private readonly IAppObserver _appObserver;
        private readonly Stopwatch _elapsed = new Stopwatch();
        private bool _isStart;
        private DateTime _startTime;
        private AppData? _activeApp;

        public struct AppData
        {
            public AppInfo App { get; set; }
            public WindowInfo Window { get; set; }
        }

        public AppTimerServicer(IAppObserver appObserver_)
        {
            _appObserver = appObserver_;
        }

        public void Start()
        {
            if (_isStart) { return; }

            _activeApp = null;
            _elapsed.Reset();
            _isStart = true;
            _appObserver.OnAppActiveChanged += AppObserver_OnAppActiveChanged;
        }

        public void Stop()
        {
            _isStart = false;
            _elapsed.Stop();
            _appObserver.OnAppActiveChanged -= AppObserver_OnAppActiveChanged;
        }

        private void AppObserver_OnAppActiveChanged(object sender, AppActiveChangedEventArgs e)
        {
            if (!_isStart) { return; }

            bool isStatistical = IsStatistical(e.App);
            var nextApp = new AppData { App = e.App, Window = e.Window };
            if (isStatistical && _activeApp.HasValue && _activeApp.Value.App.Process == e.App.Process)
            {
                _activeApp = nextApp;
                return;
            }

            var completed = FlushCurrentDuration();
            // 先切换计时状态，再保存上一段，避免重入时重复保存。
            if (isStatistical)
            {
                _activeApp = nextApp;
                _startTime = DateTime.Now;
                _elapsed.Start();
            }
            if (completed != null)
            {
                OnAppDurationUpdated?.Invoke(this, completed);
            }
        }

        private bool IsStatistical(AppInfo app_)
        {
            return !string.IsNullOrEmpty(app_.Process) && app_.Type != AppType.SystemComponent && !string.IsNullOrEmpty(app_.ExecutablePath);
        }

        public AppDurationUpdatedEventArgs FlushCurrentDuration()
        {
            var duration = GetAppDuration();
            _activeApp = null;
            _startTime = DateTime.MinValue;
            _elapsed.Reset();
            return duration;
        }

        public AppDurationUpdatedEventArgs GetAppDuration()
        {
            int seconds = (int)_elapsed.Elapsed.TotalSeconds;
            if (seconds <= 0 || !_activeApp.HasValue)
            {
                return null;
            }

            var data = _activeApp.Value;
            return new AppDurationUpdatedEventArgs(seconds, data.App, data.Window, _startTime, _startTime.AddSeconds(seconds));
        }
    }
}
