using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Shiki.Core.Ai;
using Shiki.UI.Dashboard;

namespace Shiki.UI;

/// <summary>
/// While the agent works, beside the cat: one line on what it's doing, Stop, and its questions
/// with Yes and No. The agent can't see this pill (it's left out of screenshots), so it can't
/// answer for the person. When it uses the person's own mouse and keyboard, touching them pauses
/// it: the person can take over at any moment.
/// </summary>
public sealed class AgentPill : Window
{
    readonly DashKit _k = new(DashPalette.Now);
    readonly IAgentStatus _agent;
    readonly TextBlock _status;
    readonly StackPanel _question = new() { Visibility = Visibility.Collapsed };
    readonly TextBlock _questionText, _questionHint;
    readonly WrapPanel _yesNo = new() { Margin = new Thickness(0, 10, 0, 0) }, _carryOn = new() { Margin = new Thickness(0, 10, 0, 0) };
    readonly StackPanel _pausedPanel = new() { Visibility = Visibility.Collapsed };
    TaskCompletionSource<bool>? _answer;
    AgentQuestion? _asked;
    IntPtr _mouseHook, _keyHook;
    readonly HookProc _mouseProc, _keyProc;
    readonly Thought _thought;
    bool _paused;

    /// <summary>Stop was pressed.</summary>
    public event Action? StopPressed;
    /// <summary>The person clicked or typed themselves: the agent waits (Continue picks up again).</summary>
    public event Action? Paused;
    public event Action? Resumed;

