using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Shiki.Core;
using Shiki.Core.Ai;
using Shiki.Shell;
using Shiki.UI;
using Shiki.UI.Dashboard;

namespace Shiki;

/// <summary>
/// The one Shiki key (Alt+Space). Pressed: the Shiki bar, with what fits what's on screen first
/// (selected text, selected files, a message box, a web page, a call, a fresh screenshot) and
/// every other thing Shiki does, searchable. Held: talk to the cat, sent when it's let go.
/// </summary>
public partial class App
{
    int _shikiHotkeyId = -1;
    ShikiBar? _bar;
    bool _barOpening;
    // The key is down (held): its repeats aren't new presses.
    bool _keyDown;

    void ShikiKey()
    {
        // Held down, the key repeats; Windows sends each repeat as a new press. One press counts once.
        if (_keyDown) return;
        if (_bar != null) { _bar.Close(); return; }
        if (_barOpening) return;
        _keyDown = true;
        // Alt let go alone would open the app's menu bar: a keystroke in between stops that.
        TypeText.MaskAlt();
        var key = Hotkey.Parse(_settings.ShikiHotkey) is { } hotkey ? System.Windows.Input.KeyInterop.VirtualKeyFromKey(hotkey.Key) : 0;
        var pressed = Stopwatch.StartNew();
        var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        bool talking = false;
        watch.Tick += (_, _) =>
        {
            bool down = key != 0 && TypeText.Down(key);
            if (!talking && down && pressed.ElapsedMilliseconds >= 380)
            {
                // Held: talk (the small voice pill above the cat), until it's let go.
                talking = true;
                Log.Info("Shiki key held: listening");
                if (!Chat.Busy && _voice is not { Active: true } && ShowVoicePill())
                {
                    Voice.Held = true;
                    _ = Voice.Listen();
                }
                return;
            }
            if (down) return;
            watch.Stop();
            _keyDown = false;
            if (talking)
            {
                if (_voice is { Active: true } voice)
                {
                    voice.Held = false;
                    Log.Info("Shiki key let go: sending what was heard");
                    voice.Finish();
                }
                return;
            }
            // A press: the bar.
            _ = OpenBar();
        };
        watch.Start();
    }

    async Task OpenBar()
    {
        _barOpening = true;
        try
        {
            await TypeText.WaitForModifiersUp();
            var now = await ScreenNow.Read();
            Log.Info($"Shiki bar: {now.AppName}{(now.SelectedText != null ? $", {now.SelectedText.Length} characters selected" : "")}{(now.Files != null ? $", {now.Files.Count} files" : "")}{(now.Dialog ? ", a message box" : "")}{(now.WebPage ? ", a web page" : "")}");
            ShowBar(now);
        }
        catch (Exception ex) { Log.Error("Opening the Shiki bar", ex); }
        finally { _barOpening = false; }
    }

    void ShowBar(ScreenNow now, string? typed = null)
    {
        _menu?.CloseAnimated();
        var palette = (_settings.DashboardDark ?? DashPalette.WindowsIsDark()) ? DashPalette.Night : DashPalette.Light;
        var bar = _bar = new ShikiBar(palette, CatSprites.Head(Skin), CatName, _settings.ShikiHotkey, BarContextFor(now), BarActions(now),
            text => AskFromBar(text, now),
            TalkFromBar);
        bar.Closed += (_, _) => { if (_bar == bar) _bar = null; };
        // It pops up from the cat.
        bar.Place(BubbleSpot(null));
        bar.Show();
        NativeMethods.ForceForeground(new System.Windows.Interop.WindowInteropHelper(bar).Handle);
        bar.Activate();
        if (typed != null) bar.Type(typed);
    }

    /// <summary>Talk: the small voice pill above the cat, listening.</summary>
    void TalkFromBar()
    {
        if (Chat.Busy || _voice is { Active: true }) return;
        if (ShowVoicePill()) _ = Voice.Listen();
    }

