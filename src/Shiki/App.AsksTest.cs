using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Shiki.Core;
using Shiki.Core.Ai;
using Shiki.Shell;

namespace Shiki;

/// <summary>
/// Dev aid: what's done straight away and what still asks ("--agent-test asks"), on made-up files
/// and with Windows' Character Map as the app to close. Nothing is sent or started.
/// </summary>
public partial class App
{
    static async Task AsksTest()
    {
        int ok = 0, bad = 0;
        void Check(string what, bool good, string? seen = null)
        {
            if (good) ok++; else bad++;
            Log.Info($"asks-test {(good ? "ok  " : "FAILED")} {what}{(good || seen == null ? "" : $": {seen}")}");
        }
        var started = new List<string>();
        var chat = TestChat(started);
        async Task Card(string what, string tool, object input, bool asks)
        {
            var card = await chat.Card(tool, input);
            Check($"{what}: {(asks ? "asks" : "straight away")}", card != null && card.Now != asks, card == null ? "no card" : card.Now ? "straight away" : "asks");
        }
        var top = Path.Combine(Path.GetTempPath(), $"shiki-asks-{Guid.NewGuid():N}");
        var inside = Directory.CreateDirectory(Path.Combine(top, "in")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(top, "other")).FullName;
        Process? map = null;
        try
        {
            var files = Enumerable.Range(1, 60).Select(i => Path.Combine(inside, $"note {i}.txt")).ToList();
            foreach (var file in files) {
                File.WriteAllText(file, "a made-up note");
                // Tidying leaves files alone that changed just now (they may still be downloading).
                File.SetLastWriteTime(file, DateTime.Now.AddHours(-1));
            }
            object Renames(int n) => new { renames = files.Take(n).Select((f, i) => new { path = f, new_name = $"new {i}.txt" }) };
            await Card("tidying a folder", "tidy_folder", new { where = inside }, asks: false);
            await Card("renaming 3 files", "rename_files", Renames(3), asks: false);
            await Card("renaming 60 files", "rename_files", Renames(60), asks: true);
            await Card("copying 2 files", "copy_files", new { paths = files.Take(2), to = other }, asks: false);
            await Card("copying 60 files", "copy_files", new { paths = files, to = other }, asks: true);
            await Card("translating a short note", "translate_document", new { path = files[0], language = "Hindi" }, asks: false);
            await Card("a WhatsApp to someone new", "whatsapp_send", new { name = "Riya", phone = "919100000000", text = "Hi" }, asks: true);
            await Card("sending something in a desktop app", "do_on_screen", new { summary = "Reply to Rahul in Outlook", task = "In the Outlook app, reply to Rahul and send it.", on_web = false }, asks: true);
            Check("nothing started so far", started.Count == 0, string.Join("; ", started));
            var none = await chat.Card("do_on_screen", new { summary = "Book a bus to Pune", task = "On redBus, book a bus from Mumbai to Pune until it's confirmed.", on_web = true });
            Check("a booking on a website: starts (it asks there, before booking)", none == null && started.Count == 1);
            // The web agent does stop at the click itself.
            foreach (var label in new[] { "Book now", "Pay ₹540", "Place order", "Send", "Submit", "Delete", "Confirm booking" })
                Check($"\"{label}\" on a page is blocked until a yes", WebAgent.Asks(label));

            map = Process.Start(new ProcessStartInfo("charmap.exe") { UseShellExecute = true })!;
            for (int i = 0; i < 50 && !Apps.Close("Character Map", justCheck: true).StartsWith("OK "); i++) await Task.Delay(100);
            await Card("closing an app", "close_app", new { name = "Character Map" }, asks: false);
            foreach (var said in new[] { "close character map", "please close the character map app", "quit character map please" })
                Check($"\"{said}\" is done without Claude", Apps.NamedToClose(said) == "character map", Apps.NamedToClose(said) ?? "no");
            foreach (var said in new[] { "close this", "close it", "close the chat", "close the tab", "close the door", "close the invoice", "open character map", "how do i close character map" })
                Check($"\"{said}\" isn't taken for an app", Apps.NamedToClose(said) is null, Apps.NamedToClose(said));
            var closed = await Task.Run(() => Apps.Close("character map"));
            map.WaitForExit(2000);
            Check("it closes, and says so", map.HasExited && closed.StartsWith("Closed "), closed);
        }
        catch (Exception ex) { bad++; Log.Error("asks-test", ex); }
        finally
        {
            try { if (map is { HasExited: false }) map.Kill(); } catch (Exception) { }
            try { Directory.Delete(top, true); } catch (Exception) { }
        }
        Log.Info($"asks-test: {ok} ok, {bad} failed");
    }

    /// <summary>A chat of the test's own: jobs only pretend to have made a file, nothing is sent, agents are only noted.</summary>
    static CatChat TestChat(List<string> started, Func<string?>? inFront = null, List<string>? opened = null) => new(new CatHands
    {
        AppInFront = inFront,
        OpenApp = name => { opened?.Add(name); return $"Opened {name}."; },
        Start = (BroAction action, List<string> files, out bool opened) =>
        {
            opened = false;
            var job = new Job { Action = action, Inputs = files };
            var made = files.Select(f => Path.ChangeExtension(f, null) + "-made" + Path.GetExtension(f)).ToList();
            for (int i = 0; i < files.Count; i++) File.Copy(files[i], made[i], true);
            job.Set(JobState.Done, 1, made);
            return job;
        },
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
        StartAgent = task => { Log.Info($"disk-ask: TASK for apps: {task}"); started.Add(task); return "Started. Click or type yourself and it pauses; Stop is by the cat."; },
        StartWebAgent = task => { Log.Info($"disk-ask: TASK for the web: {task}"); started.Add(task); return "Started, in a new tab."; },
        ReadClipboard = () => (null, null),
        ReadAloud = (_, _) => { },
    });
}
