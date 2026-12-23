using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using Shiki.Core;
using Shiki.Core.Ai;

namespace Shiki.Shell;

/// <summary>
/// The app in front, read the way a screen reader reads it (Windows UI Automation): its buttons,
/// boxes, lists and words as a short numbered list, and those controls pressed and filled in
/// directly. Much quicker than a picture of the screen, and the mouse mostly stays still. When an
/// app doesn't answer that way, the real mouse and keyboard do it.
/// </summary>
/// <param name="screen">The mouse and keyboard for what can't be done directly; null in tests (then it's an error).</param>
/// <param name="only">Always this window (tests); otherwise the one in front.</param>
public sealed class AppWindow(RealScreen? screen, IntPtr only = default) : IAgentControls
{
    sealed record Item(int N, AutomationElement Element, ControlType Type, string Name, bool Enabled, bool Password, System.Windows.Rect Box, IntPtr Window);

    const int MostLines = 220, MostChars = 9000;

    Dictionary<int, Item> _items = [];
    IntPtr _window;
    string _process = "", _seen = "";
    bool _dialog;
    string _words = "";

    // ---- Reading ----

    static readonly ControlType[] Kinds =
    [
        ControlType.Button, ControlType.SplitButton, ControlType.Edit, ControlType.Document, ControlType.CheckBox, ControlType.RadioButton,
        ControlType.ComboBox, ControlType.ListItem, ControlType.TreeItem, ControlType.DataItem, ControlType.TabItem, ControlType.MenuItem,
        ControlType.Hyperlink, ControlType.Slider, ControlType.Spinner, ControlType.Text,
    ];

    static Condition Is(AutomationProperty property, object value) => new PropertyCondition(property, value);

    // Asked of the app in one go: only what's on screen, and only kinds worth listing.
    static readonly Condition Wanted = new AndCondition(
        Is(AutomationElement.IsOffscreenProperty, false),
        new OrCondition(
        [
            .. Kinds.Select(k => Is(AutomationElement.ControlTypeProperty, k)),
            new AndCondition(Is(AutomationElement.IsInvokePatternAvailableProperty, true),
                new OrCondition(Is(AutomationElement.ControlTypeProperty, ControlType.Custom), Is(AutomationElement.ControlTypeProperty, ControlType.Group), Is(AutomationElement.ControlTypeProperty, ControlType.Image))),
        ]));

    static CacheRequest Ask()
    {
        var ask = new CacheRequest { AutomationElementMode = AutomationElementMode.Full, TreeScope = TreeScope.Element };
        foreach (var property in new[]
        {
            AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.IsEnabledProperty, AutomationElement.BoundingRectangleProperty,
            AutomationElement.HelpTextProperty, AutomationElement.IsPasswordProperty, AutomationElement.HasKeyboardFocusProperty, AutomationElement.AutomationIdProperty,
            ValuePattern.ValueProperty, ValuePattern.IsReadOnlyProperty, TogglePattern.ToggleStateProperty, SelectionItemPattern.IsSelectedProperty,
            ExpandCollapsePattern.ExpandCollapseStateProperty,
        }) ask.Add(property);
        return ask;
    }

