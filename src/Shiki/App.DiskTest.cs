using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Shiki.Core;
using Shiki.Core.Ai;
using Shiki.UI.Dashboard;

namespace Shiki;

/// <summary>
/// Dev aid: the disk clean-up on made-up folders with traps in them ("--agent-test disk"), a
/// read-only look at the real disk ("disk-look"), and pictures of the page ("disk-page folder").
/// </summary>
public partial class App
{
    static void DiskTest()
    {
        int ok = 0, bad = 0;
        void Check(string what, bool good, string? seen = null)
        {
            if (good) ok++; else bad++;
            Log.Info($"disk-test {(good ? "ok  " : "FAILED")} {what}{(good || seen == null ? "" : $": {seen}")}");
        }
        var top = Path.Combine(Path.GetTempPath(), $"shiki-disk-{Guid.NewGuid():N}");
        var home = Path.Combine(top, "home");
        var local = Path.Combine(home, "AppData", "Local");
        var temp = Path.Combine(local, "Temp");
        var at = new DiskCare.Places(home, local, temp);
        var old = DateTime.Now.AddDays(-30);
        string Put(string path, DateTime? when = null, int size = 1000)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[size]);
            File.SetLastWriteTime(path, when ?? old);
            File.SetCreationTime(path, when ?? old);
            return path;
        }
        void Age(string folder)
        {
            foreach (var d in Directory.GetDirectories(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }).Append(folder))
            {
                Directory.SetCreationTime(d, old);
                Directory.SetLastWriteTime(d, old);
            }
        }
        void Link(string from, string to)
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{from}\" \"{to}\"") { CreateNoWindow = true, UseShellExecute = false })!;
            p.WaitForExit();
        }
        Process? portable = null;
        FileStream? open = null, openCache = null;
        try
        {
            // ---- Things that may go ----
            var oldTemp = Put(Path.Combine(temp, "setup", "deep", "part.bin"));
            var loose = Put(Path.Combine(temp, "loose.tmp"));
            var dump = Put(Path.Combine(local, "CrashDumps", "app.dmp"));
            var npm = Put(Path.Combine(local, "npm-cache", "_cacache", "content", "ab", "package"), size: 5000);
            File.SetAttributes(npm, FileAttributes.ReadOnly);
            var chrome = Put(Path.Combine(local, "Google", "Chrome", "User Data", "Profile 1", "Cache", "data"), DateTime.Now);

            // ---- Things that must stay ----
            var mine = Put(Path.Combine(top, "outside", "wedding.jpg"));
            var document = Put(Path.Combine(home, "Documents", "thesis.docx"));
            var download = Put(Path.Combine(home, "Downloads", "invoice.pdf"));
            var cookies = Put(Path.Combine(local, "Google", "Chrome", "User Data", "Profile 1", "Cookies"));
            var npx = Put(Path.Combine(local, "npm-cache", "_npx", "tool.js"));
            var fresh = Put(Path.Combine(temp, "today", "new.bin"), DateTime.Now);
            var mixed = Put(Path.Combine(temp, "mixed", "old.bin"));
            var mixedNew = Put(Path.Combine(temp, "mixed", "deep", "new.bin"), DateTime.Now);
            var unpacked = Put(Path.Combine(temp, "unpacked.bin"));
            File.SetCreationTime(unpacked, DateTime.Now);
            var essay = Put(Path.Combine(temp, "essay.docx"));
            var attachment = Put(Path.Combine(temp, "mail", "budget.xlsx"));
            var beside = Put(Path.Combine(temp, "mail", "beside.bin"));
            var held = Put(Path.Combine(temp, "held", "open.bin"));
            var heldToo = Put(Path.Combine(temp, "held", "closed.bin"));
            var linkedNear = Put(Path.Combine(temp, "linked", "near.bin"));
            Link(Path.Combine(temp, "linked", "away"), Path.Combine(top, "outside"));
            Link(Path.Combine(temp, "straight"), Path.Combine(top, "outside"));
            Link(Path.Combine(local, "npm-cache", "_cacache", "away"), Path.Combine(top, "outside"));
            // The whole pip cache moved elsewhere with a link: that's the person's arrangement.
            var moved = Put(Path.Combine(top, "elsewhere", "cache", "wheel.whl"));
            Link(Path.Combine(local, "pip"), Path.Combine(top, "elsewhere"));
            var freshNpm = Put(Path.Combine(local, "npm-cache", "_cacache", "content", "cd", "now"), DateTime.Now);
            var heldNpm = Put(Path.Combine(local, "npm-cache", "_cacache", "content", "ef", "busy"));
            var tool = Path.Combine(temp, "portable", "ping.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(tool)!);
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), tool);
            File.SetCreationTime(tool, old);
            File.SetLastWriteTime(tool, old);
            var toolData = Put(Path.Combine(temp, "portable", "data.bin"));
            Age(temp);
            Directory.SetLastWriteTime(Path.Combine(temp, "today"), DateTime.Now);
            portable = Process.Start(new ProcessStartInfo(tool, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false });
            open = new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read);
            openCache = new FileStream(heldNpm, FileMode.Open, FileAccess.Read, FileShare.Read);

            // ---- Looking changes nothing ----
            int before = Directory.GetFiles(top, "*", SearchOption.AllDirectories).Length;
            var found = DiskCare.Scan(at, default, running: _ => true);
            Check("looking deletes nothing", Directory.GetFiles(top, "*", SearchOption.AllDirectories).Length == before);
            Check("Chrome open: it waits", found.First(f => f.Spot.Id == "chrome").Blocked?.Contains("Close Chrome") == true);
            Check("the Recycle Bin is never ticked by itself", DiskCare.Spots(at).Where(s => !s.Ticked).Select(s => s.Id).SequenceEqual(["bin"]));
            Check("a linked cache isn't counted", found.All(f => f.Spot.Id != "pip"));
            var npmFound = found.First(f => f.Spot.Id == "npm");
            Check("only old cache files count", npmFound is { Bytes: 6000, Count: 2 }, $"{npmFound.Bytes} in {npmFound.Count}");

            // ---- Never this on the real bin: only these made-up places ----
            var ids = DiskCare.Spots(at).Where(s => s.Way != DiskCare.Way.Bin).Select(s => s.Id).ToList();
            DiskCare.Clean(at, ["chrome"], null, default, running: _ => true);
            Check("Chrome open: its files stay", File.Exists(chrome));
            var outcome = DiskCare.Clean(at, ids, null, default, running: _ => false);

            foreach (var (name, path) in new[] { ("an old temporary folder", oldTemp), ("an old loose file", loose), ("a crash report", dump), ("a read-only cache file", npm), ("Chrome's saved pages, once it's closed", chrome) })
                Check($"gone: {name}", !File.Exists(path));
            Check("gone: the emptied folder too", !Directory.Exists(Path.Combine(temp, "setup")));
            Check("the places themselves stay", Directory.Exists(temp) && Directory.Exists(Path.Combine(local, "npm-cache", "_cacache")));
            foreach (var (name, path) in new[]
            {
                ("a photo behind a link", mine), ("a document", document), ("a download", download), ("Chrome's sign-ins", cookies), ("npx tools", npx),
                ("today's temporary file", fresh), ("an old file beside a new one", mixed), ("that new one", mixedNew), ("an old file that arrived today", unpacked),
                ("a Word file left in Temp", essay), ("an Excel file in a Temp folder", attachment), ("and what's beside it", beside),
                ("an open file", held), ("and the rest of its folder", heldToo), ("a folder with a link in it", linkedNear), ("a cache moved elsewhere", moved),
                ("a fresh cache file", freshNpm), ("an open cache file", heldNpm), ("a running program", tool), ("and its files", toolData),
            })
                Check($"stays: {name}", File.Exists(path));
            Check("no half-deleted folder is left", Directory.GetDirectories(temp, "shiki-clean-*").Length == 0);
            Check("it counts what really went", outcome.Bytes == 1000 + 1000 + 1000 + 5000 + 1000 && outcome.Count == 5, $"{outcome.Bytes} in {outcome.Count}");
            Check("and what stayed because it's open", outcome.Skipped == 2, outcome.Skipped.ToString());
            Check("a second go finds nothing more", DiskCare.Clean(at, ids, null, default, running: _ => false).Bytes == 0);

            // ---- The last guard ----
            Check("refused: the whole app data folder", !DiskCare.Allowed(local, at));
            Check("refused: the home folder", !DiskCare.Allowed(home, at));
            Check("refused: Downloads", !DiskCare.Allowed(Path.Combine(home, "Downloads"), at));
            Check("refused: up and out with ..", !DiskCare.Allowed(Path.Combine(temp, "..", "..", "..", "Documents"), at));
            Check("refused: a drive", !DiskCare.Allowed("C:\\", at));
            Check("refused: a folder with a similar name", !DiskCare.Allowed(local + "Other", at));

            Check("low: 8 GB of 237", DiskCare.Low(8L << 30, 237L << 30));
            Check("fine: 16.7 GB of 237", !DiskCare.Low((long)(16.7 * (1L << 30)), 237L << 30));
            Check("low: 20 GB of 1 TB", DiskCare.Low(20L << 30, 1000L << 30));
            Check("fine: 30 GB of 1 TB", !DiskCare.Low(30L << 30, 1000L << 30));
        }
        catch (Exception ex) { Check("ran to the end", false, ex.ToString()); }
        finally
        {
            open?.Dispose();
            openCache?.Dispose();
            try { portable?.Kill(); portable?.WaitForExit(3000); } catch (InvalidOperationException) { }
            // The links go first, as links, so nothing behind them is touched.
            foreach (var link in new[] { Path.Combine(temp, "linked", "away"), Path.Combine(temp, "straight"), Path.Combine(local, "npm-cache", "_cacache", "away"), Path.Combine(local, "pip") })
                if (Directory.Exists(link) && new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(link, false);
            try { Directory.Delete(top, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Info("disk-test: left " + top); }
        }
        Log.Info($"disk-test done: {ok} ok, {bad} failed");
    }

    /// <summary>What it would offer on this PC. Deletes nothing.</summary>
    static async Task DiskLook()
    {
        var at = DiskCare.Places.Real;
        var clock = Stopwatch.StartNew();
        var found = await Task.Run(() => DiskCare.Scan(at, default));
        Log.Info($"disk-look: scanned in {clock.Elapsed.TotalSeconds:0.0} s; {FileChores.Size(DiskCare.Room().Free)} free");
        foreach (var f in found) Log.Info($"disk-look: {f.Spot.Id} {FileChores.Size(f.Bytes)} in {f.Count:N0} files, ticked {f.Spot.Ticked}{(f.Blocked != null ? ", " + f.Blocked : "")}");
        clock.Restart();
        var big = await Task.Run(() => DiskCare.Big(at, default));
        Log.Info($"disk-look: {big.Count} big things in {clock.Elapsed.TotalSeconds:0.0} s: {string.Join(", ", big.Select(b => FileChores.Size(b.Bytes)))}");
        clock.Restart();
        var report = await Task.Run(() => FileChores.DiskReport(default));
        Log.Info($"disk-look: report's bin line: {report.Split('\n').FirstOrDefault(l => l.Contains("Recycle Bin"))?.Trim() ?? "none"} ({clock.Elapsed.TotalSeconds:0.0} s)");
    }

    /// <summary>
    /// A chat of its own (not saved, its hands tied) asked in plain words: does the clean-up card
    /// come up? Its button is never pressed, so nothing is deleted.
    /// </summary>
    static async Task DiskAsk(string words, bool onWeb = false)
    {
        var chat = new CatChat(new CatHands
        {
            Start = (BroAction _, List<string> _, out bool opened) => { opened = false; return null; },
            Reveal = _ => { },
            Open = _ => { },
            UseTool = (_, _) => false,
            ReadScreen = () => null,
            CatName = () => "Shiki",
            Spent = cost => Log.Info($"disk-ask: cost ${cost:0.0000}"),
            Copy = _ => false,
            LookAtScreen = () => null,
            RunRoutine = _ => "There are no routines.",
            SearchContents = (_, _) => null,
            SendWhatsApp = (_, _, _, _) => Task.FromResult("Not sent: a test."),
            StartAgent = task => { Log.Info($"disk-ask: TASK for apps: {task}"); return "Not started: a test."; },
            StartWebAgent = task => { Log.Info($"disk-ask: TASK for the web: {task}"); return "Started, in a new tab."; },
            ReadClipboard = () => (null, null),
            ReadAloud = (_, _) => { },
        });
        var clock = Stopwatch.StartNew();
        var send = chat.Send(words);
        while (!send.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(70) && !chat.Items.OfType<PlanItem>().Any()) await Task.Delay(200);
        await Task.WhenAny(send, Task.Delay(8000));
        Log.Info($"disk-ask \"{words}\" ({clock.Elapsed.TotalSeconds:0.0} s)");
        foreach (var item in chat.Items)
            Log.Info("disk-ask: " + item switch
            {
                PlanItem p => $"CARD [{p.State}] {p.Summary} | {p.Detail?.Replace("\n", "; ")} | {p.Fine}",
                CatSaid c => "says: " + c.Text.Replace("\n", " "),
                CatDid d => "did: " + d.Text,
                ChatProblem p => "PROBLEM: " + p.Text,
                _ => item.GetType().Name,
            });
        // What a yes would hand to the web agent (which only writes it down here).
        if (onWeb && chat.Items.OfType<PlanItem>().FirstOrDefault()?.Run is { } run) await run();
        Log.Info("disk-ask done");
    }

    /// <summary>The page with made-up numbers, by day and by night, and the note.</summary>
    void DiskPictures(string folder)
    {
        Directory.CreateDirectory(folder);
        var spots = DiskCare.Spots(new("C:\\Users\\Riya", "C:\\Users\\Riya\\AppData\\Local", "C:\\Users\\Riya\\AppData\\Local\\Temp")).ToDictionary(s => s.Id);
        foreach (var (name, phase) in new[] { ("ready", DiskPage.Phase.Ready), ("asking", DiskPage.Phase.Asking), ("cleaning", DiskPage.Phase.Cleaning) })
            foreach (var palette in new[] { DashPalette.Light, DashPalette.Night })
            {
                var state = new DiskPage.State
                {
                    Phase = phase,
                    Now = "npm downloads",
                    Done = phase == DiskPage.Phase.Ready ? "Freed 1.2 GB. C: now has 9.4 GB free. 3 things were in use, so they stayed." : null,
                    Found = [new(spots["npm"], 9_996L << 20, 17536, null), new(spots["pip"], 3_677L << 20, 2980, null), new(spots["chrome"], 612L << 20, 4100, "Close Chrome first, then check again."), new(spots["temp"], 299L << 20, 812, null), new(spots["crashes"], 155L << 20, 10, null), new(spots["bin"], 740L << 20, 14, null)],
                    Big = [("C:\\Users\\Riya\\.cache", "Kept by developer and AI tools (often AI models)", 3_691L << 20, true), ("C:\\Users\\Riya\\Videos\\Goa trip, the whole evening at the beach with everyone, final cut version 2.mp4", "In Videos, changed 3 Aug 2026", 2_100L << 20, false)],
                };
                foreach (var id in new[] { "npm", "pip", "temp", "crashes" }) state.Ticked.Add(id);
                var page = (FrameworkElement)new DiskPage(new DashKit(palette)) { S = state }.Build();
                DashboardWindow.SaveElement(new Border { Background = DashKit.B(palette.Canvas), Child = page }, 1000, Path.Combine(folder, $"disk-{name}-{(palette.Dark ? "night" : "day")}.png"));
            }
        var note = DiskNote(8_200L << 20, 14_100L << 20);
        DashboardWindow.SaveElement((FrameworkElement)note.Content, UI.ToastWindow.CardWidth + 36, Path.Combine(folder, "disk-note.png"));
        note.Close();
        Log.Info("disk-page done");
    }
}
