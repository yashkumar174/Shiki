using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Shiki.Core;
using Shiki.Shell;
using Shiki.UI.Dashboard;
using IOPath = System.IO.Path;

namespace Shiki.UI;

/// <summary>A small card beside the cat: one job's progress and result, or a note that needs you.</summary>
public sealed class ToastWindow : Window
{
    public const double CardWidth = 316, Pad = 14;

    readonly Job? _job;
    readonly DashKit _k = new(DashPalette.Now);
    readonly Color _accent;
    readonly TextBlock _title, _status, _tileGlyph;
    readonly Border _tile;
    readonly Grid _track = new() { Height = 3, ClipToBounds = true, Margin = new Thickness(0, 9, 0, 0) };
    readonly Rectangle _bar = new() { HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 1.5, RadiusY = 1.5, Width = 0 };
    readonly Rectangle _shimmer = new() { HorizontalAlignment = HorizontalAlignment.Left, RadiusX = 1.5, RadiusY = 1.5, Width = 72, Opacity = 0 };
    readonly TranslateTransform _shimmerMove = new();
    // Wraps rather than clipping when a job offers more buttons than fit on one line.
    readonly WrapPanel _buttons = new() { Margin = new Thickness(0, 9, 0, -6), Visibility = Visibility.Collapsed };
    readonly Border _close;
    readonly DispatcherTimer _autoClose = new();
    readonly Thought _thought;
    bool _closing, _shimmering;

    /// <summary>Says something and asks nothing: makes way for the next note.</summary>
    public bool Plain => _job == null && _buttons.Children.Count == 0;
    /// <summary>A job still going: its card stays, since the result comes in it.</summary>
    public bool Working => _job is { State: < JobState.Done };
    public bool GoingAway => _closing;
    public string Heading => _title.Text;

    /// <summary>A finished job that still needs you: it failed, there's a link to use, or the answer is in the note itself.</summary>
    public static bool Matters(JobState state, bool link, bool files, bool note) => state == JobState.Failed || state == JobState.Done && (link || note && !files);
    /// <summary>The card itself (for a picture of it).</summary>
    public Border Card { get; }

    public ToastWindow(Job job) : this(job.Title, "Queued", job.Action.Kind, Theme.KindGlyph(job.Action.Kind), showProgress: true)
    {
        _job = job;
        AddButton("Cancel", () => job.Cancel.Cancel(), primary: false);
        job.Changed += _ => Dispatcher.BeginInvoke(Refresh);
        Refresh();
    }

    /// <summary>A plain message with no job behind it.</summary>
    public static ToastWindow Message(string title, string message)
    {
        var toast = new ToastWindow(title, message, FileKind.Unknown, null, showProgress: false);
        toast.StartAutoClose(TimeSpan.FromSeconds(5));
        return toast;
    }

    /// <summary>A few words for a moment ("Copied").</summary>
    public static ToastWindow Brief(string words)
    {
        var toast = new ToastWindow(words, "", FileKind.Unknown, null, showProgress: false);
        toast.Width = double.NaN;
        toast.SizeToContent = SizeToContent.WidthAndHeight;
        toast.MaxWidth = CardWidth + Pad * 2;
        toast.StartAutoClose(TimeSpan.FromSeconds(1.8));
        return toast;
    }

    /// <summary>A message with its own buttons, and optionally a colour in front.</summary>
    public static ToastWindow Message(string title, string message, Color? swatch, params (string Label, Action Click)[] buttons)
    {
        var toast = new ToastWindow(title, message, FileKind.Unknown, swatch == null ? null : "", showProgress: false);
        if (swatch is { } colour) toast._tile.Background = Theme.Brush(colour);
        for (int i = 0; i < buttons.Length; i++)
        {
            var (label, click) = buttons[i];
            toast.AddButton(label, click, primary: i == 0);
        }
        toast.StartAutoClose(TimeSpan.FromSeconds(8));
        return toast;
    }

    /// <summary>Stays up this long instead (a reminder you might not be looking at).</summary>
    public void KeepFor(TimeSpan time) => StartAutoClose(time);

