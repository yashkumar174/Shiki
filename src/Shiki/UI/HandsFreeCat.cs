using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Shiki.Shell;
using Shiki.UI.Dashboard;

namespace Shiki.UI;

/// <summary>What the hands-free cat is up to.</summary>
public enum HandsFreeMood { Ready, Listening, Hearing, Thinking, Working, Talking, Paused }

/// <summary>
/// Hands-free: a swing comes down from the top edge of the screen with the cat lying on it, its
/// paws over the edge and its tail hanging down behind. The seat is the sign: it says "Listening",
/// your words as you say them, or what the cat is doing, with a stop button, and is as wide as
/// that needs. A short answer is a thought under it. It never takes the keyboard. Esc twice, the
/// stop button or the shortcut again, and it's pulled back up.
/// </summary>
public sealed class HandsFreeCat : Window
{
    const double Wide = 520, Tall = 360, SignHeight = 34, MostWords = 290, SayWidth = 340, TopGap = 6;

    // The seat is always the night's ink: a light cat needs something dark to lie on.
    readonly DashPalette _p = DashPalette.Night;
    readonly CatSkin _skin;
    readonly double _c;
    readonly Image _cat = Sprite(), _tail = Sprite(), _leftPaw = Sprite(), _rightPaw = Sprite();
    readonly Canvas _canvas = new(), _hanging = new(), _body = new();
    readonly RotateTransform _swing = new(), _lean = new();
    readonly TranslateTransform _drop = new(), _breath = new(), _leftTap = new(), _rightTap = new();
    readonly Border _sign, _stop, _say;
    readonly StackPanel _row;
    readonly Ellipse _glow;
    readonly Ellipse[] _puffs = new Ellipse[3];
    readonly TextBlock _words, _sayText;
    readonly Waveform _wave;
    readonly Rectangle[] _cords = new Rectangle[2];
    readonly Ellipse[] _rings = new Ellipse[2];
    readonly RotateTransform _sweepTurn = new() { CenterX = 0.5, CenterY = 0.5 };
    readonly Brush _edge, _sweep;
    readonly DispatcherTimer _life = new() { Interval = TimeSpan.FromMilliseconds(110) };
    readonly DispatcherTimer _sayGoes = new(), _flashGoes = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly KeyProc _keyProc;
    readonly double _catTop, _signTop, _catLeft;
    IntPtr _keyHook;
    long _lastEsc = long.MinValue / 2;
    long _posedUntil, _nextBlink = 2500, _blinkUntil, _nextTwitch = 4000, _twitchUntil;
    CatFine.Ear _twitch;
    double _tailAt;
    int _beat;
    string? _flash;
    string _label = "";

    // The ride down: 0 above the edge, 1 hanging, past 1 the cords give a little. The swing is a
    // pendulum, and the cat on it leans a moment behind. The seat's width springs to its words.
    double _y, _vy, _angle, _va, _leanAngle, _vl, _w = SignHeight, _vw, _want = SignHeight;
    TimeSpan _last;
    bool _moving, _leaving, _landed;
    double _leaveFrom;
    Action? _gone;

    public HandsFreeMood Mood { get; private set; } = HandsFreeMood.Ready;
    /// <summary>The words on the sign.</summary>
    public string Sign => _words.Text;
    /// <summary>The answer in its thought, while it shows.</summary>
    public string? Saying => _say.Visibility == Visibility.Visible ? _sayText.Text : null;

    public event Action? StopPressed;
    /// <summary>The thought was clicked: the person wants all of it.</summary>
    public event Action? SayPressed;

    static Image Sprite()
    {
        var image = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        return image;
    }

