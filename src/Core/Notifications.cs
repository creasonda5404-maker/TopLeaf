using System;
using System.Collections.Generic;
using System.Linq;

namespace TopLeaf.Core
{
    public sealed class Note
    {
        public long Id;
        public string Source;   // "TopLeaf" or, for mirrored notifications, the app's display name
        public string Title;
        public string Body;
        public DateTime Utc;
        public bool Mirrored;
        public bool Read;
        public string Glyph = ""; // default icon (Segoe Fluent Icons)
        public string DedupeKey { get { return (Source ?? "") + "\u001f" + (Title ?? "") + "\u001f" + (Body ?? ""); } }
    }

    public enum BannerSuppression { None, Fullscreen, DoNotDisturb, BannersOff }

    /// <summary>
    /// One notification centre for the whole app (all displays). Each note is shown as a banner at most once, on one
    /// display only, and is kept in an in-memory history (never written to disk).
    /// </summary>
    public sealed class NotificationCenter
    {
        private readonly Func<DateTime> _utc;
        private readonly List<Note> _history = new List<Note>();
        private readonly Dictionary<string, DateTime> _recent = new Dictionary<string, DateTime>();
        private long _nextId = 1;
        public int HistoryLimit = 50;
        public TimeSpan DedupeWindow = TimeSpan.FromSeconds(10);

        public NotificationCenter(Func<DateTime> utcNow) { _utc = utcNow; }

        /// <summary>Raised once per accepted note that should appear as a banner.</summary>
        public event Action<Note> Banner;
        public event Action Changed;

        public IList<Note> History { get { return _history.AsReadOnly(); } }
        public int Unread { get { return _history.Count(n => !n.Read); } }
        public bool DoNotDisturb;

        /// <summary>Adds a note. Returns false for an exact duplicate posted within the dedupe window.</summary>
        public bool Post(Note n, BannerSuppression suppression)
        {
            DateTime now = _utc();
            foreach (string k in _recent.Where(p => now - p.Value > DedupeWindow).Select(p => p.Key).ToList()) _recent.Remove(k);
            DateTime seen;
            if (_recent.TryGetValue(n.DedupeKey, out seen) && now - seen <= DedupeWindow) return false;
            _recent[n.DedupeKey] = now;

            n.Id = _nextId++;
            if (n.Utc == default(DateTime)) n.Utc = now;
            _history.Insert(0, n);
            while (_history.Count > HistoryLimit) _history.RemoveAt(_history.Count - 1);
            if (DoNotDisturb && suppression == BannerSuppression.None) suppression = BannerSuppression.DoNotDisturb;
            if (suppression == BannerSuppression.None && Banner != null) Banner(n);
            if (Changed != null) Changed();
            return true;
        }

        public void MarkAllRead()
        {
            bool any = false;
            foreach (Note n in _history) if (!n.Read) { n.Read = true; any = true; }
            if (any && Changed != null) Changed();
        }

        public void Remove(long id)
        {
            if (_history.RemoveAll(n => n.Id == id) > 0 && Changed != null) Changed();
        }

        public void Clear()
        {
            if (_history.Count == 0) return;
            _history.Clear();
            if (Changed != null) Changed();
        }

        /// <summary>Removes every mirrored note (used when mirroring is switched off or permission is revoked).</summary>
        public void ForgetMirrored()
        {
            if (_history.RemoveAll(n => n.Mirrored) > 0 && Changed != null) Changed();
        }
    }

    public enum MirrorStatus { Off, Requesting, Allowed, Denied, Unsupported, Error }

    /// <summary>
    /// State machine for optional Windows-notification mirroring. Pure logic: the WinRT listener is driven from the
    /// app layer. Mirroring needs BOTH the user's opt-in inside TopLeaf and Windows' own permission. Only notifications
    /// that arrive after it is enabled are mirrored, each once; ids are kept in memory only.
    /// </summary>
    public sealed class MirrorController
    {
        private readonly HashSet<uint> _seen = new HashSet<uint>();
        private bool _primed;
        public MirrorStatus Status { get; private set; }
        public string Detail { get; private set; }

        public MirrorController() { Status = MirrorStatus.Off; Detail = "Off"; }

        public void BeginRequest() { Status = MirrorStatus.Requesting; Detail = "Asking Windows for permission"; _primed = false; _seen.Clear(); }

        /// <summary>Feed the result of UserNotificationListener access ("Allowed", "Denied", "Unspecified").</summary>
        public void OnAccess(string access)
        {
            if (access == "Allowed")
            {
                if (Status != MirrorStatus.Allowed) { _primed = false; _seen.Clear(); }
                Status = MirrorStatus.Allowed; Detail = "On";
            }
            else
            {
                Status = MirrorStatus.Denied;
                Detail = "Windows denied notification access. Allow it in Settings › Privacy & security › Notifications.";
                _seen.Clear(); _primed = false;
            }
        }

        public void OnUnsupported(string why) { Status = MirrorStatus.Unsupported; Detail = why; _seen.Clear(); }
        public void OnError(string why) { Status = MirrorStatus.Error; Detail = why; }
        public void TurnOff() { Status = MirrorStatus.Off; Detail = "Off"; _seen.Clear(); _primed = false; }

        /// <summary>
        /// Given the ids currently in Windows' notification list, returns the ones to mirror now. The first call after
        /// enabling only records what is already there (so turning the feature on never floods you with old items).
        /// </summary>
        public List<uint> NewIds(IEnumerable<uint> current)
        {
            var result = new List<uint>();
            if (Status != MirrorStatus.Allowed) return result;
            var cur = new HashSet<uint>(current);
            if (!_primed)
            {
                _seen.UnionWith(cur);
                _primed = true;
                return result;
            }
            foreach (uint id in cur) if (_seen.Add(id)) result.Add(id);
            _seen.IntersectWith(cur); // forget dismissed ones so memory stays bounded
            return result;
        }
    }

    /// <summary>Chooses where a banner goes: exactly one display, never all of them.</summary>
    public static class BannerTarget
    {
        public static DisplayInfo Choose(IList<DisplayInfo> displays, string mode, double cursorX, double cursorY, ICollection<string> fullscreenDisplays)
        {
            if (displays == null || displays.Count == 0) return null;
            var usable = displays.Where(d => fullscreenDisplays == null || !fullscreenDisplays.Contains(d.Name)).ToList();
            if (usable.Count == 0) return null;
            if (mode == "Primary")
            {
                DisplayInfo p = usable.FirstOrDefault(d => d.Primary);
                if (p != null) return p;
            }
            DisplayInfo atCursor = DisplayLayout.DisplayAt(displays, cursorX, cursorY);
            if (atCursor != null && usable.Contains(atCursor)) return atCursor;
            return usable.FirstOrDefault(d => d.Primary) ?? usable[0];
        }
    }
}