    /// <summary>Typed something to the cat: the chat, with the files that were selected (if any) as what "these" means.</summary>
    void AskFromBar(string text, ScreenNow now)
    {
        if (now.Files is { Count: > 0 } files) Chat.NextScreen = new ScreenContext(Path.GetDirectoryName(files[0]), files);
        ShowAskBubble(text);
    }

    /// <summary>Back to the window that was in front, then do it (for things that act on that window).</summary>
    void InWindow(ScreenNow now, Action act)
    {
        if (now.Window != IntPtr.Zero && NativeMethods.IsWindow(now.Window)) NativeMethods.ForceForeground(now.Window);
        Dispatcher.BeginInvoke(act, DispatcherPriority.Background);
    }

    /// <summary>What fits what's on screen, first.</summary>
    BarContext? BarContextFor(ScreenNow now)
    {
        if (now.SelectedText is { } text)
        {
            BarAction W(string title, string glyph, WriteAsk ask) => new(title, glyph, () => StartWriting(ask, target: now.Window, preread: text));
            return new BarContext($"Selected text in {now.AppName}", null,
            [
                W("Fix", "\uE8FB", WriteAsk.Fix),
                W("Shorter", "\uE8C5", WriteAsk.Shorter),
                W("Translate", "\uE8C1", WriteAsk.English),
                W("Reply", "\uE97A", WriteAsk.Reply),
            ]);
        }
        if (now.Files is { Count: > 0 } files)
        {
            var expanded = FileList.Expand(files);
            var offered = ActionCatalog.For(expanded);
            // The handiest few first: compress and PDF ones, then the rest of the tools.
            var picks = offered.OrderBy(a => a.Id.Contains("compress") ? 0 : a.Id.EndsWith("-pdf") || a.Id == "doc-pdf" ? 1 : a.Group == ActionGroup.Tool ? 2 : 3).Take(2).ToList();
            var chips = new List<BarAction>();
            foreach (var a in picks) chips.Add(new(a.Group == ActionGroup.Format ? $"To {a.Short}" : a.Short, a.Glyph ?? "\uE8B7", () => StartForCat(a, expanded.ToList(), out _)));
            chips.Add(new("Convert…", "\uE895", () => { NativeMethods.GetCursorPos(out var c); ShowWheel(expanded, new Point(c.X, c.Y)); }));
            return new BarContext(files.Count == 1 ? $"Selected: {Path.GetFileName(files[0])}" : $"{files.Count} files selected", null, chips);
        }
        if (now.Dialog)
            return new BarContext("A message on screen", null,
            [
                new("Explain it", "\uE946", () => InWindow(now, ExplainError)),
            ]);
        if (_offeredShot != null && !ShotStack.Collecting && DateTime.Now - _offeredAt < TimeSpan.FromMinutes(3))
            return new BarContext("You just took a screenshot", null,
            [
                new("Collect more", "\uE710", CollectShots),
                .. (now.WebPage ? [new BarAction("Capture page", "\uE7B5", () => { _shotWindow = PageCapture.PageWindow(now.Window); InWindow(now, () => _ = CaptureWholePage()); })] : Array.Empty<BarAction>()),
            ]);
        if (now.WebPage)
            return new BarContext($"This page in {now.AppName}", null,
            [
                new("Summarise", "\uE8FD", () => InWindow(now, () => ShowAskBubble("Summarise the web page in front of me in a few lines."))),
                new("Capture page", "\uE7B5", () => { _shotWindow = PageCapture.PageWindow(now.Window); InWindow(now, () => _ = CaptureWholePage()); }),
            ]);
        if (_meeting != null)
            return new BarContext("Meeting notes are on", null, [new("Stop notes", "\uE71A", ToggleNotes)]);
        if (_calls?.InCall is { } call)
            return new BarContext($"In a call ({call})", null, [new("Take notes", "\uE70B", ToggleNotes)]);
        if (ShotStack.Collecting)
            return new BarContext($"{ShotStack.Shots.Count} screenshots collected", null,
            [
                new("Paste all", "\uE77F", () => _ = PasteAllShots()),
                new("As one", "\uE7C5", () => _ = PasteShotsAsOne()),
                new("Clear", "\uE74D", () => { ShotStack.Clear(); _offeredShot = null; _shotTray?.Vanish(); }),
            ]);
        // Nothing in particular: the screen tools.
        return new BarContext("Quick tools", null,
        [
            new("Snip", "\uE7C5", StartSnip),
            new("Point and ask", "\uE7C9", () => StartPaw()),
            new(_recording != null ? "Stop recording" : "Record", "\uE714", StartRecording),
            new("Colour", "\uE790", StartColourPicker),
        ]);
    }

