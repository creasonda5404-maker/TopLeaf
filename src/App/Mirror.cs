using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace TopLeaf.App
{
    internal sealed class MirroredItem
    {
        public uint Id;
        public string App, Title, Body;
    }

    /// <summary>
    /// Optional, opt-in mirroring of Windows notifications through Microsoft's documented UserNotificationListener API.
    /// Windows' own permission ("Let apps access your notifications") always applies. Unpackaged desktop apps can't
    /// receive change events from this API, so it is polled every 2 s while the feature is on. Nothing is stored or
    /// sent anywhere; nothing in Windows or other apps is changed (notifications are never removed or suppressed).
    /// </summary>
    internal sealed class NotificationMirror
    {
        private readonly Dispatcher _ui;
        private UserNotificationListener _l;
        private int _busy;

        private NotificationMirror(Dispatcher ui) { _ui = ui; }

        /// <summary>Creates the listener, or returns null with a reason when this Windows version can't provide it.</summary>
        public static NotificationMirror TryCreate(Dispatcher ui, out string why)
        {
            why = null;
            try { return Create(ui); }
            catch (Exception ex)
            {
                why = "Windows notification access isn't available on this PC (" + ex.GetType().Name + ").";
                return null;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static NotificationMirror Create(Dispatcher ui)
        {
            var m = new NotificationMirror(ui);
            m._l = UserNotificationListener.Current;
            return m;
        }

        public string Access()
        {
            try { return _l.GetAccessStatus().ToString(); }
            catch { return "Denied"; }
        }

        /// <summary>Asks Windows for access (Windows may show its own consent prompt). Result on the UI thread.</summary>
        public void RequestAccess(Action<string> done)
        {
            try
            {
                IAsyncOperation<UserNotificationListenerAccessStatus> op = _l.RequestAccessAsync();
                op.Completed = (o, s) =>
                {
                    string r;
                    try { r = s == AsyncStatus.Completed ? o.GetResults().ToString() : "Denied"; } catch { r = "Denied"; }
                    _ui.BeginInvoke(new Action(() => done(r)));
                };
            }
            catch { _ui.BeginInvoke(new Action(() => done(Access()))); }
        }

        /// <summary>Reads the current toast list (ids, app names, text) off the UI thread; result on the UI thread.</summary>
        public void Poll(Action<List<MirroredItem>> done)
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                IAsyncOperation<IReadOnlyList<UserNotification>> op = _l.GetNotificationsAsync(NotificationKinds.Toast);
                op.Completed = (o, s) =>
                {
                    var items = new List<MirroredItem>();
                    try
                    {
                        if (s == AsyncStatus.Completed)
                            foreach (UserNotification n in o.GetResults())
                            {
                                var it = new MirroredItem { Id = n.Id };
                                try { it.App = n.AppInfo.DisplayInfo.DisplayName; } catch { it.App = "App"; }
                                try
                                {
                                    NotificationBinding b = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                                    if (b != null)
                                    {
                                        IReadOnlyList<AdaptiveNotificationText> texts = b.GetTextElements();
                                        if (texts.Count > 0) it.Title = texts[0].Text;
                                        var rest = new List<string>();
                                        for (int i = 1; i < texts.Count; i++) rest.Add(texts[i].Text);
                                        it.Body = string.Join("\n", rest);
                                    }
                                }
                                catch { }
                                items.Add(it);
                            }
                    }
                    catch { items = null; }
                    Interlocked.Exchange(ref _busy, 0);
                    _ui.BeginInvoke(new Action(() => done(items)));
                };
            }
            catch
            {
                Interlocked.Exchange(ref _busy, 0);
                _ui.BeginInvoke(new Action(() => done(null)));
            }
        }
    }
}
