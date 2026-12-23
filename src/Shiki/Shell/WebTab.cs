using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Shiki.Shell;

/// <summary>
/// One tab in the person's browser that Shiki works in, through its extension: open a page, read
/// what's on it as a numbered list (links, buttons, boxes and the text around them), click, type,
/// pick, press keys, scroll, look. Clicks and typing are real browser input, so sites behave as
/// if the person did it, but the person's own mouse and keyboard stay free. Everything that runs
/// inside the page is written in the extension; Shiki only names the job ("read", "click 12").
/// </summary>
public sealed class WebTab
{
    readonly IBrowserLink _bridge;
    public int Id { get; private set; }

    WebTab(IBrowserLink bridge, int id)
    {
        _bridge = bridge;
        Id = id;
    }

    /// <summary>A new tab (in front) at this address, ready to work in.</summary>
    public static async Task<WebTab> Open(IBrowserLink bridge, string url, CancellationToken ct)
    {
        var opened = await bridge.Call("open", new JsonObject { ["url"] = url }, ct);
        var tab = new WebTab(bridge, opened.GetProperty("id").GetInt32());
        await tab.Attach(ct);
        await tab.Settle(ct);
        return tab;
    }

    /// <summary>Works in another tab from now on (one the page opened).</summary>
    public async Task SwitchTo(int tabId, CancellationToken ct)
    {
        Id = tabId;
        await _bridge.Call("activate", new JsonObject { ["tabId"] = tabId }, ct);
        await Attach(ct);
        await Settle(ct);
    }

    async Task Attach(CancellationToken ct)
    {
        await _bridge.Call("attach", new JsonObject { ["tabId"] = Id }, ct);
        try { await _bridge.Cdp(Id, "Page.enable", null, ct); } catch (Exception) { }
    }

    /// <summary>Lets go of the tab (the "Shiki started debugging this browser" bar goes away).</summary>
    public async Task Release()
    {
        try { await _bridge.Call("detach", new JsonObject { ["tabId"] = Id }); } catch (Exception) { }
    }

    public async Task<IReadOnlyList<(int Id, string Url, string Title)>> Tabs(CancellationToken ct)
    {
        var list = await _bridge.Call("tabs", null, ct);
        var tabs = new List<(int, string, string)>();
        foreach (var t in list.EnumerateArray()) tabs.Add((t.GetProperty("id").GetInt32(), t.GetProperty("url").GetString() ?? "", t.GetProperty("title").GetString() ?? ""));
        return tabs;
    }

    /// <summary>One of the extension's page jobs (read, describe, locate, prepare, choose, scroll, formButtons, text, ready, back); its answer.</summary>
    async Task<JsonElement> Page(string action, CancellationToken ct, int seconds = 20, params object?[] args)
    {
        var list = new JsonArray();
        foreach (var a in args) list.Add(JsonValue.Create(a));
        var answer = await _bridge.Call("page", new JsonObject { ["tabId"] = Id, ["action"] = action, ["args"] = list }, ct, seconds);
        return answer.TryGetProperty("value", out var value) ? value.Clone() : default;
    }

    public async Task GoTo(string url, CancellationToken ct)
    {
        var before = await Where(ct);
        await _bridge.Cdp(Id, "Page.navigate", new JsonObject { ["url"] = url }, ct);
        await Moved(before, 2000, ct);
        await Settle(ct);
    }

    public async Task Back(CancellationToken ct)
    {
        var before = await Where(ct);
        await Page("back", ct);
        await Moved(before, 1500, ct);
        await Settle(ct);
    }

    /// <summary>The page's address and loading state ("loading", "interactive", "complete"); empty while it's between pages.</summary>
    async Task<(string Href, string State)> Where(CancellationToken ct)
    {
        try
        {
            var where = await Page("where", ct, seconds: 5);
            if (where.ValueKind == JsonValueKind.Object) return (where.GetProperty("href").GetString() ?? "", where.GetProperty("state").GetString() ?? "");
        }
        catch (BrowserException) { }
        return ("", "");
    }

    /// <summary>What the person has been doing in the tab themselves (fresh: from now on). Empty while it's between pages.</summary>
    public async Task<Core.Ai.Handover.Glance> Glance(bool fresh, CancellationToken ct)
    {
        try
        {
            var seen = await Page("touched", ct, 5, fresh);
            if (seen.ValueKind == JsonValueKind.Object)
            {
                long ago = seen.GetProperty("ago").GetInt64();
                return new(seen.GetProperty("href").GetString() ?? "", ago < 0 ? null : TimeSpan.FromMilliseconds(ago), seen.GetProperty("moving").GetBoolean(), seen.GetProperty("framed").GetBoolean(), seen.GetProperty("sum").GetString() ?? "");
            }
        }
        catch (BrowserException) { }
        // An older extension in the browser: only the address tells.
        return new((await Where(ct)).Href, null, false, false, "");
    }