    /// <param name="sharesMouse">It works with the person's mouse and keyboard (not in a browser tab of its own): using them pauses it.</param>
    public AgentPill(IAgentStatus agent, bool sharesMouse)
    {
        _agent = agent;
        var p = _k.P;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 316 + 24;

        _status = _k.Text(agent.Status, 13.5, p.Text, FontWeights.SemiBold);
        _status.VerticalAlignment = VerticalAlignment.Center;
        _questionText = _k.Text("", 13.5, p.Text, FontWeights.SemiBold, wrap: true);
        _questionHint = _k.Text("I'll carry on by myself when you're done.", 12.5, p.Muted, wrap: true);
        _questionHint.Margin = new Thickness(0, 3, 0, 0);
        _question.Children.Add(_questionText);
        _question.Children.Add(_questionHint);
        var yes = _k.Button("Yes, go ahead", () => Answer(true), DashKit.Pill.Accent, size: 12);
        yes.Margin = new Thickness(0, 0, 8, 0);
        _yesNo.Children.Add(yes);
        var no = _k.Button("No", () => Answer(false), DashKit.Pill.Quiet, size: 12);
        _yesNo.Children.Add(no);
        _question.Children.Add(_yesNo);
        var now = _k.Button("Carry on now", () => Answer(true), DashKit.Pill.Quiet, size: 12);
        _carryOn.Children.Add(now);
        _question.Children.Add(_carryOn);

        _pausedPanel.Children.Add(_k.Text("Paused while you use the PC", 13.5, p.Text, FontWeights.SemiBold, wrap: true));
        var pausedButtons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var resume = _k.Button("Continue", Resume, DashKit.Pill.Accent, size: 12);
        pausedButtons.Children.Add(resume);
        _pausedPanel.Children.Add(pausedButtons);

        var stop = _k.Button("Stop", Stop, DashKit.Pill.Quiet, size: 12);
        stop.VerticalAlignment = VerticalAlignment.Top;
        stop.Margin = new Thickness(10, 0, 0, 0);
        // The same buttons as on the notes.
        foreach (var button in new[] { stop, yes, no, now, resume }) button.Padding = new Thickness(11, 4, 11, 5);
        var top = new DockPanel();
        DockPanel.SetDock(stop, Dock.Right);
        top.Children.Add(stop);
        top.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _status, _question, _pausedPanel } });
        Content = Card = new Border
        {
            Margin = new Thickness(12),
            Padding = new Thickness(16, 12, 13, 12),
            Background = DashKit.B(p.Card),
            BorderBrush = DashKit.B(p.Line),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Child = top,
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.45 },
        };

        _mouseProc = MouseHook;
        _keyProc = KeyHook;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);
            // Left out of every screenshot: the agent never sees (or clicks) this pill.
            SetWindowDisplayAffinity(hwnd, 0x11);
            if (!sharesMouse) return;
            using var module = Process.GetCurrentProcess().MainModule!;
            var handle = GetModuleHandle(module.ModuleName);
            _mouseHook = SetWindowsHookEx(14, _mouseProc, handle, 0);
            _keyHook = SetWindowsHookEx(13, _keyProc, handle, 0);
        };
        _thought = new Thought(this, Card, 12);
        BesideCat.Add(this, 12, rank: 1, _thought);
        Closed += (_, _) =>
        {
            if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook);
            if (_keyHook != IntPtr.Zero) UnhookWindowsHookEx(_keyHook);
            _answer?.TrySetResult(false);
        };
        agent.Changed += () => _status.Text = agent.Status;
    }

    /// <summary>Done: back into the cat, then it closes.</summary>
    public void Leave()
    {
        _answer?.TrySetResult(false);
        _thought.Fold(Close);
    }

    /// <summary>
    /// The cat's label says what it's doing (hands-free): this card is only there when it needs
    /// something, a question answered or a word that it's paused.
    /// </summary>
    public bool Folded
    {
        get => _folded;
        set { _folded = value; Fold(); }
    }

    bool _folded;

    void Fold() => Card.Visibility = _folded && !Asking && !_paused ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Paused because the person is using the PC.</summary>
    public bool IsPaused => _paused;

    /// <summary>The card itself (for a picture of it).</summary>
    public Border Card { get; }

    /// <summary>What it's waiting for an answer to, if it is.</summary>
    public AgentQuestion? Waiting => _answer == null ? null : _asked;

    /// <summary>Shows the agent's question; the answer comes from the buttons, from words (<see cref="Answer"/>), or from the agent seeing it's done.</summary>
    public Task<bool> Ask(AgentQuestion question)
    {
        _answer?.TrySetResult(false);
        var answer = _answer = new TaskCompletionSource<bool>();
        _asked = question;
        var words = question.Question.Trim();
        // A hand-over reads as a line of its own: "Your turn: pick a seat".
        _questionText.Text = question.Handover && words.Length > 1 ? $"Your turn: {(char.IsUpper(words[1]) ? words : char.ToLowerInvariant(words[0]) + words[1..]).TrimEnd('.')}" : words;
        _questionHint.Visibility = _carryOn.Visibility = question.Handover ? Visibility.Visible : Visibility.Collapsed;
        _yesNo.Visibility = question.Handover ? Visibility.Collapsed : Visibility.Visible;
        _question.Visibility = Visibility.Visible;
        _status.Visibility = Visibility.Collapsed;
        Fold();
        if (question.Settled.CanBeCanceled) question.Settled.Register(() => Dispatcher.BeginInvoke(() => { if (_answer == answer) Answer(true); }));
        if (!question.Again) System.Media.SystemSounds.Asterisk.Play();
        return answer.Task;
    }

    /// <summary>Stop: whatever it was waiting for is off too.</summary>
    public void Stop()
    {
        StopPressed?.Invoke();
        Answer(false);
    }

    public void Answer(bool yes)
    {
        _question.Visibility = Visibility.Collapsed;
        if (!_paused) _status.Visibility = Visibility.Visible;
        _answer?.TrySetResult(yes);
        _answer = null;
        Fold();
    }

    bool Asking => _answer != null;

    void Pause()
    {
        if (_paused || Asking) return;
        _paused = true;
        _pausedPanel.Visibility = Visibility.Visible;
        _status.Visibility = Visibility.Collapsed;
        Fold();
        Paused?.Invoke();
    }

    void Resume()
    {
        if (!_paused) return;
        _paused = false;
        _pausedPanel.Visibility = Visibility.Collapsed;
        _status.Visibility = Visibility.Visible;
        Fold();
        Resumed?.Invoke();
    }

    bool OverPill(POINT p)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        return GetWindowRect(hwnd, out var r) && p.X >= r.Left && p.X <= r.Right && p.Y >= r.Top && p.Y <= r.Bottom;
    }

    // A real click, scroll or key (not the agent's own, which Windows marks as injected) means the
    // person is doing something themselves: the agent waits. Just moving the mouse doesn't count.
    IntPtr MouseHook(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && !Asking && !_paused && message.ToInt32() is 0x0201 or 0x0204 or 0x0207 or 0x020A)
        {
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(data);
            if ((info.flags & 0x01) == 0 && !OverPill(info.pt)) Dispatcher.BeginInvoke(Pause);
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    IntPtr KeyHook(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && !Asking && !_paused && message.ToInt32() is 0x0100 or 0x0104)
        {
            var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(data);
            if ((info.flags & 0x10) == 0) Dispatcher.BeginInvoke(Pause);
        }
        return CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }

    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
