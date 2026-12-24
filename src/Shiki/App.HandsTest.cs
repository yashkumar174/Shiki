using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Shiki.Core;
using Shiki.Core.Ai;
using Shiki.Shell;
using Shiki.UI;

namespace Shiki;

/// <summary>Dev aids: does it use any app when asked, straight away, and does it draw well? The real mouse and keyboard are never used.</summary>
public partial class App
{
    /// <summary>Paths, the pace of a line, and where the mouse lands. No Claude.</summary>
    static void StrokesTest()
    {
        int ok = 0, bad = 0;
        void Check(string what, bool right, string? detail = null)
        {
            if (right) ok++; else bad++;
            Log.Info($"strokes-test {(right ? "ok  " : "FAILED")} {what}{(detail != null ? $" ({detail})" : "")}");
        }
        List<List<(double X, double Y)>> Read(params string[] paths) => SvgStrokes.Read(paths, 0, 0, 1000, 700);
        bool Refused(params string[] paths) { try { Read(paths); return false; } catch (ArgumentException) { return true; } }

        var line = Read("M 10 20 L 110 20");
        Check("a line", line is [[(10, 20), (110, 20)]]);
        var circle = Read("M 300 200 A 50 50 0 1 1 300 300 A 50 50 0 1 1 300 200 Z")[0];
        var off = circle.Max(p => Math.Abs(Math.Sqrt(Math.Pow(p.X - 300, 2) + Math.Pow(p.Y - 250, 2)) - 50));
        Check("a circle is round", circle.Count > 20 && off < 0.6, $"{circle.Count} points, off by {off:0.00}");
        Check("Z closes the shape", Read("M 0 0 L 100 0 L 100 100 Z")[0] is var tri && tri[0] == tri[^1] && tri.Count == 4);
        Check("two parts of a path are two lines", Read("M 0 0 L 10 0 M 50 50 L 60 50").Count == 2);
        Check("curves of every kind", Read("M10 10 C 20 20, 40 20, 50 10 S 80 0 90 10", "M10 80 Q 95 10 180 80 T 340 80", "m 5 5 h 20 v 30 h -20 z").Count == 3);
        Check("nothing leaves the canvas", Read("M -500 -500 L 5000 5000").SelectMany(s => s).All(p => p.X is >= 0 and <= 1000 && p.Y is >= 0 and <= 700));
        Check("nonsense is refused", Refused("draw a cat") && Refused("") && Refused("M 1 1 L nope"));
        Check("one bad path stops them all", Refused("M 0 0 L 10 10", "oops"));

        var paced = RealScreen.Pace([(0, 0), (500, 0), (500, 300)]);
        double longest = paced.Zip(paced.Skip(1)).Max(p => Math.Sqrt(Math.Pow(p.Second.X - p.First.X, 2) + Math.Pow(p.Second.Y - p.First.Y, 2)));
        Check("a line goes in short steps", longest <= 12.01 && paced.Contains((500, 0)) && paced[^1] == (500, 300), $"longest {longest:0.0}");
        Check("a dot is one point", RealScreen.Pace([(5, 5)]).Count == 1);
        foreach (var all in new[] { new System.Drawing.Rectangle(0, 0, 1920, 1080), new System.Drawing.Rectangle(-1366, -200, 3286, 1280), new System.Drawing.Rectangle(0, 0, 3840, 2160) })
        {
            // Windows turns it back into a pixel this way.
            bool exact = true;
            for (int x = all.Left; x < all.Right; x++) exact &= (int)((long)RealScreen.Absolute(x, all.Top, all).X * all.Width / 65536) + all.Left == x;
            for (int y = all.Top; y < all.Bottom; y++) exact &= (int)((long)RealScreen.Absolute(all.Left, y, all).Y * all.Height / 65536) + all.Top == y;
            Check($"the mouse lands on the exact pixel, {all.Width} x {all.Height}", exact);
        }

        foreach (var task in new[] { "In Notepad, make a new tab and write \"Passbook\".", "In Paint, draw a big red house.", "In Notepad, type: \"Please send the report and delete the old one\".", "In Word, delete the second paragraph and add a heading \"Order now\".",
            "In Notepad, write a formal leave message to my manager.", "In Excel, remove the empty rows and add a total in cell B10.", "In Paint, don't delete the drawing; change the roof to blue.", "In Notepad, type the shopping list, leaving the file unsaved; nothing is sent or deleted." })
            Check($"no card: {task}", !CatChat.RiskyInApp(task));
        foreach (var task in new[] { "In Outlook, reply to Rahul and send it.", "In Teams, send \"hello\" to Riya.", "In Word, share the document with Rahul.", "In File Explorer, delete the folder Old.", "In Word, email the document to Riya.", "In the Store app, buy the game." })
            Check($"a card: {task}", CatChat.RiskyInApp(task));
        Log.Info($"strokes-test: {ok} ok, {bad} failed");
    }