    public async Task<string> Read(CancellationToken ct)
    {
        int mine = ++_reading;
        var read = Task.Run(() => ReadNow(mine), ct);
        // Some apps never answer, or take very long (huge pages): the picture does then.
        if (await Task.WhenAny(read, Task.Delay(3000, ct)) != read)
        {
            ct.ThrowIfCancellationRequested();
            // When it does finish, its numbers mustn't replace the ones in use.
            _reading++;
            _items = [];
            return "(This app is too slow to list its controls. Use a screenshot.)";
        }
        try { return await read; }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException or TimeoutException)
        {
            Log.Info($"Window list: {ex.GetType().Name} {ex.Message}");
            _items = [];
            return "(Couldn't list the controls just now. Read again, or use a screenshot.)";
        }
    }

    int _reading;

    string ReadNow(int mine = 0)
    {
        var window = only != IntPtr.Zero ? only : Front();
        if (window == IntPtr.Zero) return "No app window is open. Use open_app or open_website.";
        var root = AutomationElement.FromHandle(window);
        var process = ProcessName(window);
        var title = Title(window);

        var items = new Dictionary<int, Item>();
        var lines = new List<string>();
        var words = new StringBuilder();
        int length = 0, left = 0, blank = 0;
        // Menus and drop-downs are windows of their own, in front of the app's: listed first.
        foreach (var (handle, top) in Popups(window).Select(p => (p, AutomationElement.FromHandle(p))).Append((window, root)))
        {
            AutomationElementCollection found;
            using (Ask().Activate()) found = top.FindAll(TreeScope.Descendants, Wanted);
            if (handle != window) lines.Add("Open menu or pop-up:");
            var texts = new List<(string Text, System.Windows.Rect Box)>();
            (string Name, System.Windows.Rect Box) last = ("", default);
            foreach (AutomationElement e in found)
            {
                AutomationElement.AutomationElementInformation c = e.Cached;
                var name = Clean(c.Name, 110);
                var box = c.BoundingRectangle;
                if (c.ControlType == ControlType.Text)
                {
                    if (name.Length == 0) continue;
                    texts.Add((name, box));
                    words.Append(name).Append(' ');
                    // The words on a button are already the button's name.
                    if (last.Name.Contains(name, StringComparison.Ordinal) && Inside(box, last.Box)) continue;
                    if (lines.Count >= MostLines || length > MostChars) { left++; continue; }
                    lines.Add($"\"{name}\"");
                    length += name.Length + 3;
                    continue;
                }
                bool typed = c.ControlType == ControlType.Edit || c.ControlType == ControlType.Document || c.ControlType == ControlType.ComboBox || c.ControlType == ControlType.Spinner;
                bool secret = c.IsPassword;
                // What a box holds; never a password's.
                var value = secret ? "" : Cached<string>(e, ValuePattern.ValueProperty) ?? "";
                // A spreadsheet's empty cells would fill the list by themselves.
                if (c.ControlType == ControlType.DataItem && value.Length == 0 && Regex.IsMatch(name, @"^""?[A-Z]{1,3}""? ?\d{1,7}$")) { blank++; continue; }
                if (name.Length == 0) name = Clean(c.HelpText, 80);
                if (name.Length == 0 && typed) name = Label(texts, box);
                if (name.Length == 0 && !typed) name = c.AutomationId is { Length: > 0 and < 40 } id && !id.All(char.IsDigit) ? id : "";
                // Nothing to call it by, and nothing to type into: noise.
                if (name.Length == 0 && !typed) continue;
                // The title bar's own buttons (shortcuts do these).
                if (name is "Minimize" or "Maximize" or "Restore" or "System" && (c.ControlType == ControlType.Button || c.ControlType == ControlType.MenuItem)) continue;
                if (lines.Count >= MostLines || length > MostChars) { left++; continue; }

                int n = items.Count + 1;
                items[n] = new Item(n, e, c.ControlType, name, c.IsEnabled, secret, box, handle);
                var line = new StringBuilder($"[{n}] {Kind(c.ControlType)}");
                if (name.Length > 0) line.Append($" \"{name}\"");
                if (secret) line.Append(" (password box: the person types it)");
                else if (typed && value.Length > 0) line.Append($" = \"{Clean(value, c.ControlType == ControlType.Document ? 1200 : 200)}\"");
                else if (value.Length > 0 && c.ControlType == ControlType.DataItem && Clean(value, 80) is var held && held != name) line.Append($" = \"{held}\"");
                if (Cached<ToggleState?>(e, TogglePattern.ToggleStateProperty) is { } toggle) line.Append(toggle == ToggleState.On ? " (on)" : " (off)");
                if (Cached<bool?>(e, SelectionItemPattern.IsSelectedProperty) == true) line.Append(" (selected)");
                if (Cached<ExpandCollapseState?>(e, ExpandCollapsePattern.ExpandCollapseStateProperty) is { } open && open != ExpandCollapseState.LeafNode)
                    line.Append(open == ExpandCollapseState.Collapsed ? " (closed)" : " (open)");
                if (!c.IsEnabled) line.Append(" (greyed out)");
                if (typed && c.HasKeyboardFocus) line.Append(" (keyboard is here)");
                lines.Add(line.ToString());
                length += line.Length;
                last = (name, box);
            }
        }
        if (mine != 0 && mine != _reading) return "";
        _dialog = ClassOf(window) == "#32770" || root.TryGetCurrentPattern(WindowPattern.Pattern, out var pattern) && ((WindowPattern)pattern).Current.IsModal;
        _items = items;
        _window = window;
        _process = process;
        _words = words.ToString();
        var body = string.Join("\n", lines);
        _seen = title + "\n" + body;

        var all = new StringBuilder($"Window in front: \"{Clean(title, 120)}\" ({process}){(_dialog ? ", a dialog" : "")}\n");
        all.Append(body);
        if (process == "mspaint" && screen != null && CanvasOf(root) is { } canvas) all.Append(canvas);
        if (items.Count < 3) all.Append("\n(Few controls here: this app may draw its own. A screenshot shows what's really there.)");
        if (blank > 0) all.Append($"\n({blank} empty cells not listed: to go to a cell, type its address in the Name Box and press Enter.)");
        if (left > 0) all.Append($"\n({left} more not listed: scroll, search in the app, or use a screenshot.)");
        if (only == IntPtr.Zero)
        {
            var others = Windows().Where(w => w != window).Select(w => Clean(Title(w), 60)).Where(t => t.Length > 0).Distinct().Take(10).ToList();
            if (others.Count > 0) all.Append("\nOther open windows: " + string.Join(" | ", others));
        }
        return all.ToString();
    }

    /// <summary>Paint says exactly where its canvas is and which tool is on: in screenshot pixels, for drawing.</summary>
    string? CanvasOf(AutomationElement root)
    {
        var area = root.FindFirst(TreeScope.Descendants, new AndCondition(Is(AutomationElement.AutomationIdProperty, "image"), Is(AutomationElement.ControlTypeProperty, ControlType.Group)));
        if (area == null) return null;
        var box = area.Current.BoundingRectangle;
        if (box.IsEmpty || box.Width < 20 || box.Height < 20) return null;
        var (left, top) = screen!.ToShot(box.Left, box.Top);
        var (right, bottom) = screen.ToShot(box.Right, box.Bottom);
        return $"\nThe canvas is at [{(int)left + 3}, {(int)top + 3}, {(int)right - 3}, {(int)bottom - 3}] in the screenshot ({Clean(area.Current.Name, 60)}).";
    }

    static T? Cached<T>(AutomationElement e, AutomationProperty property)
    {
        var value = e.GetCachedPropertyValue(property, true);
        return value is T known ? known : default;
    }

    static string Kind(ControlType type) =>
        type == ControlType.Edit ? "box" : type == ControlType.Document ? "text area" : type == ControlType.ComboBox ? "drop-down" : type == ControlType.ListItem || type == ControlType.TreeItem || type == ControlType.DataItem ? "item"
        : type == ControlType.TabItem ? "tab" : type == ControlType.MenuItem ? "menu item" : type == ControlType.Hyperlink ? "link" : type == ControlType.CheckBox ? "tick box" : type == ControlType.RadioButton ? "option"
        : type == ControlType.Slider ? "slider" : type == ControlType.Spinner ? "number box" : "button";

    static string Clean(string? text, int most)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        // A very long document isn't tidied whole: only the part that's kept.
        if (text.Length > most * 4) text = text[..(most * 4)];
        text = Regex.Replace(text, @"[\s\u200B-\u200F\uE000-\uF8FF\uFFFC]+", " ").Trim();
        return text.Length <= most ? text : text[..most] + "…";
    }

    static bool Inside(System.Windows.Rect a, System.Windows.Rect b) => !a.IsEmpty && !b.IsEmpty && b.Contains(new System.Windows.Point(a.X + a.Width / 2, a.Y + a.Height / 2));

    /// <summary>What a nameless box is for: the words just above it or to its left.</summary>
    static string Label(List<(string Text, System.Windows.Rect Box)> texts, System.Windows.Rect box)
    {
        if (box.IsEmpty) return "";
        string best = "";
        double nearest = 60;
        foreach (var (text, t) in texts)
        {
            if (t.IsEmpty || text.Length > 60) continue;
            bool above = t.Bottom <= box.Top + 4 && t.Left < box.Right && t.Right > box.Left && Math.Abs(t.Left - box.Left) < 80;
            bool beside = t.Right <= box.Left + 4 && t.Top < box.Bottom && t.Bottom > box.Top;
            double far = above ? box.Top - t.Bottom : beside ? box.Left - t.Right : double.MaxValue;
            if (far < nearest) (nearest, best) = (far, text);
        }
        return best;
    }

    // ---- Doing ----

    Item Get(int n) => _items.TryGetValue(n, out var item) ? item : throw new InvalidOperationException($"There's no control {n} in the latest list: call read_window.");

    public string? Risk(int n)
    {
        var item = Get(n);
        return Presses(item.Type) ? RiskOf(item.Name) : null;
    }

    static bool Presses(ControlType type) => type == ControlType.Button || type == ControlType.SplitButton || type == ControlType.MenuItem || type == ControlType.Hyperlink
        || type == ControlType.Custom || type == ControlType.Group || type == ControlType.Image;

    /// <summary>What pressing something called this would do that needs a yes first; null when it's harmless.</summary>
    string? RiskOf(string name)
    {
        if (AgentRisk.Button(name)) return name;
        // "Yes" or "OK" does whatever the dialog says it does.
        if (_dialog && AgentRisk.Agrees(name) && AgentRisk.Asks(_words)) return $"{name}: {Clean(_words, 140)}";
        return null;
    }

    public string? RiskAt(int x, int y)
    {
        if (screen == null) return null;
        var (px, py) = screen.ToScreen(x, y);
        return Quick(() =>
        {
            var e = AutomationElement.FromPoint(new System.Windows.Point(px, py));
            // The words or picture on a button are often what's under the mouse: the button is just above.
            for (int up = 0; e != null && up < 3; up++, e = TreeWalker.ControlViewWalker.GetParent(e))
                if (Presses(e.Current.ControlType)) return RiskOf(Clean(e.Current.Name, 110));
            return null;
        });
    }

    public string? RiskOfKeys(string keys)
    {
        var combo = keys.Replace(" ", "").ToLowerInvariant();
        bool enter = combo is "return" or "enter" or "kp_enter", ctrlEnter = combo is "ctrl+return" or "ctrl+enter" or "alt+s";
        bool delete = combo is "delete" or "del" or "shift+delete" or "shift+del" or "ctrl+d";
        if (!enter && !ctrlEnter && !delete && combo != "space") return null;
        // Enter or Space on a button presses it.
        if (Quick(() => AutomationElement.FocusedElement is { } f && Presses(f.Current.ControlType) ? RiskOf(Clean(f.Current.Name, 110)) : null) is { } focused) return focused;
        if (combo == "space") return null;
        var window = only != IntPtr.Zero ? only : Front();
        if (window != _window)
        {
            // Another window since the list was made: looked at on its own, so the list's numbers stay as they are.
            var now = new AppWindow(null, window);
            Quick(() => now.ReadNow());
            if (now._window == window) return now.RiskOfKeys(keys);
        }
        if (delete) return _process is "explorer" or "outlook" or "olk" && !Typing() ? "Delete what's selected" : null;
        // In a mail or word processor Enter is just a new line (Ctrl+Enter still sends an email).
        if (enter && Typing() && NewLine.Contains(_process) && !_dialog) return null;
        var sends = _items.Values.FirstOrDefault(i => i.Enabled && Presses(i.Type) && AgentRisk.EnterPresses(i.Name));
        if (sends != null) return $"{sends.Name} (with the keyboard)";
        if (enter && _dialog && AgentRisk.Asks(_words)) return Clean(_words, 140);
        // Chat apps send with Enter, whether or not the button shows.
        return enter && Chats.IsMatch(_process) && Typing() ? "Send the message" : null;
    }

    static readonly HashSet<string> NewLine = new(StringComparer.OrdinalIgnoreCase) { "outlook", "olk", "thunderbird", "winword", "onenote", "notepad", "excel", "powerpnt", "wordpad", "code", "devenv" };
    static readonly Regex Chats = new(@"whatsapp|telegram|slack|teams|discord|signal|messenger|skype", RegexOptions.IgnoreCase);

    static bool Typing() => Quick(() => AutomationElement.FocusedElement is { } f && (f.Current.ControlType == ControlType.Edit || f.Current.ControlType == ControlType.Document) ? "yes" : null) != null;

    public bool KeyboardInSecret() => Quick(() => AutomationElement.FocusedElement is { } f && (f.Current.IsPassword || AgentRisk.Secret(f.Current.Name)) ? "yes" : null) != null;

    /// <summary>A quick question to the app; no answer in a moment counts as none.</summary>
    static string? Quick(Func<string?> ask)
    {
        var work = Task.Run(() => { try { return ask(); } catch (Exception) { return null; } });
        return work.Wait(700) ? work.Result : null;
    }

    public async Task<string> Click(int n, string how, CancellationToken ct)
    {
        var item = Get(n);
        if (!item.Enabled) throw new InvalidOperationException($"\"{item.Name}\" is greyed out.");
        if (how is "double" or "right" or "mouse") return await WithMouse(item, how, ct);
        // Just opened, Paint takes a while over its first colour: the next line mustn't be drawn in the old one.
        var done = await Within(() => Press(item, _process), _process == "mspaint" ? 6000 : 1500, ct);
        if (done == null) return $"Pressed \"{item.Name}\"; the app is still busy with it.";
        return done.Length > 0 ? done : await WithMouse(item, "mouse", ct);
    }

    /// <summary>Presses a control through the app itself; empty when it offers no way.</summary>
    static string Press(Item item, string process)
    {
        var e = item.Element;
        T? Can<T>(AutomationPattern pattern) where T : class => e.TryGetCurrentPattern(pattern, out var p) ? p as T : null;
        if (item.Type == ControlType.Edit || item.Type == ControlType.Document)
        {
            e.SetFocus();
            return $"The keyboard is in \"{item.Name}\".";
        }
        if (item.Type == ControlType.CheckBox && Can<TogglePattern>(TogglePattern.Pattern) is { } tick)
        {
            tick.Toggle();
            return $"\"{item.Name}\" is now {(tick.Current.ToggleState == ToggleState.On ? "on" : "off")}.";
        }
        // Paint's brush and select tools look like options, but only a press switches to them.
        if (item.Type == ControlType.RadioButton && Can<InvokePattern>(InvokePattern.Pattern) is { } tool)
        {
            tool.Invoke();
            return $"Pressed \"{item.Name}\".";
        }
        // A tool that's already chosen stays chosen: pressing its switch again would turn it off in some apps.
        if (item.Type == ControlType.Button && process == "mspaint" && Can<TogglePattern>(TogglePattern.Pattern) is { } choice)
        {
            if (choice.Current.ToggleState != ToggleState.On) choice.Toggle();
            return $"\"{item.Name}\" is chosen.";
        }
        if ((item.Type == ControlType.RadioButton || item.Type == ControlType.TabItem || item.Type == ControlType.ListItem || item.Type == ControlType.TreeItem || item.Type == ControlType.DataItem)
            && Can<SelectionItemPattern>(SelectionItemPattern.Pattern) is { } pick)
        {
            pick.Select();
            return $"Selected \"{item.Name}\".";
        }
        if (Can<InvokePattern>(InvokePattern.Pattern) is { } press && item.Type != ControlType.ComboBox)
        {
            press.Invoke();
            return $"Pressed \"{item.Name}\".";
        }
        if (Can<ExpandCollapsePattern>(ExpandCollapsePattern.Pattern) is { } fold)
        {
            bool opened = fold.Current.ExpandCollapseState == ExpandCollapseState.Expanded;
            if (opened) fold.Collapse(); else fold.Expand();
            return $"{(opened ? "Closed" : "Opened")} \"{item.Name}\".";
        }
        if (Can<TogglePattern>(TogglePattern.Pattern) is { } toggle)
        {
            toggle.Toggle();
            return $"\"{item.Name}\" is now {(toggle.Current.ToggleState == ToggleState.On ? "on" : "off")}.";
        }
        return "";
    }

    async Task<string> WithMouse(Item item, string how, CancellationToken ct)
    {
        var mouse = screen ?? throw new InvalidOperationException($"\"{item.Name}\" can only be clicked with the mouse.");
        await ToFront(item.Window, ct);
        var box = await Within<object>(() => item.Element.Current.BoundingRectangle, 700, ct) is System.Windows.Rect now ? now : item.Box;
        if (box.IsEmpty || box.Width < 1) throw new InvalidOperationException($"\"{item.Name}\" isn't on screen any more: read the window again.");
        int x = (int)(box.X + box.Width / 2), y = (int)(box.Y + box.Height / 2);
        // The hands-free cat may hang over it: the mouse goes through that.
        using var through = RealScreen.Overlay != IntPtr.Zero ? RealScreen.MouseThrough() : null;
        // Another window over it would get the click instead.
        NativeMethods.GetWindowThreadProcessId(NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = x, Y = y }), out var under);
        NativeMethods.GetWindowThreadProcessId(item.Window, out var mine);
        if (under != mine && ProcessName(item.Window) != "ApplicationFrameHost") throw new InvalidOperationException($"Something else is covering \"{item.Name}\". Take a screenshot.");
        mouse.ClickAt(x, y, how == "right" ? "right" : "left", how == "double" ? 2 : 1);
        return $"{(how == "right" ? "Right-clicked" : how == "double" ? "Double-clicked" : "Clicked")} \"{item.Name}\".";
    }

    public async Task<string> Type(int? n, string text, bool? add, CancellationToken ct)
    {
        if (n is { } number)
        {
            var item = Get(number);
            if (item.Password || AgentRisk.Secret(item.Name)) throw new InvalidOperationException("That box is for a password or code: ask the person to type it themselves (ask_person).");
            if (!item.Enabled) throw new InvalidOperationException($"\"{item.Name}\" is greyed out.");
            // A document already has words in it: typing goes where the keyboard is, it never replaces everything.
            bool adding = add ?? item.Type == ControlType.Document;
            if (!adding)
            {
                var set = await Within(() =>
                {
                    if (!item.Element.TryGetCurrentPattern(ValuePattern.Pattern, out var p) || p is not ValuePattern value || value.Current.IsReadOnly) return "";
                    try { item.Element.SetFocus(); } catch (InvalidOperationException) { }
                    value.SetValue(text);
                    // Some apps take it and show something else: then it's typed instead.
                    return Same(value.Current.Value, text) ? "set" : "";
                }, 1500, ct);
                if (set == "set") return $"\"{item.Name}\" now has it.";
                if (item.Type == ControlType.Document) throw new InvalidOperationException("This text area can't be replaced as a whole. Use add, or select what to replace first.");
            }
            await ToFront(item.Window, ct);
            if (await Within(() => { item.Element.SetFocus(); return "ok"; }, 1000, ct) != "ok") await WithMouse(item, "mouse", ct);
            if (!adding)
            {
                Keyboard().Key("ctrl+a", 1);
                await Task.Delay(40, ct);
            }
        }
        else if (await Task.Run(KeyboardInSecret, ct)) throw new InvalidOperationException("The keyboard is in a password box: ask the person to type it themselves (ask_person).");
        await StillInFront(ct);
        // Where Enter sends, a new line is Shift+Enter.
        var lines = text.Replace("\r\n", "\n").Split('\n');
        bool sends = lines.Length > 1 && await Task.Run(() => RiskOfKeys("Return"), ct) != null;
        _ = Keyboard();
        if (!sends) return (await PutText.Type(text, ct)).Right switch
        {
            true => "Typed. It reads right.",
            false => "Typed, but the box doesn't read the same as the text (some apps change what's typed). Check the list below.",
            null => "Typed.",
        };
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) Keyboard().Key("shift+Return", 1);
            await PutText.Type(lines[i], ct);
        }
        return "Typed.";
    }

    static bool Same(string? a, string b) => Regex.Replace(a ?? "", @"\s+", " ").Trim() == Regex.Replace(b, @"\s+", " ").Trim();

    public async Task<string> Choose(int n, string option, CancellationToken ct)
    {
        var item = Get(n);
        var picked = await Within(() =>
        {
            var e = item.Element;
            var fold = e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p) ? (ExpandCollapsePattern)p : null;
            int listed = 0, same = 0;
            for (int tries = 0; tries < 24; tries++)
            {
                try
                {
                    // Another window coming up closes an open list: opened again then.
                    if (fold?.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) fold.Expand();
                    var named = e.FindAll(TreeScope.Descendants, Is(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>()
                        .Select(o => (Element: o, Name: OptionName(o))).ToList();
                    var match = named.FirstOrDefault(o => o.Name.Equals(option, StringComparison.OrdinalIgnoreCase));
                    if (match.Element == null) match = named.FirstOrDefault(o => o.Name.StartsWith(option, StringComparison.OrdinalIgnoreCase));
                    if (match.Element != null && match.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pick))
                    {
                        ((SelectionItemPattern)pick).Select();
                        if (((SelectionItemPattern)pick).Current.IsSelected)
                        {
                            try { fold?.Collapse(); } catch (InvalidOperationException) { }
                            return $"Picked \"{match.Name}\".";
                        }
                    }
                    // Not there: only sure once the list has stopped filling in.
                    else if (named.Count > 0 && (same = named.Count == listed ? same + 1 : 0) >= 6)
                    {
                        try { fold?.Collapse(); } catch (InvalidOperationException) { }
                        return $"There's no \"{option}\". The choices: {string.Join(", ", named.Select(o => o.Name).Take(40))}.";
                    }
                    listed = named.Count;
                }
                catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or COMException) { }
                Thread.Sleep(60);
            }
            return "Its choices aren't listed inside it: press it with click_control, then pick from the list that shows.";
        }, 4000, ct);
        return picked is { Length: > 0 } ? picked : "The app is still busy with it: check the list for what it shows now.";
    }

    static string OptionName(AutomationElement option)
    {
        var name = Clean(option.Current.Name, 110);
        return name.Length > 0 ? name : Clean(option.FindFirst(TreeScope.Descendants, Is(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name, 110);
    }

    public async Task<string> Press(string keys, int times, CancellationToken ct)
    {
        await StillInFront(ct);
        Keyboard().Key(keys, times);
        return $"Pressed {keys}.";
    }

    public async Task<string> Scroll(int? n, bool down, CancellationToken ct)
    {
        if (n is { } known) Get(known);
        var done = await Within(() =>
        {
            // The nearest thing around the control that scrolls, or the biggest one in the window.
            AutomationElement? area = null;
            if (n is { } number)
                for (var e = Get(number).Element; e != null; e = TreeWalker.ControlViewWalker.GetParent(e))
                    if (Scrolls(e)) { area = e; break; }
            area ??= AutomationElement.FromHandle(_window).FindAll(TreeScope.Descendants, new AndCondition(Is(AutomationElement.IsScrollPatternAvailableProperty, true), Is(AutomationElement.IsOffscreenProperty, false)))
                .Cast<AutomationElement>().Where(Scrolls).OrderByDescending(e => e.Current.BoundingRectangle is { IsEmpty: false } r ? r.Width * r.Height : 0).FirstOrDefault();
            if (area == null) return "";
            var scroll = (ScrollPattern)area.GetCurrentPattern(ScrollPattern.Pattern);
            double before = scroll.Current.VerticalScrollPercent;
            if (down ? before >= 99.9 : before is >= 0 and <= 0.1) return $"Already at the {(down ? "bottom" : "top")}.";
            scroll.ScrollVertical(down ? ScrollAmount.LargeIncrement : ScrollAmount.LargeDecrement);
            // A busy app moves a moment later.
            for (int i = 0; i < 20 && Math.Abs(scroll.Current.VerticalScrollPercent - before) < 0.01; i++) Thread.Sleep(30);
            return Math.Abs(scroll.Current.VerticalScrollPercent - before) < 0.01 ? "It didn't move." : "Scrolled.";
        }, 1500, ct);
        if (done is { Length: > 0 }) return done;
        await StillInFront(ct);
        Keyboard().Key(down ? "Page_Down" : "Page_Up", 1);
        return "Scrolled.";
    }

    static bool Scrolls(AutomationElement e) => e.TryGetCurrentPattern(ScrollPattern.Pattern, out var p) && ((ScrollPattern)p).Current.VerticallyScrollable;

    public async Task<string> Switch(string title, CancellationToken ct)
    {
        var windows = Windows().Select(w => (Handle: w, Title: Title(w))).Where(w => w.Title.Length > 0).ToList();
        var match = windows.FirstOrDefault(w => w.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
        if (match.Handle == IntPtr.Zero) match = windows.FirstOrDefault(w => Clean(w.Title, 60).Equals(title, StringComparison.OrdinalIgnoreCase));
        if (match.Handle == IntPtr.Zero) match = windows.FirstOrDefault(w => w.Title.Contains(title.TrimEnd('…'), StringComparison.OrdinalIgnoreCase));
        if (match.Handle == IntPtr.Zero) throw new InvalidOperationException($"There's no open window called \"{title}\". Open ones: {string.Join(" | ", windows.Select(w => Clean(w.Title, 60)).Take(12))}");
        await ToFront(match.Handle, ct);
        return $"\"{Clean(match.Title, 60)}\" is in front.";
    }

    RealScreen Keyboard() => screen ?? throw new InvalidOperationException("This needs the real keyboard.");

    async Task ToFront(IntPtr window, CancellationToken ct)
    {
        if (only != IntPtr.Zero) return;
        if (IsIconic(window)) ShowWindow(window, 9);
        // A menu belongs to the app in front already; bringing it "to the front" would close it.
        if (ClassOf(window) == "#32768" || SameApp(NativeMethods.GetForegroundWindow(), window) && window != _window) return;
        for (int i = 0; i < 6 && NativeMethods.GetForegroundWindow() != window; i++)
        {
            NativeMethods.ForceForeground(window);
            await Task.Delay(60, ct);
        }
    }

    /// <summary>Keys go to whatever is in front: it has to be the window that was read, or its own dialog or menu.</summary>
    async Task StillInFront(CancellationToken ct)
    {
        if (only != IntPtr.Zero) return;
        if (SameApp(NativeMethods.GetForegroundWindow(), _window)) return;
        await ToFront(_window, ct);
        if (!SameApp(NativeMethods.GetForegroundWindow(), _window)) throw new InvalidOperationException("Another window came to the front, so nothing was typed. Read the window again.");
    }

    static bool SameApp(IntPtr a, IntPtr b)
    {
        if (a == b) return true;
        NativeMethods.GetWindowThreadProcessId(a, out var one);
        NativeMethods.GetWindowThreadProcessId(b, out var two);
        return one == two && one != 0;
    }

    /// <summary>Runs a call into the app off this thread; null if it's not back in time (a press that opened a dialog, say).</summary>
    static async Task<T?> Within<T>(Func<T> work, int ms, CancellationToken ct) where T : class
    {
        var task = Task.Run(work, ct);
        if (await Task.WhenAny(task, Task.Delay(ms, ct)) != task)
        {
            ct.ThrowIfCancellationRequested();
            _ = task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            return null;
        }
        try { return await task; }
        catch (ElementNotAvailableException) { throw new InvalidOperationException("That control isn't there any more: read the window again."); }
        catch (ElementNotEnabledException) { throw new InvalidOperationException("That control is greyed out."); }
        // The app refused: the caller tries the mouse or keyboard.
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException) { return typeof(T) == typeof(string) ? (T)(object)"" : null; }
    }

    // ---- Waiting ----

    public async Task<string> Settled(CancellationToken ct)
    {
        // No fixed pause: read until two readings agree. One that's the same as before the action
        // gets a little longer, as the app may not have reacted yet.
        var before = _seen;
        var clock = Stopwatch.StartNew();
        await Task.Delay(60, ct);
        var last = await Read(ct);
        while (clock.ElapsedMilliseconds < 1800)
        {
            var seen = _seen;
            if (seen == before && clock.ElapsedMilliseconds > 450) break;
            await Task.Delay(seen == before ? 90 : 60, ct);
            last = await Read(ct);
            if (_seen == seen && seen != before) break;
        }
        return last;
    }

    public async Task<string> Opened(Func<string> open, int most, CancellationToken ct)
    {
        var front = Front();
        var title = Title(front);
        var said = open();
        var clock = Stopwatch.StartNew();
        // A new window in front (or a new page in the same one): then it settles like any change.
        while (clock.ElapsedMilliseconds < most)
        {
            await Task.Delay(80, ct);
            var now = Front();
            if (now != front || Title(now) != title) break;
        }
        _seen = "";
        var list = await Settled(ct);
        // An app still showing its splash screen has nothing to press yet.
        while (_items.Count < 3 && clock.ElapsedMilliseconds < most)
        {
            await Task.Delay(200, ct);
            list = await Read(ct);
        }
        return $"{said}\n\n{list}";
    }

    // ---- Windows ----

    /// <summary>The app window in front, leaving out Shiki's own and the desktop.</summary>
    static IntPtr Front()
    {
        var front = NativeMethods.GetForegroundWindow();
        return front != IntPtr.Zero && Counts(front) ? front : Windows().FirstOrDefault();
    }

    /// <summary>What the person calls the app they're in ("Paint", "Excel"), leaving out Shiki; null when only the desktop is there.</summary>
    public static string? FrontApp()
    {
        var window = Windows().FirstOrDefault(w => !IsIconic(w));
        if (window == IntPtr.Zero) return null;
        var process = ProcessName(window);
        if (process == "applicationframehost") return Clean(Title(window), 40);
        var known = ScreenNow.NameOf(process);
        if (known != process) return known;
        try
        {
            NativeMethods.GetWindowThreadProcessId(window, out var pid);
            using var app = Process.GetProcessById((int)pid);
            if (app.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 and < 40 } name) return name.Trim();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return process.Length > 0 ? process : null;
    }

    /// <summary>Open app windows, front to back.</summary>
    static List<IntPtr> Windows()
    {
        var list = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            if (Counts(hwnd) && GetWindowTextLength(hwnd) > 0) list.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static bool Counts(IntPtr hwnd)
    {
        if (!IsWindowVisible(hwnd) || (GetWindowLong(hwnd, -20) & 0x80) != 0) return false;
        if (DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return pid != Environment.ProcessId && ClassOf(hwnd) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    /// <summary>The app's menus and drop-downs open now: small windows of its own, above the main one.</summary>
    static List<IntPtr> Popups(IntPtr window)
    {
        var list = new List<IntPtr>();
        NativeMethods.GetWindowThreadProcessId(window, out var app);
        EnumWindows((hwnd, _) =>
        {
            if (hwnd == window) return false;
            if (!IsWindowVisible(hwnd)) return true;
            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid != app || pid == Environment.ProcessId) return true;
            if (DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if (ClassOf(hwnd) == "#32768" || GetWindowTextLength(hwnd) == 0 && GetWindowRect(hwnd, out var r) && r.Right - r.Left > 60 && r.Bottom - r.Top > 40) list.Add(hwnd);
            return list.Count < 3;
        }, IntPtr.Zero);
        return list;
    }

    static string ProcessName(IntPtr hwnd)
    {
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName.ToLowerInvariant();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return ""; }
    }

    static string Title(IntPtr hwnd)
    {
        var sb = new StringBuilder(512);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(128);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>Dev aid: how long each open window takes to list, and how much is in it (no words from them).</summary>
    public static async Task<List<string>> Measure()
    {
        var lines = new List<string>();
        foreach (var hwnd in Windows().Where(w => !IsIconic(w)).Take(12))
        {
            var clock = Stopwatch.StartNew();
            var window = new AppWindow(null, hwnd);
            var list = await window.Read(default);
            var first = $"{window._items.Count} controls, {list.Length} characters, {clock.ElapsedMilliseconds} ms";
            // Browsers and apps built like them only start listing once asked.
            await Task.Delay(700);
            clock.Restart();
            list = await window.Read(default);
            lines.Add($"{ProcessName(hwnd)}: {first}; again: {window._items.Count} controls, {list.Length} characters, {clock.ElapsedMilliseconds} ms");
        }
        return lines;
    }

    /// <summary>Dev aid: the open window with exactly this title.</summary>
    public static IntPtr Titled(string title) => Windows().FirstOrDefault(w => Title(w) == title);
    public static void Close(IntPtr window) => PostMessage(window, 0x10, IntPtr.Zero, IntPtr.Zero);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int message, IntPtr w, IntPtr l);

    delegate bool EnumProc(IntPtr hwnd, IntPtr data);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc each, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int how);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}
