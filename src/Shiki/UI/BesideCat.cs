using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Shiki.UI;

/// <summary>
/// Where everything Shiki shows by itself goes: beside the cat, wherever it sits, the nearest
/// first, never over each other, the cat or the chat. When the cat has moved and settled, they
/// come along. With no cat on screen they sit in the bottom-right corner.
/// </summary>
public static class BesideCat
{
    const double Gap = 6;

    sealed class Popup(Window window, double pad, int rank, int order, Thought? thought)
    {
        public Window Window => window;
        public double Pad => pad;
        public int Rank => rank;
        public int Order => order;
        public Thought? Thought => thought;
        public bool Placed;
        public Rect Spot;
    }

    static readonly List<Popup> _open = [];
    static readonly DispatcherTimer _follow = new() { Interval = TimeSpan.FromMilliseconds(250) };
    static int _orders;
    static string _last = "";
    static Rect _catThen;

    /// <summary>The cat on screen, and the side of it that's open; null while it's hidden.</summary>
    public static Func<(Rect Body, Vector Away)?>? Cat { get; set; }
    /// <summary>Where the chat, the voice pill or the bar is just now.</summary>
    public static Func<IEnumerable<Rect>>? Taken { get; set; }

    static BesideCat() => _follow.Tick += (_, _) => Follow();

    /// <summary>Keeps this window beside the cat until it closes.</summary>
    /// <param name="pad">The see-through margin around its card (for the shadow).</param>
    /// <param name="rank">Lower sits nearer the cat.</param>
    /// <param name="thought">It comes out of the cat like a thought, once it has its place.</param>
    public static void Add(Window window, double pad, int rank, Thought? thought = null)
    {
        if (_open.Any(p => p.Window == window)) return;
        _open.Add(new Popup(window, pad, rank, _orders++, thought));
        window.Closed += (_, _) => Remove(window);
        window.SizeChanged += (_, _) => Arrange();
        window.IsVisibleChanged += (_, _) => Arrange();
        _follow.Start();
        Arrange();
    }

    /// <summary>It goes its own way from now on (dragged somewhere by the person).</summary>
    public static void Remove(Window window)
    {
        foreach (var p in _open.Where(p => p.Window == window)) p.Thought?.Drop();
        if (_open.RemoveAll(p => p.Window == window) > 0) Arrange();
        if (_open.Count == 0) _follow.Stop();
    }

    static void Follow()
    {
        if (!_open.Any(p => p.Window.IsVisible)) return;
        // A walking cat isn't chased: once it's still for a moment, they come along.
        var cat = Cat?.Invoke()?.Body ?? default;
        bool still = Math.Abs(cat.X - _catThen.X) < 1 && Math.Abs(cat.Y - _catThen.Y) < 30;
        _catThen = cat;
        if (still && State() != _last) Arrange();
    }

    static string State()
    {
        var area = SystemParameters.WorkArea;
        var cat = Cat?.Invoke();
        // In steps, so breathing, stretching and peeking don't move anything.
        static string R(Rect r) => $"{Math.Round(r.X / 24)},{Math.Round(r.Y / 24)},{Math.Round(r.Width / 24)},{Math.Round(r.Height / 24)}";
        return $"{area}|{(cat is { } c ? $"{Math.Round(c.Body.X / 24)},{(c.Away.X != 0 ? Math.Round(c.Body.Y / 24) : 0)},{c.Away}" : "")}|{string.Join(";", (Taken?.Invoke() ?? []).Select(R))}";
    }

    static void Arrange()
    {
        var shown = _open.Where(p => p.Window.IsVisible && p.Window.ActualHeight > p.Pad * 2 && p.Window.ActualWidth > p.Pad * 2).OrderBy(p => p.Rank).ThenBy(p => p.Order).ToList();
        _last = State();
        // Put away for now: the next time it shows, it comes out of the cat again.
        foreach (var away_ in _open.Where(p => p.Placed && !shown.Contains(p)))
        {
            away_.Placed = false;
            away_.Thought?.Drop();
        }
        if (shown.Count == 0) return;
        var cat = Cat?.Invoke();
        var spots = Layout(SystemParameters.WorkArea, cat?.Body, cat?.Away ?? new Vector(0, -1), (Taken?.Invoke() ?? []).ToList(),
            shown.Select(p => new Size(p.Window.ActualWidth - p.Pad * 2, p.Window.ActualHeight - p.Pad * 2)).ToList(), shown[0].Thought != null ? Thought.Room : Gap);
        for (int i = 0; i < shown.Count; i++)
        {
            var popup = shown[i];
            if (popup.Placed && popup.Spot == spots[i])
            {
                popup.Thought?.Follow();
                continue;
            }
            // A real move glides; a card growing by a word or a line just stays where it belongs.
            bool far = Math.Abs(popup.Spot.X - spots[i].X) + Math.Abs(popup.Spot.Bottom - spots[i].Bottom) > 60;
            Move(popup.Window, spots[i].X - popup.Pad, spots[i].Y - popup.Pad, glide: popup.Placed && far && SystemParameters.ClientAreaAnimation);
            bool first = !popup.Placed;
            popup.Placed = true;
            popup.Spot = spots[i];
            if (first) popup.Thought?.Open();
        }
    }

