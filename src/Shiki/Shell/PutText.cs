using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using Shiki.Core;

namespace Shiki.Shell;

/// <summary>
/// Puts text where the keyboard is, all of it at once, and reads it back. Key by key at full speed,
/// some apps (Windows 11's Notepad) drop and repeat letters. So: straight into the text box where
/// the app has a Windows one, else pasted (what was copied before is put back), and only where
/// neither fits, typed, at a pace every app keeps up with.
/// </summary>
public static class PutText
{
    /// <summary>How it went in, and whether it reads right there (null: the app doesn't say what it holds).</summary>
    public sealed record Result(string How, bool? Right);

    // Long enough that it's words, not a key or a cell's number: worth putting in as a whole.
    const int Whole = 4;

    public static async Task<Result> Type(string text, CancellationToken ct)
    {
        text = text.Replace("\r\n", "\n");
        // New lines at the end are Enter being pressed ("search for this"), not part of the words.
        var words = text.TrimEnd('\n');
        int enters = text.Length - words.Length;
        var result = new Result("typed", null);
        if (words.Length > 0) result = await Put(words, ct);
        for (int i = 0; i < enters; i++)
        {
            await Task.Delay(30, ct);
            TypeText.PressEnter();
        }
        return result;
    }

    static async Task<Result> Put(string text, CancellationToken ct)
    {
        var box = FocusedBox();
        if (box != IntPtr.Zero && Replace(box, text)) return new Result("put in", Holds(Read(box), text));
        if (text.Length >= Whole && await Task.Run(TakesPaste, ct))
        {
            await TypeText.WaitForModifiersUp();
            var before = await Task.Run(ReadFocused, ct);
            if (await Paste(text, ct))
            {
                var after = await Task.Run(ReadFocused, ct);
                bool? right = Holds(after, text);
                // Slow to show it: one more look before believing it isn't there.
                if (right == false)
                {
                    await Task.Delay(500, ct);
                    after = await Task.Run(ReadFocused, ct);
                    right = Holds(after, text);
                }
                // Not a thing changed: this app doesn't take a paste.
                if (right != false || after != before) return new Result("pasted", right);
            }
        }
        await Task.Run(() => TypeText.TypeSlowly(text, ct), ct);
        return new Result("typed", await Task.Run(() => Holds(ReadFocused(), text), ct));
    }

    /// <summary>The words are in there, whatever the app does to spaces and line ends. Null when it can't be read.</summary>
    internal static bool? Holds(string? all, string text) => all == null ? null : Plain(all).Contains(Plain(text), StringComparison.Ordinal);

    // Straight and curly quotes, long and short dashes: an app may tidy these as they go in.
    static string Plain(string text) => Regex.Replace(Regex.Replace(Regex.Replace(Regex.Replace(text, @"[\s\u200B\uFEFF]+", ""), "[\u2018\u2019]", "'"), "[\u201C\u201D]", "\""), "[\u2013\u2014]", "-").Replace("\u2026", "...");

    // ---- Straight into a Windows text box ----

