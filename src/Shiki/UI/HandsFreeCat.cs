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
/// Hands-free: the cat drops down from the top edge of the screen and hangs there by its paws. Two
/// strings from its feet hold a small sign that says "Listening", your words as you say them, or
/// what it's doing, with a stop button. A short answer shows on a card under the sign. It never
/// takes the keyboard. Esc twice, the stop button or the shortcut again, and it climbs back up.
/// </summary>
public sealed class HandsFreeCat : Window
{
    const double Wide = 460, Tall = 330, SignHeight = 30, StringLength = 9, MostWords = 290, SayWidth = 340;

    readonly DashKit _k = new(DashPalette.Now);
    readonly CatSkin _skin;
    readonly double _cell;
    readonly Image _cat = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    readonly Canvas _canvas = new();
    readonly Canvas _hanging = new();
    readonly RotateTransform _swing = new(), _signSwing = new();
    readonly ScaleTransform _stretch = new(1, 1);
    readonly TranslateTransform _drop = new();
    readonly Border _sign, _stop, _say;
    readonly TextBlock _words, _sayText;
    readonly Waveform _wave;
    readonly Rectangle[] _strings = new Rectangle[2];
    readonly DispatcherTimer _life = new() { Interval = TimeSpan.FromMilliseconds(130) };
    readonly DispatcherTimer _sayGoes = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly KeyProc _keyProc;
    IntPtr _keyHook;
    long _lastEsc = long.MinValue / 2;
    CatPose? _pose;
    long _posedUntil, _nextBlink = 2500, _blinkUntil;
    int _beat;

    // The drop: 0 above the edge, 1 hanging; past 1 it stretches (its paws hold on). The swing is a pendulum.
    double _y, _vy, _angle, _va, _signAngle, _vs;
    TimeSpan _last;
    bool _moving, _leaving, _landed;
    double _leaveFrom;
    Action? _gone;

    public HandsFreeMood Mood { get; private set; } = HandsFreeMood.Ready;
    /// <summary>The words on the sign.</summary>
    public string Sign => _words.Text;
    /// <summary>The answer on the card, while it shows.</summary>
    public string? Saying => _say.Visibility == Visibility.Visible ? _sayText.Text : null;

    public event Action? StopPressed;
    /// <summary>The card was clicked: the person wants all of it.</summary>
    public event Action? SayPressed;

