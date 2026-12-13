using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace GlassDesk
{
    /// <summary>
    /// Group E5: Reference-counted CompositionTarget.Rendering wrapper guaranteeing 0 frames/sec when idle.
    /// Subscribers register via Request(owner, handler) and Release(owner); when count reaches 0, WPF VSync
    /// rendering hook is unsubscribed completely.
    /// </summary>
    public static class FrameClock
    {
        private static readonly object SyncLock = new object();
        private static readonly Dictionary<object, EventHandler> Owners = new Dictionary<object, EventHandler>();
        private static bool _subscribed = false;

        public static int ActiveCount
        {
            get { lock (SyncLock) { return Owners.Count; } }
        }

        public static bool IsSubscribed
        {
            get { lock (SyncLock) { return _subscribed; } }
        }

        private static volatile EventHandler[] _renderers = new EventHandler[0];

        private static void PublishRenderers()
        {
            var next = new EventHandler[Owners.Count];
            Owners.Values.CopyTo(next, 0);
            _renderers = next;
        }

        public static void Request(object owner, EventHandler onRender)
        {
            if (owner == null || onRender == null) return;
            bool needHook = false;
            lock (SyncLock)
            {
                EventHandler existing;
                if (!Owners.TryGetValue(owner, out existing) || existing != onRender)
                {
                    Owners[owner] = onRender;
                    PublishRenderers();
                }
                if (!_subscribed)
                {
                    _subscribed = true;
                    needHook = true;
                }
            }
            if (needHook)
            {
                try { CompositionTarget.Rendering += OnCompositionRendering; }
                catch (Exception ex) { AppLog.Swallow(ex, "FrameClock.Subscribe"); }
            }
        }

        public static void Release(object owner)
        {
            if (owner == null) return;
            bool needUnhook = false;
            lock (SyncLock)
            {
                if (Owners.Remove(owner)) PublishRenderers();
                if (Owners.Count == 0 && _subscribed)
                {
                    _subscribed = false;
                    needUnhook = true;
                }
            }
            if (needUnhook)
            {
                try { CompositionTarget.Rendering -= OnCompositionRendering; }
                catch (Exception ex) { AppLog.Swallow(ex, "FrameClock.Unsubscribe"); }
            }
        }

        private static void OnCompositionRendering(object sender, EventArgs e)
        {
            // Reentrant changes take effect on the next frame.
            EventHandler[] snapshot = _renderers;
            for (int i = 0; i < snapshot.Length; i++)
            {
                try { snapshot[i](sender, e); }
                catch (Exception ex) { AppLog.Swallow(ex, "FrameClock.Tick"); }
            }
        }
    }
}