    /// <summary>The text box with the keyboard in the window in front, when it's one of Windows' own kinds.</summary>
    static IntPtr FocusedBox()
    {
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        uint thread = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out _);
        return GetGUIThreadInfo(thread, ref info) && info.hwndFocus != IntPtr.Zero && IsTextBox(info.hwndFocus) ? info.hwndFocus : IntPtr.Zero;
    }

    /// <summary>Edit and RichEdit boxes take a message with the text (Notepad's is RichEditD2DPT); one that's read-only doesn't.</summary>
    internal static bool IsTextBox(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, 64);
        const int ES_READONLY = 0x0800, ES_PASSWORD = 0x0020;
        int style = GetWindowLong(window, -16);
        return Regex.IsMatch(name.ToString(), @"^(Edit|RichEdit(20[AW]|50W|D2DPT|60W)?)$|\.(EDIT|RichEdit\w*)\.", RegexOptions.IgnoreCase) && (style & (ES_READONLY | ES_PASSWORD)) == 0;
    }

    /// <summary>In place of the selection, or where the cursor is; one undo takes it out. False when the box didn't answer.</summary>
    internal static bool Replace(IntPtr box, string text)
    {
        const int EM_REPLACESEL = 0x00C2;
        const uint SMTO_ABORTIFHUNG = 2;
        int before = Length(box);
        if (SendMessageTimeout(box, EM_REPLACESEL, 1, text.Replace("\n", "\r\n"), SMTO_ABORTIFHUNG, 3000, out _) == IntPtr.Zero) return false;
        // A box that ignored it is as it was: the other ways are tried.
        return Length(box) != before || Holds(Read(box), text) == true;
    }

    static int Length(IntPtr box)
    {
        const int WM_GETTEXTLENGTH = 0x000E;
        return SendMessageTimeout(box, WM_GETTEXTLENGTH, 0, IntPtr.Zero, 2, 1500, out var length) == IntPtr.Zero ? -1 : (int)length;
    }

    internal static string? Read(IntPtr box)
    {
        const int WM_GETTEXT = 0x000D;
        int length = Length(box);
        if (length is < 0 or > 400_000) return null;
        var all = new StringBuilder(length + 2);
        return SendMessageTimeout(box, WM_GETTEXT, length + 1, all, 2, 1500, out _) == IntPtr.Zero ? null : all.ToString();
    }

    // ---- Pasted ----

    /// <summary>Is the keyboard in a place for words? Not a terminal, where a paste can run things, and not a password box.</summary>
    static bool TakesPaste()
    {
        var front = new StringBuilder(64);
        GetClassName(NativeMethods.GetForegroundWindow(), front, 64);
        if (front.ToString() is "ConsoleWindowClass" or "CASCADIA_HOSTING_WINDOW_CLASS" or "PuTTY" or "mintty") return false;
        var ask = Task.Run(() =>
        {
            try
            {
                var focus = AutomationElement.FocusedElement;
                if (focus == null || focus.Current.IsPassword) return false;
                return focus.Current.ControlType == ControlType.Edit || focus.Current.ControlType == ControlType.Document;
            }
            catch (Exception) { return false; }
        });
        return ask.Wait(700) && ask.Result;
    }

    /// <summary>Must be called on the UI thread (the clipboard belongs to it).</summary>
    static async Task<bool> Paste(string text, CancellationToken ct)
    {
        var saved = Selection.Saved.Take();
        try
        {
            var data = new DataObject();
            data.SetText(text.Replace("\n", "\r\n"));
            // Only passing through: Windows' clipboard history and other devices leave it out.
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[4]));
            data.SetData("CanIncludeInClipboardHistory", new System.IO.MemoryStream(new byte[4]));
            data.SetData("CanUploadToCloudClipboard", new System.IO.MemoryStream(new byte[4]));
            Clipboard.SetDataObject(data, true);
            ClipboardWatch.Own();
        }
        catch (Exception ex)
        {
            Log.Error("Putting text on the clipboard to paste it", ex);
            saved.PutBack();
            return false;
        }
        try
        {
            await Task.Delay(50, ct);
            TypeText.Paste();
            // The app takes it when it gets to it; only then does the clipboard go back.
            await Task.Delay(Math.Min(350 + text.Length / 20, 1200), ct);
        }
        finally { saved.PutBack(); }
        return true;
    }

    /// <summary>What the box with the keyboard holds now, as the app tells it.</summary>
    static string? ReadFocused()
    {
        var ask = Task.Run(() =>
        {
            try
            {
                var focus = AutomationElement.FocusedElement;
                if (focus == null || focus.Current.IsPassword) return null;
                if (focus.TryGetCurrentPattern(TextPattern.Pattern, out var t)) return ((TextPattern)t).DocumentRange.GetText(400_000);
                return focus.TryGetCurrentPattern(ValuePattern.Pattern, out var v) ? ((ValuePattern)v).Current.Value : null;
            }
            catch (Exception) { return null; }
        });
        return ask.Wait(1200) && ask.Result is { Length: > 0 } all ? all : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int cbSize, flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public int left, top, right, bottom;
    }

    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int count);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendMessageTimeout(IntPtr window, int message, nint w, string l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendMessageTimeout(IntPtr window, int message, nint w, StringBuilder l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendMessageTimeout(IntPtr window, int message, nint w, IntPtr l, uint flags, uint ms, out nint result);
}
