using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GlassDesk
{
    // One background STA per box. Replace pending work when the viewport moves.
    internal sealed class BoxIconQueue : IDisposable
    {
        internal sealed class Request
        {
            internal string Key;
            internal StoredEntry Item;
            internal Action<BitmapSource> Deliver;
        }
        private readonly object gate = new object();
        private readonly Queue<Request> pending = new Queue<Request>();
        private readonly Dispatcher ui;
        private bool stopped;
        private Request active;

        internal BoxIconQueue(Dispatcher dispatcher)
        {
            ui = dispatcher;
            var thread = new Thread(Work) { IsBackground = true, Name = "GlassDesk thumbnails" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        internal void Replace(List<Request> requests)
        {
            lock (gate)
            {
                pending.Clear();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in requests)
                {
                    if (!seen.Add(r.Key)) continue;
                    if (active != null && active.Key == r.Key) active.Deliver = r.Deliver;
                    else pending.Enqueue(r);
                }
                Monitor.Pulse(gate);
            }
        }

        private void Work()
        {
            while (true)
            {
                Request request;
                lock (gate)
                {
                    while (!stopped && pending.Count == 0) Monitor.Wait(gate);
                    if (stopped) return;
                    request = active = pending.Dequeue();
                }
                BitmapSource image = null;
                try
                {
                    StoredEntry e = request.Item;
                    image = NativeMethods.ExtractVisual(e.FullPath, 96, e.IsDirectory, e.IsDirectory);
                    if (image != null && !image.IsFrozen) image.Freeze();
                }
                catch (Exception ex) { image = null; AppLog.Swallow(ex, "FileBox.Thumbnail"); }
                lock (gate)
                {
                    if (stopped) return;
                    active = null;
                    if (image != null && !ui.HasShutdownStarted)
                        ui.BeginInvoke(DispatcherPriority.Background, new Action(delegate { request.Deliver(image); }));
                }
            }
        }

        public void Dispose()
        {
            lock (gate) { stopped = true; pending.Clear(); Monitor.Pulse(gate); }
        }
    }
}
