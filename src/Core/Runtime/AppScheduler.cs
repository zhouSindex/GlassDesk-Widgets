using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Group E5: Single DispatcherTimer priority scheduler replacing scattered background polling timers,
    /// plus exact 06:00 / 18:00 day-night transition alarm math.
    /// </summary>
    public static class AppScheduler
    {
        private sealed class ScheduledTask
        {
            public string Key;
            public DateTime DueUtc;
            public Action Callback;
        }

        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, ScheduledTask> Tasks = new Dictionary<string, ScheduledTask>(StringComparer.OrdinalIgnoreCase);
        private static DispatcherTimer _timer;

        public static int PendingCount
        {
            get { lock (SyncLock) { return Tasks.Count; } }
        }

        /// <summary>
        /// Computes exact wall-clock delay until the next 06:00 (Day) or 18:00 (Night) boundary (+2s safety buffer).
        /// </summary>
        public static TimeSpan ComputeNextDayNightDelay(DateTime nowLocal)
        {
            DateTime today6  = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, 6, 0, 2);
            DateTime today18 = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, 18, 0, 2);
            DateTime next;
            if (nowLocal < today6) next = today6;
            else if (nowLocal < today18) next = today18;
            else next = today6.AddDays(1);
            TimeSpan span = next - nowLocal;
            if (span.TotalSeconds < 2.0) span = TimeSpan.FromSeconds(2.0);
            return span;
        }

        public static void ScheduleOnce(string key, TimeSpan delay, Action callback)
        {
            if (string.IsNullOrEmpty(key) || callback == null) return;
            if (delay < TimeSpan.FromMilliseconds(50)) delay = TimeSpan.FromMilliseconds(50);
            lock (SyncLock)
            {
                Tasks[key] = new ScheduledTask
                {
                    Key = key,
                    DueUtc = DateTime.UtcNow.Add(delay),
                    Callback = callback
                };
            }
            RearmOnDispatcher();
        }

        public static void Cancel(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (SyncLock)
            {
                Tasks.Remove(key);
            }
            RearmOnDispatcher();
        }

        public static void CancelAll()
        {
            lock (SyncLock)
            {
                Tasks.Clear();
            }
            if (_timer != null)
            {
                try { _timer.Stop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "RuntimeServices"); }
            }
        }

        private static void RearmOnDispatcher()
        {
            Application app = Application.Current;
            if (app == null || app.Dispatcher == null) return;
            app.Dispatcher.BeginInvoke(new Action(RearmInternal), DispatcherPriority.Background);
        }

        private static void RearmInternal()
        {
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background);
                _timer.Tick += OnTimerTick;
            }
            DateTime nextDue = DateTime.MaxValue;
            lock (SyncLock)
            {
                foreach (ScheduledTask t in Tasks.Values)
                {
                    if (t.DueUtc < nextDue) nextDue = t.DueUtc;
                }
            }
            if (nextDue == DateTime.MaxValue)
            {
                _timer.Stop();
                return;
            }
            TimeSpan wait = nextDue - DateTime.UtcNow;
            if (wait.TotalMilliseconds < 30.0) wait = TimeSpan.FromMilliseconds(30.0);
            if (wait.TotalHours > 12.0) wait = TimeSpan.FromHours(12.0); // safe upper slice for clock adjustments
            _timer.Stop();
            _timer.Interval = wait;
            _timer.Start();
        }

        private static void OnTimerTick(object sender, EventArgs e)
        {
            List<Action> due = new List<Action>();
            DateTime now = DateTime.UtcNow;
            lock (SyncLock)
            {
                List<string> remove = new List<string>();
                foreach (KeyValuePair<string, ScheduledTask> kv in Tasks)
                {
                    if (kv.Value.DueUtc <= now.AddMilliseconds(40))
                    {
                        due.Add(kv.Value.Callback);
                        remove.Add(kv.Key);
                    }
                }
                for (int i = 0; i < remove.Count; i++) Tasks.Remove(remove[i]);
            }
            for (int i = 0; i < due.Count; i++)
            {
                try { due[i](); }
                catch (Exception ex) { AppLog.Swallow(ex, "AppScheduler.Callback"); }
            }
            RearmInternal();
        }
    }
}
