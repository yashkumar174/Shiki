using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Shiki.UI.Dashboard;

namespace Shiki.UI;

/// <summary>
/// How a card arrives: as a thought of the cat's. Three puffs rise from the cat, each bigger than
/// the last, and the card opens out of the third; it goes back the same way. A card further off
/// (behind another one, or with the cat hidden) just opens, without the puffs.
/// </summary>
public sealed class Thought
{
    /// <summary>The space between the cat and its thought: enough for the puffs.</summary>
    public const double Room = 32;
    const int PuffApart = 65, PuffsFirst = 170, OpenMs = 340, FoldMs = 150;

    readonly Window _window;
    readonly FrameworkElement _card;
    readonly Func<Rect> _where;
    readonly bool _blooms;
    readonly ScaleTransform _scale = new(1, 1);
    Trail? _trail;
    bool _open, _folding;

    /// <param name="where">Where the card is on screen (DIPs).</param>
    /// <param name="blooms">False when the card has an opening of its own: only the puffs.</param>
    public Thought(Window window, FrameworkElement card, Func<Rect> where, bool blooms = true)
    {
        (_window, _card, _where, _blooms) = (window, card, where, blooms);
        if (blooms) card.RenderTransform = _scale;
        window.LocationChanged += (_, _) => Follow();
        card.SizeChanged += (_, _) => Follow();
        window.IsVisibleChanged += (_, _) => { if (!window.IsVisible) Drop(); };
        window.Closed += (_, _) => Drop();
    }

    /// <summary>A card that fills its window but for a see-through margin.</summary>
    public Thought(Window window, FrameworkElement card, double pad)
        : this(window, card, () => new Rect(window.Left + pad, window.Top + pad, Math.Max(1, window.ActualWidth - pad * 2), Math.Max(1, window.ActualHeight - pad * 2))) { }

    static bool Motion => SystemParameters.ClientAreaAnimation;