    /// <summary>Changes the status line, e.g. to confirm a button did its job.</summary>
    public void SetMessage(string message)
    {
        _status.Text = message;
        _status.Visibility = message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    ToastWindow(string title, string message, FileKind kind, string? glyph, bool showProgress)
    {
        var p = _k.P;
        _accent = kind == FileKind.Unknown ? p.Accent : Theme.Accent(kind);
        Width = CardWidth + Pad * 2;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Left = -10000;
        Opacity = 0;
        UseLayoutRounding = true;

        _tileGlyph = _k.Icon(glyph ?? "", 14, _accent);
        _tile = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(0, 1, 11, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Background = DashKit.B(DashKit.A(_accent, 0x26)),
            Child = _tileGlyph,
            Visibility = glyph == null ? Visibility.Collapsed : Visibility.Visible,
        };

        _title = _k.Text(title, 13.5, p.Text, FontWeights.SemiBold);
        // A question is read in full; a file's name is cut short.
        _title.TextWrapping = showProgress ? TextWrapping.NoWrap : TextWrapping.Wrap;
        _title.Margin = new Thickness(0, 0, 18, 0);
        _status = _k.Text(message, 12.5, p.Muted, wrap: true);
        _status.Margin = new Thickness(0, 3, 0, 0);
        _status.MaxHeight = 88;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        SetMessage(message);

        _bar.Fill = DashKit.B(_accent);
        _shimmer.Fill = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            GradientStops = { new GradientStop(Theme.WithAlpha(_accent, 0), 0), new GradientStop(_accent, 0.5), new GradientStop(Theme.WithAlpha(_accent, 0), 1) },
        };
        _shimmer.RenderTransform = _shimmerMove;
        _track.Visibility = showProgress ? Visibility.Visible : Visibility.Collapsed;
        _track.Children.Add(new Rectangle { Fill = DashKit.B(p.Line), RadiusX = 1.5, RadiusY = 1.5 });
        _track.Children.Add(_bar);
        _track.Children.Add(_shimmer);

        var row = new DockPanel();
        DockPanel.SetDock(_tile, Dock.Left);
        row.Children.Add(_tile);
        row.Children.Add(new StackPanel { Children = { _title, _status, _track, _buttons } });

        _close = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -4, -6, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Opacity = 0,
            Child = _k.Icon("\uE711", 9.5, p.Muted),
        };
        _close.MouseEnter += (_, _) => _close.Background = DashKit.B(p.Hover);
        _close.MouseLeave += (_, _) => _close.Background = Brushes.Transparent;
        _close.MouseLeftButtonUp += (_, _) => CloseAnimated();

        Content = Card = new Border
        {
            Margin = new Thickness(Pad),
            Padding = new Thickness(16, 13, 16, 14),
            CornerRadius = new CornerRadius(20),
            Background = DashKit.B(p.Card),
            BorderBrush = DashKit.B(p.Line),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.45 },
            Child = new Grid { Children = { row, _close } },
        };
        SourceInitialized += (_, _) => MakeNonActivating();
        _thought = new Thought(this, Card, Pad);

        _autoClose.Tick += (_, _) => CloseAnimated();
        MouseEnter += (_, _) => { _autoClose.Stop(); FadeClose(1); };
        MouseLeave += (_, _) =>
        {
            FadeClose(0);
            if (_job == null || _job.State >= JobState.Done) _autoClose.Start();
        };
    }

    void Refresh()
    {
        if (_job == null || _closing) return;
        switch (_job.State)
        {
            case JobState.Queued:
                SetMessage("Queued");
                SetShimmer(true);
                break;
            case JobState.Running:
                bool known = _job.Progress > 0.001;
                SetMessage(known ? $"Converting, {_job.Progress:P0}" : "Converting");
                SetShimmer(!known);
                if (known) AnimateBar(_job.Progress);
                break;
            case JobState.Done:
                SetShimmer(false);
                _track.Visibility = Visibility.Collapsed;
                _tileGlyph.Text = "\uE73E";
                SetMessage(_job.Note ?? DoneText(_job.Outputs));
                ClearButtons();
                if (_job.Link is { } link) AddButton("Open link", () => Launch(link, null), primary: true);
                if (_job.Outputs.Count > 0)
                {
                    var outputs = _job.Outputs;
                    AddButton(outputs.Count == 1 ? "Open" : "Open folder", () => Open(outputs), primary: true);
                    AddButton("Copy", () => CopyOutputs(outputs), primary: false);
                    if (outputs.Count == 1) AddButton("Folder", () => ShowInFolder(outputs[0]), primary: false);
                }
                StartAutoClose(TimeSpan.FromSeconds(7));
                break;
            case JobState.Failed:
                SetShimmer(false);
                _tile.Background = DashKit.B(DashKit.A(_k.P.Danger, 0x26));
                _tileGlyph.Foreground = DashKit.B(_k.P.Danger);
                _tileGlyph.Text = "\uE7BA";
                SetMessage(_job.Error ?? "The conversion stopped unexpectedly.");
                _track.Visibility = Visibility.Collapsed;
                ClearButtons();
                AddButton("Open log", () => Launch("explorer.exe", $"\"{Log.DataDir}\""), primary: false);
                StartAutoClose(TimeSpan.FromSeconds(14));
                break;
            case JobState.Canceled:
                SetShimmer(false);
                SetMessage("Canceled");
                _track.Visibility = Visibility.Collapsed;
                ClearButtons();
                StartAutoClose(TimeSpan.FromSeconds(2));
                break;
        }
    }

    void AnimateBar(double fraction)
    {
        double full = _track.ActualWidth > 0 ? _track.ActualWidth : CardWidth - 68;
        _bar.BeginAnimation(WidthProperty, new DoubleAnimation(full * fraction, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    /// <summary>A light that sweeps the track while we can't tell how far along we are.</summary>
    void SetShimmer(bool on)
    {
        if (on == _shimmering) return;
        _shimmering = on;
        _shimmer.Opacity = on ? 1 : 0;
        if (on)
            _shimmerMove.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(-80, CardWidth - 60, TimeSpan.FromSeconds(1.2)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
        else
            _shimmerMove.BeginAnimation(TranslateTransform.XProperty, null);
    }

    static string DoneText(IReadOnlyList<string> outputs)
    {
        if (outputs.Count == 0) return "Done";
        long bytes = outputs.Sum(f => File.Exists(f) ? new FileInfo(f).Length : 0);
        return outputs.Count == 1
            ? $"Saved as {IOPath.GetFileName(outputs[0])} ({FormatSize(bytes)})"
            : $"Saved {outputs.Count} files ({FormatSize(bytes)})";
    }

    static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:0.0} MB",
        _ => $"{bytes / 1024.0 / 1024 / 1024:0.00} GB",
    };

    void ClearButtons()
    {
        _buttons.Children.Clear();
        _buttons.Visibility = Visibility.Collapsed;
    }

    Border AddButton(string text, Action onClick, bool primary)
    {
        var button = _k.Button(text, onClick, primary ? DashKit.Pill.Accent : DashKit.Pill.Quiet, size: 12);
        button.Padding = new Thickness(11, 4, 11, 5);
        button.Margin = new Thickness(0, 0, 6, 6);
        button.Tag = text;
        _buttons.Children.Add(button);
        _buttons.Visibility = Visibility.Visible;
        return button;
    }

    void FadeClose(double to) => _close.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(120)));

    static void ShowInFolder(string path) => Launch("explorer.exe", $"/select,\"{path}\"");

    /// <summary>Puts the results on the clipboard and says so.</summary>
    void CopyOutputs(IReadOnlyList<string> outputs)
    {
        try
        {
            ClipboardTools.CopyFiles(outputs);
            SetMessage("Copied, paste it anywhere");
            StartAutoClose(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            Log.Error("Could not copy the results", ex);
            SetMessage("Another app is holding the clipboard. Try again.");
        }
    }

    static void Open(IReadOnlyList<string> outputs)
    {
        if (outputs.Count == 1) Launch(outputs[0], null);
        else Launch("explorer.exe", $"\"{IOPath.GetDirectoryName(outputs[0])}\"");
    }

    static void Launch(string file, string? args)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, args ?? "") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error($"Could not open {file}", ex);
        }
    }

    void StartAutoClose(TimeSpan after)
    {
        _autoClose.Stop();
        _autoClose.Interval = after;
        if (!IsMouseOver) _autoClose.Start();
    }

    public void CloseAnimated()
    {
        if (_closing) return;
        _closing = true;
        _autoClose.Stop();
        _thought.Fold(Close);
    }

    /// <summary>Puts it beside the cat, and out it comes.</summary>
    internal void ShowByCat()
    {
        Show();
        BesideCat.Add(this, Pad, rank: 2, _thought);
    }

    void MakeNonActivating()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE,
            new IntPtr(style | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE));
    }
}