    /// <param name="listens">False in tests: no watching for Esc.</param>
    public HandsFreeCat(CatSkin skin, bool listens = true)
    {
        _skin = skin;
        var p = _k.P;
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
        // Whole screen pixels for each pixel of the cat, so it's crisp at any scaling.
        double scale = NativeMethods.SystemScale;
        _cell = Math.Max(2, Math.Round(2.6 * scale)) / scale;
        double catWide = CatSprites.Width * _cell, catTall = CatSprites.HangHeight * _cell;

        RenderOptions.SetBitmapScalingMode(_cat, BitmapScalingMode.NearestNeighbor);
        _cat.Width = catWide;
        _cat.Height = catTall;
        Canvas.SetLeft(_cat, (Wide - catWide) / 2);
        Pose(CatPose.Startled);

        // ---- The sign, on two strings from its feet ----
        _wave = new Waveform(DashKit.B(p.Accent), 13, 2.5, 2.5) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        _words = _k.Text("Listening", 12.5, p.Text, FontWeights.SemiBold);
        _words.VerticalAlignment = VerticalAlignment.Center;
        _words.MaxWidth = MostWords;
        _stop = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = DashKit.B(p.Text),
            Margin = new Thickness(9, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = "Stop hands-free (or press Esc twice)",
            Child = new Rectangle { Width = 7, Height = 7, RadiusX = 1.5, RadiusY = 1.5, Fill = DashKit.B(p.Card), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        _stop.MouseLeftButtonUp += (_, e) => { e.Handled = true; StopPressed?.Invoke(); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { _wave, _words, _stop } };
        _sign = new Border
        {
            Height = SignHeight,
            Padding = new Thickness(11, 0, 4, 0),
            CornerRadius = new CornerRadius(SignHeight / 2),
            Background = DashKit.B(p.Card),
            BorderBrush = DashKit.B(p.Line),
            BorderThickness = new Thickness(1),
            Child = row,
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = p.Dark ? 0.5 : 0.25 },
        };
        _sign.SizeChanged += (_, _) => Canvas.SetLeft(_sign, (Wide - _sign.ActualWidth) / 2);
        double signTop = catTall + StringLength - _cell;
        Canvas.SetTop(_sign, signTop);
        var signs = new Canvas { RenderTransform = _signSwing };
        _signSwing.CenterX = Wide / 2;
        _signSwing.CenterY = catTall;
        // The cat's own outline colour, one of its pixels thick, from under each foot.
        for (int i = 0; i < 2; i++)
        {
            _strings[i] = new Rectangle { Width = _cell, Height = StringLength, Fill = DashKit.B(_skin.Palette['k']), IsHitTestVisible = false };
            Canvas.SetLeft(_strings[i], (Wide - catWide) / 2 + _cell * (i == 0 ? 5 : 13));
            Canvas.SetTop(_strings[i], catTall - _cell);
            signs.Children.Add(_strings[i]);
        }
        signs.Children.Add(_sign);

        _hanging.Children.Add(signs);
        _hanging.Children.Add(_cat);
        _swing.CenterX = _stretch.CenterX = Wide / 2;
        _hanging.RenderTransform = new TransformGroup { Children = { _stretch, _swing, _drop } };
        _canvas.Children.Add(_hanging);

        // ---- Its answer, under the sign ----
        _sayText = _k.Text("", 13.5, p.Text, wrap: true);
        _sayText.MaxHeight = 96;
        _sayText.TextTrimming = TextTrimming.CharacterEllipsis;
        _say = new Border
        {
            MaxWidth = SayWidth,
            Padding = new Thickness(14, 9, 14, 10),
            CornerRadius = new CornerRadius(14),
            Background = DashKit.B(p.Card),
            BorderBrush = DashKit.B(p.Line),
            BorderThickness = new Thickness(1),
            Child = _sayText,
            Visibility = Visibility.Collapsed,
            Cursor = Cursors.Hand,
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = p.Dark ? 0.45 : 0.2 },
        };
        _say.SizeChanged += (_, _) => Canvas.SetLeft(_say, (Wide - _say.ActualWidth) / 2);
        _say.MouseLeftButtonUp += (_, e) => { e.Handled = true; Hush(); SayPressed?.Invoke(); };
        Canvas.SetTop(_say, signTop + SignHeight + 8);
        _canvas.Children.Add(_say);
        Content = _canvas;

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
        Closed += (_, _) =>
        {
            RealScreen.Overlay = IntPtr.Zero;
            if (_keyHook != IntPtr.Zero) UnhookWindowsHookEx(_keyHook);
            _life.Stop();
            _sayGoes.Stop();
            Still();
        };
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Wide) / 2;
        Top = area.Top;
        Show(HandsFreeMood.Ready, "Hi!");
    }

    /// <summary>The cat, its sign and its card on screen (DIPs): notes and the chat go under it.</summary>
    public Rect Area
    {
        get
        {
            double wide = Math.Max(_sign.ActualWidth, Saying != null ? _say.ActualWidth : 0);
            double bottom = Canvas.GetTop(_sign) + SignHeight;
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
            // Someone's talking: an old answer is in the way.
            if (mood == HandsFreeMood.Hearing) Hush();
            // It perks up: a little swing when you start, or when it starts on something.
            if (_landed && mood is HandsFreeMood.Hearing or HandsFreeMood.Working) Push(mood == HandsFreeMood.Hearing ? 10 : -16);
        }
        Mood = mood;
        _wave.Mode = mood switch
        {
            HandsFreeMood.Listening or HandsFreeMood.Hearing => Waveform.Modes.Listening,
            HandsFreeMood.Thinking or HandsFreeMood.Working or HandsFreeMood.Talking => Waveform.Modes.Thinking,
            _ => Waveform.Modes.Still,
        };
        _wave.Level = level;
        words = Fit(words);
        if (_words.Text != words) _words.Text = words;
        Live();
    }

    /// <summary>The newest words are the ones to see: a long sentence loses its start, not its end.</summary>
    internal static string Fit(string words, int most = 44)
    {
        words = words.Replace('\n', ' ').Trim();
        if (words.Length <= most) return words;
        int from = words.IndexOf(' ', words.Length - most);
        return "…" + words[(from < 0 || from > words.Length - 8 ? words.Length - most : from + 1)..];
    }

    /// <summary>A short answer on the card; it goes by itself once there's been time to read it.</summary>
    public void Say(string text, bool? good = null)
    {
        if (_leaving || string.IsNullOrWhiteSpace(text)) return;
        bool fresh = _say.Visibility != Visibility.Visible;
        _sayText.Text = text.Trim();
        _say.Visibility = Visibility.Visible;
        if (fresh && SystemParameters.ClientAreaAnimation)
        {
            // It unrolls from under the sign.
            var grow = new ScaleTransform(1, 0.4);
            _say.RenderTransformOrigin = new Point(0.5, 0);
            _say.RenderTransform = grow;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
            _say.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        }
        if (good is { } went) React(went ? CatPose.Happy : CatPose.Grumpy, 1500);
        _sayGoes.Stop();
        _sayGoes.Interval = TimeSpan.FromSeconds(Math.Clamp(text.Length / 14.0 + 2.5, 4, 14));
        _sayGoes.Start();
    }

    /// <summary>The card goes.</summary>
    public void Hush()
    {
        _sayGoes.Stop();
        _say.Visibility = Visibility.Collapsed;
        _sayText.Text = "";
    }

    void React(CatPose pose, int ms)
    {
        _posedUntil = _clock.ElapsedMilliseconds + ms;
        Pose(pose);
        Push(pose == CatPose.Happy ? 26 : 8);
    }

    // ---- Alive ----

    void Pose(CatPose pose)
    {
        if (_pose == pose) return;
        _pose = pose;
        _cat.Source = CatSprites.Hang(_skin, pose);
    }

    /// <summary>The face for the moment: wide eyes while it hears you, looking about while it thinks, paws going while it works.</summary>
    void Live()
    {
        long now = _clock.ElapsedMilliseconds;
        if (!_landed || _leaving || now < _posedUntil) return;
        _beat++;
        if (now > _nextBlink)
        {
            _blinkUntil = now + 150;
            _nextBlink = now + 2600 + Random.Shared.Next(2800);
        }
        bool motion = SystemParameters.ClientAreaAnimation;
        Pose(Mood switch
        {
            HandsFreeMood.Hearing => CatPose.Listen,
            HandsFreeMood.Thinking when motion => _beat / 6 % 2 == 0 ? CatPose.LookLeft : CatPose.LookRight,
            HandsFreeMood.Working when motion => _beat / 2 % 2 == 0 ? CatPose.TapLeft : CatPose.TapRight,
            HandsFreeMood.Talking when motion => _beat % 2 == 0 ? CatPose.Talk : CatPose.Idle,
            _ when now < _blinkUntil => CatPose.Blink,
            _ => CatPose.Idle,
        });
    }

    // ---- Dropping in, swinging, climbing out ----

    void Arrive()
    {
        _life.Start();
        if (!SystemParameters.ClientAreaAnimation)
        {
            _y = 1;
            Place();
            Land();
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
        React(CatPose.Happy, 900);
    }

    /// <summary>A nudge to the swing, in degrees a second.</summary>
    void Push(double speed)
    {
        if (!SystemParameters.ClientAreaAnimation || _leaving) return;
        _va += speed * (_va < 0 ? -1 : 1);
        Move();
    }

    /// <summary>It climbs back up over the edge, then this closes.</summary>
    public void Leave(Action? gone = null)
    {
        if (_leaving) return;
        _leaving = true;
        _gone = gone;
        Hush();
        Pose(CatPose.Blink);
        if (!SystemParameters.ClientAreaAnimation || !IsVisible)
        {
            Close();
            _gone?.Invoke();
            return;
        }
        _leaveFrom = _y;
        _clock.Restart();
        Move();
    }

    void Move()
    {
        if (_moving) return;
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
            // A small dip to gather itself, then up and over.
            double t = _clock.Elapsed.TotalSeconds / 0.34;
            _y = _leaveFrom + (t < 0.3 ? 0.07 * Math.Sin(t / 0.3 * Math.PI) : -Math.Pow((t - 0.3) / 0.7, 2) * 1.05);
            _angle *= 0.8;
            _signAngle *= 0.8;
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

    /// <summary>One frame of the drop and the swing. False once everything hangs still.</summary>
    internal bool Tick(double dt)
    {
        for (double left = dt; left > 0; left -= 1 / 480.0)
        {
            double h = Math.Min(left, 1 / 480.0);
            // It falls onto its paws and bounces a little.
            _vy += (-260 * (_y - 1) - 17 * _vy) * h;
            _y += _vy * h;
            if (!_landed && _y >= 1)
            {
                Land();
                _va += 34;
            }
            // The cat swings from the edge; the sign swings from the cat, a moment behind.
            double was = _va;
            _va += (-62 * _angle - 3.4 * _va) * h;
            _angle += _va * h;
            _vs += (-95 * _signAngle - 4.2 * _vs) * h - (_va - was) * 0.9;
            _signAngle += _vs * h;
        }
        bool still = Math.Abs(_y - 1) < 0.002 && Math.Abs(_vy) < 0.02 && Math.Abs(_angle) < 0.08 && Math.Abs(_va) < 0.6 && Math.Abs(_signAngle) < 0.08 && Math.Abs(_vs) < 0.6;
        // Exactly straight at rest: its pixels are sharp again.
        if (still) (_y, _vy, _angle, _va, _signAngle, _vs) = (1, 0, 0, 0, 0, 0);
        return !still;
    }

    /// <summary>For tests: how far down it is, and how far it swings.</summary>
    internal (double Down, double Angle, double SignAngle) Now => (_y, _angle, _signAngle);

    void Place()
    {
        double tall = Canvas.GetTop(_sign) + SignHeight + 20;
        _drop.Y = (Math.Min(_y, 1) - 1) * tall;
        // Past the end its paws hold on to the edge, and the cat stretches.
        _stretch.ScaleY = 1 + Math.Max(0, _y - 1) * 0.9;
        _stretch.ScaleX = 1 - Math.Max(0, _y - 1) * 0.35;
        _swing.Angle = _angle;
        _signSwing.Angle = _signAngle;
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
    public FrameworkElement Preview(HandsFreeMood mood, string words, string? say, CatPose pose, double level = 0.6)
    {
        (_y, _angle, _signAngle) = (1, 0, 0);
        Place();
        Show(mood, words, level);
        _wave.Snap();
        Pose(pose);
        if (say != null)
        {
            _sayText.Text = say;
            _say.Visibility = Visibility.Visible;
        }
        Content = null;
        _canvas.Width = Wide;
        _canvas.Height = say == null ? 120 : 210;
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