    /// <summary>Waits (up to ms) for the tab to start on another page: a new address, or loading. True if it did.</summary>
    async Task<bool> Moved((string Href, string State) before, int ms, CancellationToken ct)
    {
        var clock = global::System.Diagnostics.Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < ms)
        {
            await Task.Delay(50, ct);
            var now = await Where(ct);
            if (now.Href.Length == 0 || now.State == "loading" || now.Href != before.Href) return true;
        }
        return false;
    }

    /// <summary>
    /// Waits for the page to be loaded enough to read (at most 15 seconds), then for it to stop
    /// changing for a moment: no fixed pauses, so a quick page is read as soon as it's ready.
    /// </summary>
    public async Task Settle(CancellationToken ct, int idle = 250, int most = 2500)
    {
        for (int i = 0; i < 150; i++)
        {
            var now = await Where(ct);
            if (now.State is "interactive" or "complete") break;
            await Task.Delay(100, ct);
        }
        try { await Page("quiet", ct, 10, idle, most); } catch (BrowserException) { }
    }

    /// <summary>After a click or a key: a new page loads in full; otherwise just a moment for the page to update.</summary>
    async Task AfterInput((string Href, string State) before, CancellationToken ct)
    {
        if (await Moved(before, 400, ct)) await Settle(ct);
        else try { await Page("quiet", ct, 10, 150, 900); } catch (BrowserException) { }
    }

    /// <summary>The page as Shiki reads it: title, address, and a numbered list of what can be used, with the text around it.</summary>
    public async Task<string> Read(CancellationToken ct)
    {
        var page = await Page("read", ct);
        if (page.ValueKind != JsonValueKind.Object) return "(The page couldn't be read.)";
        var title = page.GetProperty("title").GetString();
        var url = page.GetProperty("url").GetString();
        var body = page.GetProperty("text").GetString();
        var cut = page.GetProperty("cut").GetBoolean();
        var at = page.GetProperty("at").GetString();
        return $"Page: {title}\nAddress: {url}\nScrolled: {at}\n\n{body}{(cut ? "\n(…the page goes on: read_text or scroll for more.)" : "")}";
    }

    /// <summary>
    /// Waits for a page that's still working (a search, a spinner): until the words show, or it's
    /// done and calm. A page that isn't working on anything is given a moment, not the whole time.
    /// False when nothing came of it.
    /// </summary>
    public async Task<bool> WaitFor(string? words, CancellationToken ct, int most = 12000)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string? first = null, last = null;
        long since = 0;
        while (clock.ElapsedMilliseconds < most)
        {
            var now = await Read(ct);
            first ??= now;
            if (now != last) (last, since) = (now, clock.ElapsedMilliseconds);
            if (words is { Length: > 0 } && now.Contains(words, StringComparison.OrdinalIgnoreCase)) return true;
            bool busy = false;
            try { busy = (await Page("busy", ct, 10)).ValueKind == JsonValueKind.True; } catch (BrowserException) { }
            long calm = clock.ElapsedMilliseconds - since;
            if (!busy && now != first && calm >= 300) return words is not { Length: > 0 };
            if (!busy && calm >= 1500) return false;
            await Task.Delay(150, ct);
        }
        return false;
    }

    /// <summary>What an element is (for the safety check before clicking it).</summary>
    public async Task<(string Kind, string Label, bool Sensitive, string FormButtons)?> Describe(int number, CancellationToken ct)
    {
        var info = await Page("describe", ct, 20, number);
        if (info.ValueKind != JsonValueKind.Object) return null;
        return (info.GetProperty("kind").GetString() ?? "", info.GetProperty("label").GetString() ?? "", info.GetProperty("sensitive").GetBoolean(), info.GetProperty("buttons").GetString() ?? "");
    }

    /// <summary>Clicks element number n (scrolled into view first) with a real mouse click.</summary>
    public async Task Click(int number, CancellationToken ct)
    {
        var at = await Page("locate", ct, 20, number);
        if (at.ValueKind != JsonValueKind.Object) throw new BrowserException($"There's no element {number} any more: read the page again.");
        double x = at.GetProperty("x").GetDouble(), y = at.GetProperty("y").GetDouble();
        var before = await Where(ct);
        await Mouse("mouseMoved", x, y, ct);
        await Mouse("mousePressed", x, y, ct);
        await Mouse("mouseReleased", x, y, ct);
        await AfterInput(before, ct);
    }

    Task Mouse(string type, double x, double y, CancellationToken ct) =>
        _bridge.Cdp(Id, "Input.dispatchMouseEvent", new JsonObject
        {
            ["type"] = type,
            ["x"] = x,
            ["y"] = y,
            ["button"] = type == "mouseMoved" ? "none" : "left",
            ["clickCount"] = type == "mouseMoved" ? 0 : 1,
        }, ct);

    /// <summary>Types into element n (replacing what's in it unless told to add). Refuses password, card and code boxes.</summary>
    public async Task Type(int number, string text, bool replace, CancellationToken ct)
    {
        var ready = await Page("prepare", ct, 20, number, replace);
        var said = ready.ValueKind == JsonValueKind.String ? ready.GetString() : "gone";
        if (said == "gone") throw new BrowserException($"There's no element {number} any more: read the page again.");
        if (said == "sensitive") throw new BrowserException("That box is for a password, a card or a one-time code: Shiki never types those. Ask the person to fill it in themselves (your_turn).");
        // Time and date boxes don't take typed text: their value is set (an older extension doesn't know how, and types).
        string picker = "";
        try { picker = (await Page("setPicker", ct, 10, number, text)) is { ValueKind: JsonValueKind.String } p ? p.GetString()! : ""; } catch (BrowserException) { }
        if (picker.StartsWith("bad:")) throw new BrowserException($"This box didn't take that; {picker[5..]}.");
        if (picker.Length > 0) return;
        await _bridge.Cdp(Id, "Input.insertText", new JsonObject { ["text"] = text }, ct);
        // Calendars and search-as-you-type boxes listen for keys, and forget text that came without one: a lone Shift tells them.
        foreach (var kind in new[] { "rawKeyDown", "keyUp" })
            await _bridge.Cdp(Id, "Input.dispatchKeyEvent", new JsonObject { ["type"] = kind, ["key"] = "Shift", ["code"] = "ShiftLeft", ["windowsVirtualKeyCode"] = 16 }, ct);
        await Task.Delay(40, ct);
    }

    /// <summary>Picks an option in a list box (by its text or value).</summary>
    public async Task<string> Choose(int number, string option, CancellationToken ct)
    {
        var result = await Page("choose", ct, 20, number, option);
        try { await Page("quiet", ct, 10, 100, 600); } catch (BrowserException) { }
        return result.ValueKind == JsonValueKind.String ? result.GetString()! : "done";
    }

    static readonly Dictionary<string, (string Code, int Vk)> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Enter"] = ("Enter", 13), ["Tab"] = ("Tab", 9), ["Escape"] = ("Escape", 27), ["Backspace"] = ("Backspace", 8),
        ["Delete"] = ("Delete", 46), ["ArrowDown"] = ("ArrowDown", 40), ["ArrowUp"] = ("ArrowUp", 38), ["ArrowLeft"] = ("ArrowLeft", 37),
        ["ArrowRight"] = ("ArrowRight", 39), ["PageDown"] = ("PageDown", 34), ["PageUp"] = ("PageUp", 33), ["Home"] = ("Home", 36),
        ["End"] = ("End", 35), [" "] = ("Space", 32), ["Space"] = ("Space", 32),
    };

    /// <summary>One key press in the page (Enter, Tab, Escape, the arrows…).</summary>
    public async Task Press(string key, CancellationToken ct)
    {
        if (!Keys.TryGetValue(key, out var k)) throw new BrowserException($"Shiki can press Enter, Tab, Escape, Backspace, Delete, the arrows, PageUp/PageDown, Home, End and Space, not \"{key}\".");
        var name = key == "Space" ? " " : key;
        var before = await Where(ct);
        var down = new JsonObject { ["type"] = "keyDown", ["key"] = name, ["code"] = k.Code, ["windowsVirtualKeyCode"] = k.Vk };
        if (k.Vk == 13) down["text"] = "\r";
        if (k.Vk == 32) down["text"] = " ";
        await _bridge.Cdp(Id, "Input.dispatchKeyEvent", down, ct);
        await _bridge.Cdp(Id, "Input.dispatchKeyEvent", new JsonObject { ["type"] = "keyUp", ["key"] = name, ["code"] = k.Code, ["windowsVirtualKeyCode"] = k.Vk }, ct);
        if (k.Vk == 13) await AfterInput(before, ct);
        else await Task.Delay(60, ct);
    }

    /// <summary>The buttons of the form the keyboard is in (so Enter would press one of them).</summary>
    public async Task<string> FocusedFormButtons(CancellationToken ct)
    {
        var buttons = await Page("formButtons", ct);
        return buttons.ValueKind == JsonValueKind.String ? buttons.GetString()! : "";
    }

    public async Task Scroll(bool down, int? number, CancellationToken ct)
    {
        await Page("scroll", ct, 20, down, number);
        try { await Page("quiet", ct, 10, 120, 700); } catch (BrowserException) { }
    }

    /// <summary>The page's words, plain (for reading results, articles, prices), from this character on.</summary>
    public async Task<string> Text(int from, CancellationToken ct)
    {
        var text = await Page("text", ct);
        var all = text.ValueKind == JsonValueKind.String ? text.GetString() ?? "" : "";
        all = System.Text.RegularExpressions.Regex.Replace(all, @"\n{3,}", "\n\n");
        if (from >= all.Length) return "(That's the end of the page.)";
        const int Most = 12000;
        var piece = all.Substring(from, Math.Min(Most, all.Length - from));
        return from + piece.Length < all.Length ? piece + $"\n(…more from character {from + piece.Length} of {all.Length})" : piece;
    }

    /// <summary>A picture of what the tab shows (JPEG).</summary>
    public async Task<byte[]> Picture(CancellationToken ct)
    {
        var shot = await _bridge.Cdp(Id, "Page.captureScreenshot", new JsonObject { ["format"] = "jpeg", ["quality"] = 60 }, ct);
        return Convert.FromBase64String(shot.GetProperty("data").GetString()!);
    }
}