/// <summary>What a note is for.</summary>
public enum Note
{
    /// <summary>A question, a problem, a reminder, an answer: it shows.</summary>
    NeedsYou,
    /// <summary>Something went as it should: the cat is happy, and that's all (unless every note is wanted).</summary>
    Finished,
}

/// <summary>Shows the notes beside the cat, a few at most: a plain one makes way as soon as another comes.</summary>
public static class ToastHost
{
    const int Most = 3;
    static readonly List<ToastWindow> Open = [];

    /// <summary>Show what's finished too, not just what needs the person (Settings).</summary>
    public static bool Everything { get; set; }
    /// <summary>A note that wasn't shown (its title): the cat reacts instead.</summary>
    public static event Action<string>? KeptQuiet;

    public static void Show(ToastWindow toast, Note note = Note.NeedsYou)
    {
        if (note == Note.Finished && !Everything)
        {
            var title = toast.Heading;
            toast.Close();
            KeptQuiet?.Invoke(title);
            return;
        }
        foreach (var old in Leaving(Open.Where(t => !t.GoingAway).Select(t => (t.Plain, t.Working)).ToList()).Select(i => Open.Where(t => !t.GoingAway).ElementAt(i)).ToList()) old.CloseAnimated();
        Open.Add(toast);
        toast.Closed += (_, _) => Open.Remove(toast);
        toast.ShowByCat();
    }

    /// <summary>Which of the open notes (oldest first) make way for a new one: the plain ones, and the oldest finished ones over the limit.</summary>
    public static IReadOnlyList<int> Leaving(IReadOnlyList<(bool Plain, bool Working)> open)
    {
        var leaving = Enumerable.Range(0, open.Count).Where(i => open[i].Plain).ToList();
        int over = open.Count - leaving.Count - (Most - 1);
        for (int i = 0; i < open.Count && over > 0; i++)
            if (!open[i].Plain && !open[i].Working) { leaving.Add(i); over--; }
        return leaving;
    }
}