    /// <summary>The puffs, then the card, once it's where it belongs.</summary>
    /// <param name="wait">False: the card opens along with the puffs (the person asked for it and is about to type).</param>
    public void Open(bool wait = true, bool bloom = true)
    {
        if (_folding || _open) return;
        _open = true;
        var card = _where();
        var cat = BesideCat.Cat?.Invoke()?.Body;
        var path = cat is { } body ? Path(body, card) : null;
        Follow();
        _window.Opacity = 1;
        if (!_blooms || !bloom) return;
        // It grows from the side the cat is on.
        var root = path?.To ?? (cat is { } c ? new Point(c.X + c.Width / 2, c.Y + c.Height / 2) : new Point(card.X + card.Width / 2, card.Bottom));
        _card.RenderTransformOrigin = new Point(Math.Clamp((root.X - card.X) / card.Width, 0, 1), Math.Clamp((root.Y - card.Y) / card.Height, 0, 1));
        _card.BeginAnimation(UIElement.OpacityProperty, null);
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (!Motion) return;
        int first = path != null && wait ? PuffsFirst : 0;
        var ease = new BackEase { Amplitude = 0.32, EasingMode = EasingMode.EaseOut };
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) _scale.BeginAnimation(side, After(0.12, 1, first, OpenMs, ease));
        _card.BeginAnimation(UIElement.OpacityProperty, After(0, 1, first, 120, null));
    }

    /// <summary>From one value to the other after a wait, already at the first while it waits.</summary>
    internal static DoubleAnimationUsingKeyFrames After(double from, double to, int wait, int ms, IEasingFunction? ease)
    {
        var run = new DoubleAnimationUsingKeyFrames();
        run.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.Zero));
        run.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(wait)));
        run.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(wait + ms), ease));
        return run;
    }

    /// <summary>Back into the cat's head.</summary>
    public void Fold(Action done)
    {
        if (_folding) return;
        _folding = true;
        _trail?.Sink();
        if (!Motion || !_open || !_blooms) { done(); return; }
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            _scale.BeginAnimation(side, new DoubleAnimation(0.25, TimeSpan.FromMilliseconds(FoldMs)) { EasingFunction = ease });
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(FoldMs));
        var last = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(FoldMs + 90) };
        last.Tick += (_, _) => { last.Stop(); done(); };
        _card.BeginAnimation(UIElement.OpacityProperty, fade);
        last.Start();
    }

    /// <summary>Shown again after it was put away (the same window).</summary>
    public void Drop()
    {
        _open = _folding = false;
        _trail?.Close();
        _trail = null;
    }

    /// <summary>The puffs stay between the cat and the card, wherever either goes.</summary>
    public void Follow()
    {
        if (!_open || _folding || !_window.IsVisible) return;
        var path = BesideCat.Cat?.Invoke()?.Body is { } cat ? Path(cat, _where()) : null;
        if (path is not { } way)
        {
            _trail?.Close();
            _trail = null;
            return;
        }
        if (_trail == null)
        {
            _trail = new Trail();
            _trail.Lay(way.From, way.To);
            _trail.Show();
            _trail.Rise();
        }
        else _trail.Lay(way.From, way.To);
    }

    /// <summary>From the cat to the nearest edge of the card; null when they touch, or something else is in between.</summary>
    internal static (Point From, Point To)? Path(Rect cat, Rect card)
    {
        double up = cat.Top - card.Bottom, down = card.Top - cat.Bottom, left = cat.Left - card.Right, right = card.Left - cat.Right;
        double gap = Math.Max(Math.Max(up, down), Math.Max(left, right));
        if (gap is < 12 or > Room + 16) return null;
        // Level with the cat: one that only passes its corner belongs to the card before it.
        if ((gap == up || gap == down ? Math.Max(left, right) : Math.Max(up, down)) > -16) return null;
        double cx = cat.X + cat.Width / 2, cy = cat.Y + cat.Height / 2;
        double Along(double at, double from, double to) => to - from < 60 ? (from + to) / 2 : Math.Clamp(at, from + 28, to - 28);
        if (gap == up) return (new Point(cx, cat.Top), new Point(Along(cx - 16, card.Left, card.Right), card.Bottom));
        if (gap == down) return (new Point(cx, cat.Bottom), new Point(Along(cx - 16, card.Left, card.Right), card.Top));
        if (gap == left) return (new Point(cat.Left, cy), new Point(card.Right, Along(cy - 14, card.Top, card.Bottom)));
        return (new Point(cat.Right, cy), new Point(card.Left, Along(cy - 14, card.Top, card.Bottom)));
    }

    /// <summary>The three puffs along the way: middle and radius, the smallest by the cat.</summary>
    internal static (Point Middle, double Radius)[] Puffs(Point from, Point to)
    {
        bool upright = Math.Abs(to.Y - from.Y) >= Math.Abs(to.X - from.X) || Math.Abs(to.X - from.X) < 1;
        double gap = upright ? to.Y - from.Y : to.X - from.X, long_ = Math.Abs(gap);
        double[] sizes = [0.09, 0.135, 0.19], at = [0.15, 0.42, 0.76];
        var puffs = new (Point, double)[3];
        for (int i = 0; i < 3; i++)
        {
            double t = at[i];
            // A lazy curve: sideways first, then along.
            double side = 1 - (1 - t) * (1 - t);
            puffs[i] = (upright
                ? new Point(from.X + (to.X - from.X) * side, from.Y + gap * t)
                : new Point(from.X + gap * t, from.Y + (to.Y - from.Y) * side), sizes[i] * long_);
        }
        return puffs;
    }

    /// <summary>One puff, in the look of the cards.</summary>
    internal static Ellipse Puff(DashPalette p, double radius) => new()
    {
        Width = radius * 2,
        Height = radius * 2,
        Fill = DashKit.B(p.Card),
        Stroke = DashKit.B(p.Dark ? Lift(p.Line) : p.Line),
        StrokeThickness = 1,
        RenderTransformOrigin = new Point(0.5, 0.5),
        IsHitTestVisible = false,
    };

    // The night's hairline alone is lost on a dark wallpaper at this size.
    static Color Lift(Color c) => Color.FromRgb((byte)(c.R + 24), (byte)(c.G + 26), (byte)(c.B + 30));

    /// <summary>Pops in after a wait; Sinks out.</summary>
    internal static void Rise(Ellipse puff, int index)
    {
        var scale = new ScaleTransform(1, 1);
        var drift = new TranslateTransform();
        puff.RenderTransform = new TransformGroup { Children = { scale, drift } };
        if (!Motion) return;
        var ease = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut };
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            var pop = new DoubleAnimationUsingKeyFrames();
            pop.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, TimeSpan.Zero));
            pop.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, TimeSpan.FromMilliseconds(index * PuffApart)));
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1, TimeSpan.FromMilliseconds(index * PuffApart + 210), ease));
            scale.BeginAnimation(side, pop);
        }
        // They hang in the air, each in its own time.
        var float_ = new DoubleAnimation(-0.9, 0.9, TimeSpan.FromMilliseconds(1300 + index * 260)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        Timeline.SetDesiredFrameRate(float_, 20);
        drift.BeginAnimation(TranslateTransform.YProperty, float_);
    }

    internal static void Sink(Ellipse puff, int index)
    {
        if (!Motion || puff.RenderTransform is not TransformGroup { Children: [ScaleTransform scale, ..] }) { puff.Visibility = Visibility.Collapsed; return; }
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            scale.BeginAnimation(side, new DoubleAnimation(0, TimeSpan.FromMilliseconds(90)) { BeginTime = TimeSpan.FromMilliseconds(60 + (2 - index) * 40) });
    }

    /// <summary>The puffs' own little window, between the cat and the card. The mouse and the cat's own pictures go through it.</summary>
    sealed class Trail : Window
    {
        const double Around = 12;
        readonly Canvas _canvas = new();
        readonly Ellipse[] _puffs = new Ellipse[3];
        Point _from, _to;

        public Trail()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            IsHitTestVisible = false;
            Title = "Shiki thought";
            for (int i = 0; i < 3; i++) _canvas.Children.Add(_puffs[i] = Puff(DashPalette.Now, 4));
            Content = _canvas;
            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000000 | 0x80 | 0x20);
                SetWindowDisplayAffinity(hwnd, 0x11);
            };
        }

        public void Lay(Point from, Point to)
        {
            if (from == _from && to == _to) return;
            (_from, _to) = (from, to);
            var box = new Rect(from, to);
            box.Inflate(Around, Around);
            (Left, Top, Width, Height) = (box.X, box.Y, box.Width, box.Height);
            var puffs = Puffs(from, to);
            for (int i = 0; i < 3; i++)
            {
                _puffs[i].Width = _puffs[i].Height = puffs[i].Radius * 2;
                Canvas.SetLeft(_puffs[i], puffs[i].Middle.X - puffs[i].Radius - box.X);
                Canvas.SetTop(_puffs[i], puffs[i].Middle.Y - puffs[i].Radius - box.Y);
            }
        }

        public void Rise() { for (int i = 0; i < 3; i++) Thought.Rise(_puffs[i], i); }
        public void Sink() { for (int i = 0; i < 3; i++) Thought.Sink(_puffs[i], i); }
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
}