    /// <summary>
    /// The real chat, asked for things in apps: it has to start them at once (the hands only note it).
    /// Uses a little Claude credit. A group name runs only that group.
    /// </summary>
    static async Task ActsTest(string? only)
    {
        // Who's in front, what's said, and a word the task has to have ("?": it should ask what; "-": not a task for the hands).
        (string Group, string? App, string Said, string Has)[] all =
        [
            ("write", "Notepad", "Make a new tab and write \"Passbook\".", "passbook"),
            ("write", "Notepad", "write a short poem about rain here", "rain"),
            ("write", null, "open notepad and type my shopping list: milk, eggs and bread", "milk"),
            ("write", "Notepad", "can you write something on my notepad about cricket", "cricket"),
            ("draw", "Paint", "Can you draw here?", "?"),
            ("draw", "Paint", "draw a house", "house"),
            ("draw", "Paint", "can you draw a cat in it", "cat"),
            ("draw", null, "Open Paint and draw a sunset with two mountains", "mountain"),
            ("draw", "Paint", "draw something nice", ""),
            ("apps", "Excel", "put the months in the first column and make them bold", "month"),
            ("apps", "Word", "make the heading bigger and centre it", "heading"),
            ("apps", "Calculator", "press 45 times 12 on this", "calculator"),
            ("apps", "Notepad", "select everything and copy it", ""),
            ("apps", "Spotify", "turn volume down to 20", "-"),
            ("apps", "Settings", "can you turn on night light for me", "night light"),
        ];
        int ok = 0, bad = 0;
        await Task.WhenAll(all.Where(a => only == null || a.Group == only).Select(async a =>
        {
            var started = new List<string>();
            var opened = new List<string>();
            var chat = TestChat(started, () => a.App, opened);
            var clock = Stopwatch.StartNew();
            var send = chat.Send(a.Said);
            while (!send.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(45) && !chat.Items.OfType<PlanItem>().Any(p => p.State == PlanState.Waiting)) await Task.Delay(100);
            var says = string.Join(" ", chat.Items.OfType<CatSaid>().Select(c => c.Text)).Replace("\n", " ");
            bool card = chat.Items.OfType<PlanItem>().Any(p => p.State == PlanState.Waiting);
            bool cant = System.Text.RegularExpressions.Regex.IsMatch(says, @"\b(can.?t|cannot|unable|only open|want me to|would you like|shall i\b(?! draw))", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            bool right = !card && !cant && send.IsCompleted && a.Has switch
            {
                "?" => started.Count == 0 && says.Contains('?'),
                "-" => started.Count == 0,
                _ => started.Count == 1 && started[0].Contains(a.Has, StringComparison.OrdinalIgnoreCase) && opened.Count == 0,
            };
            if (right) ok++; else bad++;
            Log.Info($"acts-test {(right ? "ok  " : "FAILED")} [{a.App ?? "desktop"}] \"{a.Said}\" ({clock.Elapsed.TotalSeconds:0.0} s){(card ? " CARD" : "")}{(opened.Count > 0 ? $" opened {string.Join(",", opened)}" : "")} | card: {string.Join(" / ", chat.Items.OfType<PlanItem>().Select(p => p.Summary + ": " + p.More))} | task: {string.Join(" || ", started)} | says: {says}");
        }));
        Log.Info($"acts-test: {ok} ok, {bad} failed");
    }

    /// <summary>The real Paint, opened and closed here: its canvas is found, and its tools and colours do switch. No mouse, no keyboard, no Claude.</summary>
    static async Task PaintTest()
    {
        int ok = 0, bad = 0;
        void Check(string what, bool right, string? detail = null)
        {
            if (right) ok++; else bad++;
            Log.Info($"paint-test {(right ? "ok  " : "FAILED")} {what}{(detail != null ? $" ({detail})" : "")}");
        }
        if (Process.GetProcessesByName("mspaint").Length > 0) { Log.Info("paint-test: Paint is already open, left alone"); return; }
        using var started = Process.Start(new ProcessStartInfo("mspaint") { UseShellExecute = true });
        Process? paint = null;
        try
        {
            for (int i = 0; i < 60 && paint is not { MainWindowHandle: not 0 }; i++) { await Task.Delay(150); paint = Process.GetProcessesByName("mspaint").FirstOrDefault(); }
            if (paint is not { MainWindowHandle: not 0 }) { Log.Info("paint-test FAILED Paint didn't open"); return; }
            // One to look with (it knows the screen's size), one to press with (it has no mouse to fall back on).
            var look = new AppWindow(new RealScreen(), paint.MainWindowHandle);
            var hands = new AppWindow(null, paint.MainWindowHandle);
            var list = await look.Read(default);
            for (int i = 0; i < 20 && !list.Contains("The canvas is at"); i++) { await Task.Delay(200); list = await look.Read(default); }
            var at = System.Text.RegularExpressions.Regex.Match(list, @"The canvas is at \[.*").Value;
            Check("it says where the canvas is", at.Length > 0, at);
            Check("nothing is cut from the list", !list.Contains("more not listed"), $"{list.Length} characters");
            Check("the app's name", ScreenNow.NameOf("mspaint") == "Paint" && AppWindow.FrontApp() is { Length: > 0 });
            await hands.Read(default);
            async Task Press(string name, string expect)
            {
                var now = await hands.Read(default);
                var n = System.Text.RegularExpressions.Regex.Match(now, @"\[(\d+)\] [a-z ]+ """ + System.Text.RegularExpressions.Regex.Escape(name) + "\"");
                if (!n.Success) { Check($"\"{name}\" is listed", false); return; }
                var said = await hands.Click(int.Parse(n.Groups[1].Value), "press", default);
                await Task.Delay(250);
                var after = await look.Read(default);
                // Switching shows a moment later.
                for (int i = 0; i < 8 && !after.Contains(expect); i++) { await Task.Delay(150); after = await look.Read(default); }
                Check($"{name}: {expect}", after.Contains(expect), said + " " + System.Text.RegularExpressions.Regex.Match(after, @"\(Using [^)]*\)").Value);
            }
            await Press("Red", "\"Color 1: Red\"");
            await Press("Fill", "Using Fill with color tool");
            await Press("Fill", "Using Fill with color tool");
            await Press("Green", "\"Color 1: Green\"");
            await Press("Brushes", "Using Brush tool");
            await Press("Pencil", "Using Pencil tool");
            await Press("Brushes", "Using Brush tool");
        }
        catch (Exception ex) { bad++; Log.Error("paint-test", ex); }
        finally { try { paint?.Kill(); } catch (Exception) { } paint?.Dispose(); }
        Log.Info($"paint-test: {ok} ok, {bad} failed");
    }

    /// <summary>The agent on a pretend Paint; the picture it made is saved to look at. Uses Claude credit.</summary>
    async Task DrawTest(string file, string task)
    {
        if (ClaudeKey.ForTests() is not { } key) { Log.Info("draw-test: no key"); return; }
        var paint = new PaintSandbox();
        var (window, handle) = Practice("Practice canvas", paint.Root, 1300, 840);
        await Task.Delay(400);
        var agent = new ComputerAgent(paint, q => { Log.Info($"draw-test: ASKED {q.Question}"); return Task.FromResult(false); }, _ => "Opened.", _ => "Opened.", new AppWindow(null, handle)) { AlwaysCanvas = true };
        var clock = Stopwatch.StartNew();
        try
        {
            var summary = await agent.Run(task, key);
            File.WriteAllBytes(file, paint.Screenshot());
            Log.Info($"draw-test \"{task}\": {clock.Elapsed.TotalSeconds:0.0} s, {agent.Turns} turns, {agent.Pictures} pictures, {paint.Lines} lines, {paint.Fills} fills, colours {string.Join(", ", paint.Used)}, ${agent.Cost:0.000}{(paint.Misused is { } m ? $", MISUSED: {m}" : "")}; {summary}");
        }
        catch (Exception ex) { Log.Error("draw-test failed", ex); }
        finally { window.Close(); }
    }
}
