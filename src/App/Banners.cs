using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TopLeaf.Core;

namespace TopLeaf.App
{
    /// <summary>A top-right notification banner. Slides down from under the bar, never takes focus.</summary>
    internal sealed class BannerWindow : TopWindow
    {
        public const double WidthDip = 364;
        private readonly Border _card;
        private readonly TranslateTransform _slide = new TranslateTransform();
        private readonly DispatcherTimer _life;
        private bool _hover, _gone;
        public readonly Note Note;
        public DisplayBar Bar;
        public double HeightDip { get; private set; }
        public event Action<BannerWindow> Gone;

        public BannerWindow(Controller c, Note n, double seconds)
        {
            Note = n;
            Title = "TopLeaf|banner";
            _card = Panels.NoteCard(c, n, true, () => Dismiss());
            _card.Width = WidthDip;
            _card.RenderTransform = _slide;
            var root = new Grid { ClipToBounds = true };
            root.Children.Add(_card);
            Content = root;
            _card.Measure(new Size(WidthDip, double.PositiveInfinity));
            HeightDip = Math.Ceiling(_card.DesiredSize.Height) + 1;
            _life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            _life.Tick += (s, e) => { if (!_hover) Dismiss(); };
            _card.MouseEnter += (s, e) => { _hover = true; };
            _card.MouseLeave += (s, e) => { _hover = false; _life.Stop(); _life.Interval = TimeSpan.FromSeconds(2.5); _life.Start(); };
            _card.MouseLeftButtonUp += (s, e) => { c.OpenNotificationCentre(Bar); Dismiss(); };
        }

        public void ShowAt(PxRect r)
        {
            SetPx(r, IntPtr.Zero);
            _card.Opacity = 0;
            ShowQuiet();
            Restack(IntPtr.Zero);
            Ui.Animate(_slide, TranslateTransform.YProperty, 0, 280, null, -Math.Min(40, HeightDip * 0.5));
            Ui.Animate(_card, UIElement.OpacityProperty, 1, 220, null, 0);
            _life.Start();
        }

        public void MoveTo(PxRect r) { SetPx(r, IntPtr.Zero); }

        public void Dismiss()
        {
            if (_gone) return;
            _gone = true;
            _life.Stop();
            Ui.Animate(_slide, TranslateTransform.YProperty, -Math.Min(30, HeightDip * 0.4), 180);
            Ui.Animate(_card, UIElement.OpacityProperty, 0, 180, () =>
            {
                try { Close(); } catch { }
                if (Gone != null) Gone(this);
            });
        }
    }

    /// <summary>Shows each note on exactly one display, newest on top, at most three at a time.</summary>
    internal sealed class BannerStack
    {
        private readonly Controller _c;
        private readonly List<BannerWindow> _active = new List<BannerWindow>();
        private readonly Queue<Note> _waiting = new Queue<Note>();
        public const int Max = 3;

        public BannerStack(Controller c) { _c = c; }

        public int ActiveCount { get { return _active.Count; } }
        public IEnumerable<BannerWindow> Active { get { return _active; } }

        public void Show(Note n)
        {
            if (_active.Count >= Max) { _waiting.Enqueue(n); while (_waiting.Count > 10) _waiting.Dequeue(); return; }
            DisplayBar bar = _c.BannerDisplay();
            if (bar == null) return; // every display is fullscreen: it stays in the notification centre
            var w = new BannerWindow(_c, n, _c.Settings.BannerSeconds) { Bar = bar };
            w.Gone += x => { _active.Remove(x); Relayout(false); if (_waiting.Count > 0 && _active.Count < Max) Show(_waiting.Dequeue()); };
            _active.Insert(0, w);
            Relayout(true);
            if (_c.Settings.Sound) Sound.Play(_c.Settings.SoundVolume);
        }

        private void Relayout(bool newest)
        {
            var byBar = _active.GroupBy(b => b.Bar);
            foreach (var g in byBar)
            {
                DisplayBar bar = g.Key;
                double s = bar.Display.Scale;
                int edge = DisplayLayout.ToPx(10, s), gap = DisplayLayout.ToPx(8, s);
                int top = bar.Band.B + DisplayLayout.ToPx(6, s);
                int right = bar.Display.Bounds.R - edge;
                foreach (BannerWindow b in g)
                {
                    int w = DisplayLayout.ToPx(BannerWindow.WidthDip, s), h = DisplayLayout.ToPx(b.HeightDip, s);
                    var r = new PxRect(right - w, top, right, top + h);
                    if (newest && b == _active[0]) b.ShowAt(r); else b.MoveTo(r);
                    top += h + gap;
                }
            }
        }

        public void DismissAll()
        {
            _waiting.Clear();
            foreach (BannerWindow b in _active.ToList()) b.Dismiss();
        }

        /// <summary>Banners on a display that just went fullscreen are tucked away (the notes remain in the centre).</summary>
        public void HideOn(DisplayBar bar)
        {
            foreach (BannerWindow b in _active.Where(x => x.Bar == bar).ToList()) b.Dismiss();
        }
    }
}