    /// <summary>Everything Shiki does, for the list (found by name or by the words in Keywords).</summary>
    List<BarAction> BarActions(ScreenNow now)
    {
        var list = new List<BarAction>
        {
            new($"Talk to {CatName}", "\uE720", TalkFromBar, "voice speak mic say", $"or hold {_settings.ShikiHotkey}"),
            new(_handsFree != null ? "Stop hands-free" : "Go hands-free", "\uE720", ToggleHandsFree, "hands free handsfree voice control listen always skydive talk", _settings.HandsFreeHotkey),
            new("Snip the screen", "\uE7C5", StartSnip, "screenshot cut capture crop picture"),
            new("Point and ask", "\uE7C9", () => StartPaw(), "paw explain what is this screen area look"),
            new("What's this error?", "\uE946", () => InWindow(now, ExplainError), "error message explain problem window help"),
            new(_recording != null ? "Stop recording" : "Record the screen", "\uE714", StartRecording, "video screen recording capture"),
            new("Pick a colour", "\uE790", StartColourPicker, "color colour hex eyedropper"),
            new("Writing help", "\uE8FB", () => StartWriting(target: now.Window, preread: now.SelectedText), "fix grammar spelling shorter polite translate reply rewrite text"),
            new("Type by voice (dictation)", "\uE720", () => InWindow(now, Dictate), "dictate dictation type voice speech to text"),
            new(_meeting != null ? "Stop meeting notes" : "Take meeting notes", "\uE70B", ToggleNotes, "meeting call notes minutes record zoom teams meet"),
            new("Convert files…", "\uE895", ChooseFilesToConvert, "convert compress pdf jpg png mp4 mp3 resize size shrink file"),
            new("Paste onto the cat", "\uE77F", PasteToCat, "clipboard paste copied picture"),
            new("Make a QR code", "\uED14", () => ShowQr(""), "qr code link"),
            new(_captions != null ? "Turn off live captions" : "Live captions", "\uED1E", () => { if (_captions != null) StopCaptions(); else StartCaptions(null); }, "captions subtitles translate audio"),
            new("Connect my phone", "\uE8EA", () => ShowPhoneConnect(), "phone iphone android photos transfer pair"),
            new("Recordings", "\uE714", () => ShowDashboard(DashPage.Recordings), "recordings videos screen recording saved"),
            new("Free up disk space", "\uEDA2", () => ShowDashboard(DashPage.Disk), "disk full space clean cleanup storage delete temporary cache recycle bin c drive"),
            new("Photos from my phone", "\uE91B", () => ShowDashboard(DashPage.Phone), "phone gallery photos videos"),
            new("Connect my browser", "\uE774", ShowBrowserSetup, "chrome edge extension browser web"),
            new("My tasks", "\uE73A", () => ShowDashboard(DashPage.Tasks), "todo tasks reminders list"),
            new("Meetings", "\uE77B", () => ShowDashboard(DashPage.Meetings), "meeting notes summaries"),
            new("History", "\uE81C", () => ShowDashboard(DashPage.History), "recent done converted files history"),
            new("What can it do?", "\uE897", () => ShowDashboard(DashPage.Skills), "help skills commands examples"),
            new("Open Shiki", "\uE80F", () => ShowDashboard(DashPage.Home), "home dashboard"),
            new("Settings", "\uE713", ShowSettings, "settings options preferences keys shortcut"),
        };
        if (now.WebPage) list.Insert(1, new("Capture the whole page", "\uE7B5", () => { _shotWindow = PageCapture.PageWindow(now.Window); InWindow(now, () => _ = CaptureWholePage()); }, "screenshot page scroll long"));
        if (ShotStack.Collecting) list.Insert(1, new("Paste all screenshots", "\uE77F", () => _ = PasteAllShots(), "screenshots pile paste"));
        return list;
    }

