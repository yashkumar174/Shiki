using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using Shiki.Core;

namespace Shiki.Shell;

/// <summary>
/// What the person was doing when they pressed the Shiki key: the window in front, text selected
/// in it, files selected in File Explorer, a message box, a web page. Read in a moment, before
/// Shiki's own bar takes the keyboard, so the bar can offer the right things first.
/// </summary>
public sealed record ScreenNow(
    IntPtr Window,
    string Title,
    string App,
    string? SelectedText,
    List<string>? Files,
    bool Dialog,
    string? DialogText,
    bool WebPage)
{
    /// <summary>Windows where Ctrl+C means something else (a terminal stops what's running), or copies a whole line.</summary>
    static readonly HashSet<string> NoCopyClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS", "mintty", "PuTTY", "VirtualConsoleClass",
    };
    static readonly HashSet<string> NoCopyApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal", "cmd", "powershell", "pwsh", "wt", "code", "devenv", "idea64", "pycharm64", "rider64", "studio64", "Shiki",
    };

    static readonly HashSet<string> Terminals = new(StringComparer.OrdinalIgnoreCase) { "WindowsTerminal", "wt", "cmd", "powershell", "pwsh", "conhost", "OpenConsole", "mintty", "wsl", "PuTTY" };

    /// <summary>A command window has the keyboard: what's typed there runs, with no card to say yes to.</summary>
    public static bool TerminalInFront()
    {
        var window = NativeMethods.GetForegroundWindow();
        return Terminals.Contains(AppOf(window)) || Class(window) is "ConsoleWindowClass" or "CASCADIA_HOSTING_WINDOW_CLASS";
    }

    public static async Task<ScreenNow> Read()
    {
        var window = NativeMethods.GetForegroundWindow();
        var title = Text(window);
        var cls = Class(window);
        var app = AppOf(window);
        bool dialog = cls == "#32770";

        // Files selected in File Explorer or on the desktop.
        List<string>? files = null;
        if (cls is "CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW")
        {
            try { files = ExplorerSelection.FromForeground(); } catch (Exception ex) { Log.Error("Reading Explorer's selection", ex); }
            if (files is { Count: 0 }) files = null;
        }

        // Text selected in the app: asked of the app itself first (no clipboard), then with a quick Ctrl+C.
        string? text = null;
        if (files == null && !dialog)
        {
            text = await Within(() => SelectedByAutomation(), 600);
            if (text == null && !NoCopyClasses.Contains(cls) && !NoCopyApps.Contains(app))
                text = await Selection.Read(window);
            if (text != null && text.Trim().Length < 2) text = null;
        }

        string? dialogText = dialog ? await Within(() => DialogWords(window), 600) : null;
        bool page = false;
        try { page = PageCapture.IsPage(window); } catch (Exception) { }
        return new ScreenNow(window, title, app, text, files, dialog, dialogText, page);
    }

    /// <summary>A short name for the app in front ("Chrome", "WhatsApp", "Word").</summary>
    public string AppName => NameOf(App);

    public static string NameOf(string process) => process.ToLowerInvariant() switch
    {
        "chrome" => "Chrome",
        "msedge" => "Edge",
        "firefox" => "Firefox",
        "brave" => "Brave",
        "winword" => "Word",
        "excel" => "Excel",
        "powerpnt" => "PowerPoint",
        "outlook" or "olk" => "Outlook",
        "whatsapp" or "whatsapp.root" => "WhatsApp",
        "explorer" => "File Explorer",
        "notepad" => "Notepad",
        "ms-teams" or "teams" => "Teams",
        "mspaint" => "Paint",
        "" => "the app",
        _ => process,
    };

    /// <summary>The selected text, from the app's own accessibility (Word, Notepad, most browsers), without touching the clipboard.</summary>
    static string? SelectedByAutomation()
    {
        var focused = AutomationElement.FocusedElement;
        if (focused == null) return null;
        if (!focused.TryGetCurrentPattern(TextPattern.Pattern, out var pattern)) return null;
        var ranges = ((TextPattern)pattern).GetSelection();
        var text = string.Concat(ranges.Select(r => r.GetText(Writer_Most)));
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    const int Writer_Most = Core.Ai.Writer.Most + 1;

    /// <summary>The words of a message box (its text lines, not its buttons).</summary>
    static string? DialogWords(IntPtr window)
    {
        var root = AutomationElement.FromHandle(window);
        var texts = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
        var words = new StringBuilder();
        foreach (AutomationElement t in texts)
        {
            var name = t.Current.Name;
            if (!string.IsNullOrWhiteSpace(name)) words.Append(name.Trim()).Append(' ');
            if (words.Length > 400) break;
        }
        return words.Length == 0 ? null : words.ToString().Trim();
    }

    /// <summary>Runs a slow accessibility call off the UI thread, giving up after a moment (some apps never answer).</summary>
    static async Task<string?> Within(Func<string?> read, int ms)
    {
        var work = Task.Run(() => { try { return read(); } catch (Exception) { return null; } });
        return await Task.WhenAny(work, Task.Delay(ms)) == work ? work.Result : null;
    }

    static string Text(IntPtr hwnd)
    {
        var sb = new StringBuilder(512);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    static string Class(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    static string AppOf(IntPtr hwnd)
    {
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception) { return ""; }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder name, int count);
}