    /// <param name="listens">False in tests: no watching for Esc.</param>
    public HandsFreeCat(CatSkin skin, bool listens = true)
    {
        _skin = skin;
        var k = new DashKit(_p);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Title = "Shiki hands-free";
        Width = Wide;
        Height = Tall;
        // Whole screen pixels for each fine pixel of the cat, so it's crisp at any scaling.
        double scale = NativeMethods.SystemScale;
        _c = Math.Max(1, Math.Round(1.6 * scale)) / scale;
        _catTop = TopGap;
        _signTop = Math.Round((_catTop + (CatFine.Height - 2) * _c) * scale) / scale;
        _catLeft = Math.Round((Wide - CatFine.Width * _c) / 2 * scale) / scale;

        // ---- The cords, from beyond the edge to a ring at each end of the seat ----
        var cord = new LinearGradientBrush(Color.FromRgb(0x8C, 0x97, 0xAD), Color.FromRgb(0x5D, 0x69, 0x82), 90);
        cord.Freeze();
        for (int i = 0; i < 2; i++)
        {
            _cords[i] = new Rectangle { Width = 1.6, Height = _signTop + 200, Fill = cord, IsHitTestVisible = false };
            Canvas.SetTop(_cords[i], -200);
            _hanging.Children.Add(_cords[i]);
        }

        // ---- A glow that breathes with your voice ----
        var (warm, cool) = Voice(skin);
        var light = new RadialGradientBrush(Color.FromArgb(0xC0, warm.R, warm.G, warm.B), Color.FromArgb(0, warm.R, warm.G, warm.B));
        light.Freeze();
        _glow = new Ellipse { Height = SignHeight + 34, Fill = light, Opacity = 0, IsHitTestVisible = false };
        Canvas.SetTop(_glow, _signTop - 13);
        _hanging.Children.Add(_glow);

        // ---- The tail, behind the seat ----
        (_tail.Width, _tail.Height) = (CatFine.TailWidth * _c, CatFine.TailHeight * _c);
        Canvas.SetLeft(_tail, _catLeft + 18 * _c);
        Canvas.SetTop(_tail, _signTop + SignHeight - 2 * _c);
        _hanging.Children.Add(_tail);

        // ---- The cat ----
        (_cat.Width, _cat.Height) = (CatFine.Width * _c, CatFine.Height * _c);
        Canvas.SetLeft(_cat, _catLeft);
        Canvas.SetTop(_cat, _catTop);
        _body.Children.Add(_cat);
        (_lean.CenterX, _lean.CenterY) = (Wide / 2, _signTop);
        _body.RenderTransform = new TransformGroup { Children = { _breath, _lean } };
        _hanging.Children.Add(_body);

        // ---- The seat ----
        var bars = new LinearGradientBrush(cool, warm, 0) { MappingMode = BrushMappingMode.RelativeToBoundingBox };
        bars.Freeze();
        _wave = new Waveform(bars, 15, 3, 2.6) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        _wave.Shade(cool, warm);
        _words = k.Text("Listening", 13, _p.Text, FontWeights.SemiBold);
        _words.VerticalAlignment = VerticalAlignment.Center;
        _words.MaxWidth = MostWords;
        _row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 0, 0), Children = { _wave, _words } };
        _stop = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(11),
            Background = DashKit.B(_p.Text),
            Margin = new Thickness(0, 0, 5, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = "Stop hands-free (or press Esc twice)",
            Child = new Rectangle { Width = 8, Height = 8, RadiusX = 2, RadiusY = 2, Fill = DashKit.B(_p.Card), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        _stop.MouseEnter += (_, _) => _stop.Background = Brushes.White;
        _stop.MouseLeave += (_, _) => _stop.Background = DashKit.B(_p.Text);
        _stop.MouseLeftButtonUp += (_, e) => { e.Handled = true; StopPressed?.Invoke(); };

        // Light from above along its upper edge; while it works, a light runs round it.
        _edge = new LinearGradientBrush(Color.FromRgb(0x46, 0x53, 0x70), Color.FromRgb(0x1E, 0x27, 0x39), 90);
        _edge.Freeze();
        _sweep = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            RelativeTransform = _sweepTurn,
            GradientStops = { new GradientStop(Color.FromRgb(0x2A, 0x35, 0x4B), 0), new GradientStop(Color.FromRgb(0x2A, 0x35, 0x4B), 0.55), new GradientStop(cool, 0.85), new GradientStop(warm, 1) },
        };
        var seat = new LinearGradientBrush(Color.FromRgb(0x1D, 0x26, 0x39), Color.FromRgb(0x11, 0x17, 0x24), 90);
        seat.Freeze();
        _sign = new Border
        {
            Height = SignHeight,
            Width = SignHeight,
            CornerRadius = new CornerRadius(SignHeight / 2),
            Background = seat,
            BorderBrush = _edge,
            BorderThickness = new Thickness(1.2),
            Child = new Grid { ClipToBounds = true, Children = { _row, _stop } },
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 5, Direction = 270, Opacity = 0.42, Color = Color.FromRgb(0x05, 0x08, 0x12) },
        };
        Canvas.SetTop(_sign, _signTop);
        _hanging.Children.Add(_sign);
        for (int i = 0; i < 2; i++)
        {
            _rings[i] = new Ellipse { Width = 6, Height = 6, Fill = DashKit.B(_p.Card), Stroke = DashKit.B(Color.FromRgb(0x8C, 0x97, 0xAD)), StrokeThickness = 1.5, IsHitTestVisible = false };
            Canvas.SetTop(_rings[i], _signTop - 2.5);
            _hanging.Children.Add(_rings[i]);
        }

        // ---- Its paws, over the edge ----
        foreach (var (paw, at, tap) in new[] { (_leftPaw, 3, _leftTap), (_rightPaw, CatFine.Width - 3 - CatFine.PawWidth, _rightTap) })
        {
            (paw.Width, paw.Height) = (CatFine.PawWidth * _c, CatFine.PawHeight * _c);
            paw.Source = CatFine.Paw(skin);
            paw.RenderTransform = tap;
            Canvas.SetLeft(paw, _catLeft + at * _c);
            Canvas.SetTop(paw, _signTop - 4 * _c);
            _hanging.Children.Add(paw);
        }

        _swing.CenterX = Wide / 2;
        _hanging.RenderTransform = new TransformGroup { Children = { _swing, _drop } };
        _canvas.Children.Add(_hanging);

        // ---- Its answer: a thought, under the seat ----
        var now = new DashKit(DashPalette.Now);
        _sayText = now.Text("", 13.5, now.P.Text, wrap: true);
        _sayText.MaxHeight = 96;
        _sayText.TextTrimming = TextTrimming.CharacterEllipsis;
        _say = new Border
        {
            MaxWidth = SayWidth,
            Padding = new Thickness(17, 11, 17, 12),
            CornerRadius = new CornerRadius(20),
            Background = DashKit.B(now.P.Card),
            BorderBrush = DashKit.B(now.P.Line),
            BorderThickness = new Thickness(1),
            Child = _sayText,
            Visibility = Visibility.Collapsed,
            Cursor = Cursors.Hand,
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Direction = 270, Opacity = now.P.Dark ? 0.45 : 0.2 },
        };
        _say.SizeChanged += (_, _) => Canvas.SetLeft(_say, (Wide - _say.ActualWidth) / 2);
        _say.MouseLeftButtonUp += (_, e) => { e.Handled = true; Hush(); SayPressed?.Invoke(); };
        double signBottom = _signTop + SignHeight;
        Canvas.SetTop(_say, signBottom + Thought.Room);
        var way = Thought.Puffs(new Point(Wide / 2 - 8, signBottom), new Point(Wide / 2 - 30, signBottom + Thought.Room));
        for (int i = 0; i < 3; i++)
        {
            _puffs[i] = Thought.Puff(now.P, way[i].Radius);
            _puffs[i].Visibility = Visibility.Collapsed;
            Canvas.SetLeft(_puffs[i], way[i].Middle.X - way[i].Radius);
            Canvas.SetTop(_puffs[i], way[i].Middle.Y - way[i].Radius);
            _canvas.Children.Add(_puffs[i]);
        }
        _canvas.Children.Add(_say);
        Content = _canvas;

        Pose(CatPose.Startled);
        _tail.Source = CatFine.Tail(skin, 0);
        PlaceSeat();

        _keyProc = KeyHook;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            // Never takes the keyboard, and isn't in Alt+Tab.
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);
            RealScreen.Overlay = hwnd;
            if (!listens) return;
            using var module = Process.GetCurrentProcess().MainModule!;
            _keyHook = SetWindowsHookEx(13, _keyProc, GetModuleHandle(module.ModuleName), 0);
        };
        Loaded += (_, _) => Arrive();
        _life.Tick += (_, _) => Live();
        _sayGoes.Tick += (_, _) => Hush();
        _flashGoes.Tick += (_, _) => { _flashGoes.Stop(); _flash = null; Write(); };
        Closed += (_, _) =>
        {
            RealScreen.Overlay = IntPtr.Zero;
            if (_keyHook != IntPtr.Zero) UnhookWindowsHookEx(_keyHook);
            _life.Stop();
            _sayGoes.Stop();
            _flashGoes.Stop();
            Still();
        };
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Wide) / 2;
        Top = area.Top;
        Show(HandsFreeMood.Ready, "Hi!");
    }

    /// <summary>The cat's own two colours for its voice bars and glow, light enough to show on the dark seat.</summary>
    static (Color Warm, Color Cool) Voice(CatSkin skin)
    {
        static Color Bright(Color c)
        {
            double light = (0.3 * c.R + 0.59 * c.G + 0.11 * c.B) / 255;
            if (light >= 0.55) return c;
            double t = (0.55 - light) / (1 - light);
            return Color.FromRgb((byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));
        }
        return (Bright(skin.Palette['p']), Bright(skin.Palette['e']));
    }

    /// <summary>The cat, its seat and its thought on screen (DIPs): notes and the chat go under it.</summary>
    public Rect Area
    {
        get
        {
            double wide = Math.Max(_want, Saying != null ? _say.ActualWidth : 0), bottom = _signTop + SignHeight;
            if (Saying != null) bottom = Canvas.GetTop(_say) + _say.ActualHeight;
            return new Rect(Left + (Wide - wide) / 2, Top, Math.Max(1, wide), bottom);
        }
    }

    // ---- What it shows ----

    /// <summary>Its mood, the words on the sign, and how loud the person is (while it listens).</summary>
    public void Show(HandsFreeMood mood, string words, double level = 0)
    {
        if (_leaving) return;
        if (mood != Mood)
        {
            _beat = 0;
            // Someone's talking, or there's something new to do: what it said last is in the way.
            if (mood is HandsFreeMood.Hearing or HandsFreeMood.Working or HandsFreeMood.Thinking) _flash = null;
            if (mood == HandsFreeMood.Hearing) Hush();
            // It perks up: a little swing when you start, or when it starts on something.
            if (_landed && mood is HandsFreeMood.Hearing or HandsFreeMood.Working) Push(mood == HandsFreeMood.Hearing ? 7 : -11);
            Sweep(mood is HandsFreeMood.Working or HandsFreeMood.Thinking);
        }
        Mood = mood;
        _wave.Mode = mood switch
        {
            HandsFreeMood.Listening or HandsFreeMood.Hearing => Waveform.Modes.Listening,
            HandsFreeMood.Thinking or HandsFreeMood.Working or HandsFreeMood.Talking => Waveform.Modes.Thinking,
            _ => Waveform.Modes.Still,
        };
        _wave.Level = level;
        double glow = mood == HandsFreeMood.Hearing ? 0.3 + 0.7 * Math.Min(1, level * 1.6) : mood == HandsFreeMood.Listening ? 0.16 + 0.5 * level : 0;
        _glow.BeginAnimation(OpacityProperty, new DoubleAnimation(glow, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 130 : 0)));
        _label = words;
        Write();
        Live();
    }

    /// <summary>What it just did ("Opening YouTube"), on the seat for a moment: nothing pops up for it.</summary>
    public void Flash(string words)
    {
        if (_leaving || string.IsNullOrWhiteSpace(words)) return;
        _flash = words.TrimEnd('.', '…', ' ');
        _flashGoes.Stop();
        _flashGoes.Interval = TimeSpan.FromSeconds(1.9);
        _flashGoes.Start();
        React(CatPose.Happy, 1300);
        Write();
    }

    void Write()
    {
        // Your own words and what it's doing always come first.
        var words = Fit(_flash != null && Mood is HandsFreeMood.Ready or HandsFreeMood.Listening or HandsFreeMood.Talking ? _flash ?? _label : _label);
        if (_words.Text == words) return;
        // Words you're saying just grow; a change of subject fades over.
        bool more = Mood == HandsFreeMood.Hearing && _words.Text.Length > 3 && words.Length > 3;
        _words.Text = words;
        if (!more && SystemParameters.ClientAreaAnimation) _words.BeginAnimation(OpacityProperty, new DoubleAnimation(0.15, 1, TimeSpan.FromMilliseconds(170)));
        Measure();
    }

    void Measure()
    {
        // Its text just changed: the row doesn't know yet.
        _words.InvalidateMeasure();
        _row.InvalidateMeasure();
        _row.Measure(new Size(double.PositiveInfinity, SignHeight));
        _want = Math.Ceiling(_row.DesiredSize.Width + 10 + 22 + 5 + 3);
        if (_landed) Move();
    }

    void Sweep(bool on)
    {
        _sign.BorderBrush = on ? _sweep : _edge;
        if (!on || !SystemParameters.ClientAreaAnimation) { _sweepTurn.BeginAnimation(RotateTransform.AngleProperty, null); return; }
        var turn = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.9)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(turn, 30);
        _sweepTurn.BeginAnimation(RotateTransform.AngleProperty, turn);
    }

    /// <summary>The newest words are the ones to see: a long sentence loses its start, not its end.</summary>
    internal static string Fit(string words, int most = 44)
    {
        words = words.Replace('\n', ' ').Trim();
        if (words.Length <= most) return words;
        int from = words.IndexOf(' ', words.Length - most);
        return "…" + words[(from < 0 || from > words.Length - 8 ? words.Length - most : from + 1)..];
    }

    /// <summary>A short answer as a thought; it goes by itself once there's been time to read it.</summary>
    public void Say(string text, bool? good = null)
    {
        if (_leaving || string.IsNullOrWhiteSpace(text)) return;
        bool fresh = _say.Visibility != Visibility.Visible;
        _sayText.Text = text.Trim();
        _say.Visibility = Visibility.Visible;
        if (fresh)
        {
            for (int i = 0; i < 3; i++)
            {
                _puffs[i].Visibility = Visibility.Visible;
                Thought.Rise(_puffs[i], i);
            }
            if (SystemParameters.ClientAreaAnimation)
            {
                var grow = new ScaleTransform(1, 1);
                _say.RenderTransformOrigin = new Point(0.42, 0);
                _say.RenderTransform = grow;
                foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) grow.BeginAnimation(side, Thought.After(0.12, 1, 170, 330, new BackEase { Amplitude = 0.32, EasingMode = EasingMode.EaseOut }));
                _say.BeginAnimation(OpacityProperty, Thought.After(0, 1, 170, 120, null));
            }
        }
        if (good is { } went) React(went ? CatPose.Happy : CatPose.Grumpy, 1500);
        _sayGoes.Stop();
        _sayGoes.Interval = TimeSpan.FromSeconds(Math.Clamp(text.Length / 14.0 + 2.5, 4, 14));
        _sayGoes.Start();
    }

    /// <summary>The thought goes.</summary>
    public void Hush()
    {
        _sayGoes.Stop();
        if (_say.Visibility == Visibility.Visible) foreach (var puff in _puffs) puff.Visibility = Visibility.Collapsed;
        _say.Visibility = Visibility.Collapsed;
        _sayText.Text = "";
    }

    void React(CatPose pose, int ms)
    {
        _posedUntil = _clock.ElapsedMilliseconds + ms;
        Pose(pose);
        Push(pose == CatPose.Happy ? 13 : 5);
    }

    // ---- Alive ----

    void Pose(CatPose pose, CatFine.Ear ear = CatFine.Ear.None)
    {
        var frame = CatFine.Cat(_skin, pose, ear);
        if (_cat.Source != frame) _cat.Source = frame;
    }

    /// <summary>Everything small that says it's awake: breathing, blinking, an ear, its tail, its paws going while it works, its eyes on your mouse.</summary>
    void Live()
    {
        if (!SystemParameters.ClientAreaAnimation) { if (_landed && !_leaving) Pose(Face(false)); return; }
        long now = _clock.ElapsedMilliseconds;
        _beat++;
        // Its tail: lazy while it waits, quick while it's busy.
        _tailAt += Mood switch { HandsFreeMood.Working => 1.1, HandsFreeMood.Hearing => 0.75, HandsFreeMood.Paused => 0.2, _ => 0.42 };
        var tail = CatFine.Tail(_skin, (int)_tailAt % CatFine.TailFrames);
        if (_tail.Source != tail) _tail.Source = tail;
        bool works = Mood == HandsFreeMood.Working && _landed;
        _leftTap.Y = works && _beat / 2 % 2 == 0 ? -2 * _c : 0;
        _rightTap.Y = works && _beat / 2 % 2 == 1 ? -2 * _c : 0;
        _breath.Y = now < _posedUntil && _landed ? (_beat / 2 % 2 == 0 ? -_c : 0) : _beat / 8 % 2 == 0 ? 0 : _c;
        if (!_landed || _leaving) return;
        if (now > _nextBlink)
        {
            _blinkUntil = now + 150;
            _nextBlink = now + 2600 + Random.Shared.Next(2800);
        }
        if (now > _nextTwitch)
        {
            _twitch = Random.Shared.Next(2) == 0 ? CatFine.Ear.Left : CatFine.Ear.Right;
            _twitchUntil = now + 130;
            _nextTwitch = now + (Mood == HandsFreeMood.Hearing ? 900 : 3500) + Random.Shared.Next(3500);
        }
        if (now >= _posedUntil) Pose(Face(now < _blinkUntil), now < _twitchUntil ? _twitch : CatFine.Ear.None);
    }

    CatPose Face(bool blink)
    {
        switch (Mood)
        {
            case HandsFreeMood.Hearing: return CatPose.Listen;
            case HandsFreeMood.Thinking: return _beat / 7 % 2 == 0 ? CatPose.LookLeft : CatPose.LookRight;
            case HandsFreeMood.Working: return blink ? CatPose.Blink : _beat / 2 % 2 == 0 ? CatPose.TapLeft : CatPose.TapRight;
            case HandsFreeMood.Talking: return _beat % 3 != 0 ? CatPose.Talk : CatPose.Idle;
            case HandsFreeMood.Paused: return CatPose.Blink;
        }
        if (blink) return CatPose.Blink;
        // Waiting: it watches where your mouse is.
        if (!NativeMethods.GetCursorPos(out var mouse)) return CatPose.Idle;
        double away = mouse.X / NativeMethods.SystemScale - (Left + Wide / 2);
        return away < -220 ? CatPose.LookLeft : away > 220 ? CatPose.LookRight : CatPose.Idle;
    }

    // ---- Coming down, swinging, being pulled up ----

    void Arrive()
    {
        _life.Start();
        if (!SystemParameters.ClientAreaAnimation)
        {
            _y = 1;
            Land();
            (_w, _vw) = (_want, 0);
            Place();
            return;
        }
        _y = 0;
        Place();
        Move();
    }

    void Land()
    {
        if (_landed) return;
        _landed = true;
        _posedUntil = 0;
        Measure();
        React(CatPose.Happy, 900);
    }

    /// <summary>A nudge to the swing, in degrees a second.</summary>
    void Push(double speed)
    {
        if (!SystemParameters.ClientAreaAnimation || _leaving) return;
        _va += speed * (_va < 0 ? -1 : 1);
        Move();
    }

    /// <summary>It's pulled up over the edge, then this closes.</summary>
    public void Leave(Action? gone = null)
    {
        if (_leaving) return;
        _leaving = true;
        _gone = gone;
        Hush();
        Pose(CatPose.Purr);
        if (!SystemParameters.ClientAreaAnimation || !IsVisible)
        {
            Close();
            _gone?.Invoke();
            return;
        }
        _leaveFrom = _y;
        _want = SignHeight;
        _clock.Restart();
        Move();
    }

    void Move()
    {
        if (_moving || !SystemParameters.ClientAreaAnimation)
        {
            if (!SystemParameters.ClientAreaAnimation) { _w = _want; PlaceSeat(); }
            return;
        }
        _moving = true;
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += Step;
    }

    void Still()
    {
        if (!_moving) return;
        _moving = false;
        CompositionTarget.Rendering -= Step;
    }

    void Step(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last) return;
        double dt = _last == TimeSpan.Zero ? 1 / 60.0 : Math.Clamp((now - _last).TotalSeconds, 0, 0.05);
        _last = now;
        if (_leaving)
        {
            // The seat rolls up, a small dip, then up and away.
            double t = _clock.Elapsed.TotalSeconds / 0.42;
            _y = _leaveFrom + (t < 0.35 ? 0.06 * Math.Sin(t / 0.35 * Math.PI) : -Math.Pow((t - 0.35) / 0.65, 2) * 1.05);
            _angle *= 0.8;
            _leanAngle *= 0.8;
            _w += (_want - _w) * Math.Min(1, dt * 16);
            Place();
            if (t < 1) return;
            Still();
            Close();
            _gone?.Invoke();
            return;
        }
        if (!Tick(dt)) Still();
        Place();
    }

    /// <summary>One frame of the ride down, the swing and the seat's width. False once everything hangs still.</summary>
    internal bool Tick(double dt)
    {
        for (double left = dt; left > 0; left -= 1 / 480.0)
        {
            double h = Math.Min(left, 1 / 480.0);
            // Down on its cords, which give a little and bring it back.
            _vy += (-190 * (_y - 1) - 16 * _vy) * h;
            _y += _vy * h;
            if (!_landed && _y >= 1)
            {
                Land();
                _va += 14;
            }
            double was = _va;
            _va += (-34 * _angle - 2.6 * _va) * h;
            _angle += _va * h;
            // The cat leans against the swing, a moment behind it.
            _vl += (-90 * _leanAngle - 7 * _vl) * h - (_va - was) * 0.8;
            _leanAngle += _vl * h;
            _vw += (-260 * (_w - _want) - 26 * _vw) * h;
            _w += _vw * h;
        }
        bool still = Math.Abs(_y - 1) < 0.002 && Math.Abs(_vy) < 0.02 && Math.Abs(_angle) < 0.05 && Math.Abs(_va) < 0.4 && Math.Abs(_leanAngle) < 0.05 && Math.Abs(_vl) < 0.4
            && Math.Abs(_w - _want) < 0.3 && Math.Abs(_vw) < 3;
        // Exactly straight at rest: its pixels are sharp again.
        if (still) (_y, _vy, _angle, _va, _leanAngle, _vl, _w, _vw) = (1, 0, 0, 0, 0, 0, _want, 0);
        return !still;
    }

    /// <summary>For tests: how far down it is, and how far it swings.</summary>
    internal (double Down, double Angle, double Lean) Now => (_y, _angle, _leanAngle);

    void Place()
    {
        double tall = _signTop + SignHeight + CatFine.TailHeight * _c + 14;
        _drop.Y = (_y - 1) * (_y > 1 ? 70 : tall);
        _swing.Angle = _angle;
        _lean.Angle = _leanAngle;
        PlaceSeat();
    }

    /// <summary>The seat at its width now, with a cord at each end.</summary>
    void PlaceSeat()
    {
        double wide = Math.Max(SignHeight, _w), left = (Wide - wide) / 2;
        _sign.Width = wide;
        Canvas.SetLeft(_sign, left);
        _glow.Width = wide + 56;
        Canvas.SetLeft(_glow, left - 28);
        _row.Opacity = Math.Clamp((wide - 62) / 50, 0, 1);
        // Never narrower than the cat: the cords pass it by, they don't go through it.
        double reach = Math.Max(CatFine.Width * _c / 2 + 9, wide / 2 - SignHeight / 2 + 2);
        for (int i = 0; i < 2; i++)
        {
            double x = Wide / 2 + (i == 0 ? -reach : reach);
            Canvas.SetLeft(_cords[i], x - 0.8);
            Canvas.SetLeft(_rings[i], x - 3);
            _cords[i].Opacity = _rings[i].Opacity = Math.Clamp((wide / 2 - reach + 14) / 10, 0.0, 1);
        }
    }

    // ---- Esc twice ----

    /// <summary>Two presses of Esc within half a second (a held key is one press).</summary>
    internal bool Esc(long at)
    {
        bool twice = at - _lastEsc is > 0 and < 500;
        _lastEsc = twice ? long.MinValue / 2 : at;
        return twice;
    }

    bool _escDown;

    IntPtr KeyHook(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && Marshal.ReadInt32(data) == 0x1B)
        {
            bool down = message.ToInt32() is 0x0100 or 0x0104, injected = (Marshal.ReadInt32(data, 8) & 0x10) != 0;
            // The person's own key, not one the cat presses in an app.
            if (!injected && down && !_escDown && Esc(Environment.TickCount64)) Dispatcher.BeginInvoke(() => StopPressed?.Invoke());
            if (!injected) _escDown = down;
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    /// <summary>Dev aid: hanging still with this mood, words and answer, for a picture of it.</summary>
    public FrameworkElement Preview(HandsFreeMood mood, string words, string? say, CatPose pose, double level = 0.6, int tail = 2)
    {
        (_y, _angle, _leanAngle) = (1, 0, 0);
        _landed = true;
        Show(mood, words, level);
        _wave.Snap();
        Pose(pose);
        _w = _want;
        Place();
        _tail.Source = CatFine.Tail(_skin, tail);
        if (say != null)
        {
            _sayText.Text = say;
            _say.Visibility = Visibility.Visible;
            foreach (var puff in _puffs) puff.Visibility = Visibility.Visible;
        }
        foreach (var part in new UIElement[] { _glow, _words }) part.BeginAnimation(OpacityProperty, null);
        _words.Opacity = 1;
        _glow.Opacity = mood == HandsFreeMood.Hearing ? 0.8 : mood == HandsFreeMood.Listening ? 0.3 : 0;
        Content = null;
        _canvas.Width = Wide;
        _canvas.Height = say == null ? 145 : 205;
        _canvas.ClipToBounds = true;
        return _canvas;
    }

    delegate IntPtr KeyProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int kind, KeyProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
}