    /// <summary>Convert without File Explorer: pick files, then the wheel.</summary>
    void ChooseFilesToConvert()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Pick files to convert" };
        if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0) return;
        NativeMethods.GetCursorPos(out var cursor);
        ShowWheel(FileList.Expand(dialog.FileNames), new Point(cursor.X, cursor.Y));
    }

    /// <summary>Dev verbs for the bar. True when handled.</summary>
    bool HandleBarVerb(string[] args)
    {
        switch (args[0])
        {
            case "route-test":
            {
                // Dev aid: which phrases take the fast route to the web agent (nothing is run).
                string[] phrases = ["find the cheapest wireless earbuds under 2000 on flipkart", "go to wikipedia and tell me the population of pune", "go to httpbin.org/forms/post and fill in the form for riya",
                    "compare the iphone 16 and pixel 10 prices on amazon", "search youtube for lofi music", "open flipkart", "book a bus to goa on redbus", "email the invoice to riya",
                    "send the photos to mummy on whatsapp", "what's the weather in pune", "order a pizza on zomato", "check my github notifications", "play seedhe maut", "delete my old amazon address", "find the cheapest book in the travel category on books.toscrape.com", "text riya the top story on hacker news", "share the cheapest flipkart earbuds with rahul", "order by price on amazon and tell me the cheapest kettle", "order me a kettle from amazon"];
                foreach (var p in phrases)
                {
                    var w = Core.Voice.WakeMatcher.Normalize(p);
                    Log.Info($"route-test \"{p}\": {(WebTask(p, w) != null ? "FAST (web agent at once)" : "usual way")}");
                }
                return true;
            }
            case "speed-test":
                // Dev aid: the standard web tasks, each timed, to speed-tests\results.csv (label after the verb).
                _ = RunSpeedTest(args.Length > 1 ? string.Join(" ", args[1..]) : "run");
                return true;
            case "bar":
                // Dev aid: the bar for whatever is in front now (as if the key was pressed).
                EnterBuddyMode();
                _ = OpenBar();
                return true;
            case "snapshot-bar" when args.Length >= 3:
            {
                // Dev aid: the bar drawn off screen for a made-up screen ("text", "files", "dialog", "page", "none"), optionally with typed words.
                var kind = args[2];
                var fake = new ScreenNow(IntPtr.Zero, kind == "page" ? "Cheapest buses from Bangalore to Goa - redBus" : "Untitled", kind == "page" ? "chrome" : kind == "text" ? "WhatsApp" : "explorer",
                    kind == "text" ? "hey can u send me the notes from todays class, i forgot to write them" : null,
                    kind == "files" ? Directory.GetFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "From phone"), "*.JPG").Take(2).ToList() : null,
                    kind == "dialog", kind == "dialog" ? "The file couldn't be saved because the disk is full." : null, kind == "page");
                var palette = (_settings.DashboardDark ?? DashPalette.WindowsIsDark()) ? DashPalette.Night : DashPalette.Light;
                var bar = new ShikiBar(palette, CatSprites.Head(Skin), CatName, _settings.ShikiHotkey, BarContextFor(fake), BarActions(fake), _ => { }, () => { });
                if (args.Length > 3) bar.Type(string.Join(" ", args[3..]));
                UI.Dashboard.DashboardWindow.SaveElement(bar.Card(), ShikiBar.CardWidth + 36, args[1]);
                bar.Close();
                return true;
            }
        }
        return false;
    }
}
