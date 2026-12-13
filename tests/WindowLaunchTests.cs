using System;
using System.Diagnostics;
using GlassDesk;

namespace GlassDeskTests
{
    internal static class WindowLaunchTests
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            // Simulate the hook sequence without moving focus on the user's desktop.
            int processId;
            using (var current = Process.GetCurrentProcess()) processId = current.Id;
            uint app = (uint)(processId == 4105 ? 4106 : 4105);
            var initial = new IntPtr(17);
            var state = new AppWindowTracker.ForegroundState();
            foreach (string shell in new[] { "Progman", "WorkerW", "Shell_TrayWnd",
                "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow" })
            {
                state.Observe(initial, app, "Application");
                Check(state.ForDock(app, true) == initial, "direct click lost the active application");
                state.Observe(new IntPtr(21), app, shell);
                Check(state.ForDock(app, true) == IntPtr.Zero, "shell click would minimize a stale window");
            }

            state.Observe(initial, app, "Application");
            Check(state.ForDock(app + 1, true) == IntPtr.Zero, "reused handle still foregrounded");
            state.Observe(initial, app, "Application");
            Check(state.ForDock(app, false) == IntPtr.Zero, "hidden window considered foreground");
            Check(state.ForDock(app, true) == IntPtr.Zero, "stale window returned after becoming visible");

            // A missing HWND must not trigger a second process when its owner still exists.
            var disappeared = new TrackedAppWindow { Hwnd = IntPtr.Zero, Pid = processId };
            Check(!AppWindowTracker.TryActivateOrRestoreWindow(disappeared), "dead HWND activated");
            Check(!AppWindowTracker.OwnerExited(disappeared), "live application would be launched twice");
            disappeared.Pid = 0;
            Check(!AppWindowTracker.OwnerExited(disappeared), "missing PID accepted as proof of exit");
            disappeared.Pid = int.MaxValue;
            Check(AppWindowTracker.OwnerExited(disappeared), "terminated owner prevented reopening");
        }
    }
}