    static void Move(Window window, double left, double top, bool glide)
    {
        if (!glide)
        {
            window.BeginAnimation(Window.LeftProperty, null);
            window.BeginAnimation(Window.TopProperty, null);
            window.Left = left;
            window.Top = top;
            return;
        }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        window.BeginAnimation(Window.LeftProperty, new DoubleAnimation(left, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        window.BeginAnimation(Window.TopProperty, new DoubleAnimation(top, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    /// <summary>
    /// A spot for each card (nearest the cat first): on the screen, clear of the cat, of what's
    /// taken and of each other, as near as it goes to where it would sit with nothing in the way.
    /// The cat itself gets the wider gap (<paramref name="near"/>), for the puffs of a thought.
    /// </summary>
    public static IReadOnlyList<Rect> Layout(Rect area, Rect? cat, Vector away, IReadOnlyList<Rect> taken, IReadOnlyList<Size> sizes, double near = Gap)
    {
        var inside = Rect.Inflate(area, -8, -8);
        var blocked = new List<Rect>();
        Rect body;
        if (cat is { } c)
        {
            // Room for the cat sitting up, also while it only peeks over the edge.
            if (away.Y < 0) c.Y = Math.Min(c.Y, area.Bottom - c.Height);
            else if (away.Y > 0) c.Y = Math.Max(c.Y, area.Top);
            else if (away.X > 0) c.X = Math.Max(c.X, area.Left);
            else c.X = Math.Min(c.X, area.Right - c.Width);
            body = c;
            blocked.Add(c);
        }
        else
        {
            body = new Rect(area.Right, area.Bottom, 0, 0);
            away = new Vector(0, -1);
        }
        blocked.AddRange(taken);

        double cx = body.X + body.Width / 2, cy = body.Y + body.Height / 2;
        var placed = new List<Rect>();
        foreach (var size in sizes)
        {
            double w = Math.Min(size.Width, inside.Width), h = Math.Min(size.Height, inside.Height);
            double X(double x) => Math.Clamp(x, inside.Left, inside.Right - w);
            double Y(double y) => Math.Clamp(y, inside.Top, inside.Bottom - h);
            // Where it would sit with nothing in the way.
            double bx = away.X > 0 ? body.Right + near : away.X < 0 ? body.Left - near - w : cx - w / 2;
            double by = away.Y < 0 ? body.Top - near - h : away.Y > 0 ? body.Bottom + near : cy - h / 2;
            bx = X(bx);
            by = Y(by);
            var xs = new List<double> { bx };
            var ys = new List<double> { by };
            foreach (var b in blocked)
            {
                double gap = b == body ? near : Gap;
                xs.Add(X(b.Left - gap - w));
                xs.Add(X(b.Right + gap));
                ys.Add(Y(b.Top - gap - h));
                ys.Add(Y(b.Bottom + gap));
            }
            Rect? best = null;
            double least = double.MaxValue;
            foreach (var x in xs)
                foreach (var y in ys)
                {
                    var spot = new Rect(x, y, w, h);
                    if (blocked.Any(b => Overlap(b, spot))) continue;
                    // One above the other reads better than side by side.
                    double far = Math.Abs(x - bx) * 1.3 + Math.Abs(y - by);
                    if (far < least - 0.5) (best, least) = (spot, far);
                }
            var at = best ?? new Rect(bx, by, w, h);
            placed.Add(at);
            blocked.Add(at);
        }
        return placed;
    }

    static bool Overlap(Rect a, Rect b) => a.Left < b.Right - 0.5 && b.Left < a.Right - 0.5 && a.Top < b.Bottom - 0.5 && b.Top < a.Bottom - 0.5;
}
