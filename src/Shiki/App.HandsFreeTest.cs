using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shiki.Core;
using Shiki.Core.Voice;
using Shiki.Shell;
using Shiki.UI;
using Shiki.UI.Dashboard;

namespace Shiki;

/// <summary>Dev aids for hands-free, for putting text into apps, and for YouTube. No Claude, no microphone, no real mouse or keyboard.</summary>
public partial class App
{
    const string Weather = "Weather report - Bengaluru, Thursday 24 December 2026\nToday: Sunny, with some clouds later. High about 82°F (28°C), low about 60°F (16°C).\nRain chance: about 0%.\nWind: light, from the east at about 8 mph.\nAir quality: “fair”, it’s fine to go out — नमस्ते 🙂";

    async Task HandsFreeTest()
    {
        int ok = 0, bad = 0;
        void Check(string what, bool right, string? detail = null)
        {
            if (right) ok++; else bad++;
            Log.Info($"handsfree-test {(right ? "ok  " : "FAILED")} {what}{(!right && detail != null ? $" ({detail})" : "")}");
        }

        // ---- Text into real Windows boxes, on a window nobody sees ----
        using (var form = new System.Windows.Forms.Form { StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(-4000, -4000), ShowInTaskbar = false })
        {
            var plain = new System.Windows.Forms.TextBox { Multiline = true, MaxLength = 0 };
            var rich = new System.Windows.Forms.RichTextBox { Top = 100 };
            var fixedBox = new System.Windows.Forms.TextBox { ReadOnly = true, Top = 200 };
            var secret = new System.Windows.Forms.TextBox { UseSystemPasswordChar = true, Top = 230 };
            form.Controls.AddRange([plain, rich, fixedBox, secret]);
            foreach (System.Windows.Forms.Control c in form.Controls) _ = c.Handle;
            foreach (var (name, box) in new (string, System.Windows.Forms.TextBoxBase)[] { ("a plain box", plain), ("a rich box", rich) })
            {
                Check($"{name} is known", name == "a plain box" ? true : PutText.IsTextBox(box.Handle));
                Check($"{name} takes the whole report", PutText.Replace(box.Handle, Weather) && PutText.Holds(PutText.Read(box.Handle), Weather) == true, box.Text);
                Check($"{name} has it once, word for word", box.Text.Replace("\r\n", "\n") == Weather, box.Text);
                box.SelectAll();
                Check($"{name}: what's selected is replaced", PutText.Replace(box.Handle, "Passbook") && box.Text == "Passbook", box.Text);
                box.Select(box.TextLength, 0);
                PutText.Replace(box.Handle, " two");
                Check($"{name}: added where the cursor is", box.Text == "Passbook two", box.Text);
                box.Undo();
                Check($"{name}: one undo takes it out", box.Text == "Passbook", box.Text);
            }
            Check("a read-only box is left alone", !PutText.IsTextBox(fixedBox.Handle));
            Check("a password box is left alone", !PutText.IsTextBox(secret.Handle));
        }
        Check("the garbled report is noticed", PutText.Holds(Weather.Replace("clouds later", "ater"), Weather) == false);
        Check("spaces and curly quotes don't matter", PutText.Holds("say \"hi\"\r\n  now...", "say “hi” now…") == true);
        Check("a box that can't be read isn't called wrong", PutText.Holds(null, "x") == null);

        // ---- YouTube ----
        foreach (var (said, wants) in new (string, string?)[] { ("play indias got latent on youtube", "indias got latent"), ("play the video of cat jumping on youtube", "cat jumping"), ("open youtube and play lofi beats", "lofi beats"),
            ("youtube pe kesariya chalao", "kesariya"), ("kesariya youtube pe chalao", "kesariya"), ("play on youtube tum hi ho", "tum hi ho"), ("play it on youtube", null), ("play the first video on youtube", null), ("play kesariya", null), ("search youtube for lofi", null), ("play kesariya on spotify", null) })
            Check($"\"{said}\"", YouTube.Asked(said) == wants, YouTube.Asked(said));
        var read = YouTube.Read("""x"videoRenderer":{"videoId":"abcdefghijk","thumbnail":{},"title":{"runs":[{"text":"One \"two\" \u0026 three"}]}},"channelRenderer":{},"videoRenderer":{"videoId":"ABCDEFGHI-_","title":{"runs":[{"text":"Next"}]}}""");
        Check("its results page is read", read.Count == 2 && read[0].Title == "One \"two\" & three" && read[1].Link.EndsWith("v=ABCDEFGHI-_"));
        var clock = Stopwatch.StartNew();
        var live = await YouTube.Find("lofi music");
        Check("YouTube really answers", live.Count > 3 && live[0].Title.Length > 2, $"{live.Count}");
        Log.Info($"handsfree-test: YouTube took {clock.ElapsedMilliseconds} ms");

        // ---- Words ----
        foreach (var over in new[] { "Stop listening.", "that's all", "That's it, thanks", "okay bye", "goodbye", "turn off hands-free", "hands free off", "stop hands free mode", "go to sleep" })
            Check($"\"{over}\" ends it", VoiceInput.EndsHandsFree(over));
        foreach (var on in new[] { "stop", "thanks", "thank you so much", "done", "nothing", "never mind", "that's all wrong, do it again", "play bye bye bye", "stop the music", "okay", "close the window", "turn off night light" })
            Check($"\"{on}\" doesn't", !VoiceInput.EndsHandsFree(on));
        Check("a long sentence keeps its end", HandsFreeCat.Fit("open notepad and make a new tab and write today's weather report there") is var fit && fit.StartsWith('…') && fit.EndsWith("report there") && fit.Length <= 45, HandsFreeCat.Fit("open notepad and make a new tab and write today's weather report there"));

        // ---- The sign tells the truth ----
        string Sign(VoiceState s, string partial = "", bool thinking = false, bool talking = false, bool paused = false, bool asking = false, string? doing = null) => HandsFreeSign(s, partial, 0.4, thinking, talking, paused, asking, doing).Words;
        Check("listening only with the microphone open", Sign(VoiceState.Waiting) == "Listening" && Sign(VoiceState.Off) != "Listening" && Sign(VoiceState.Off, thinking: true) == "Thinking" && Sign(VoiceState.Understanding) == "Thinking");
        Check("your words, as you say them", Sign(VoiceState.Hearing, "draw a house") == "draw a house" && Sign(VoiceState.Hearing, "stop", doing: "Typing…") == "stop");
        Check("what it's doing", Sign(VoiceState.Waiting, doing: "Typing…") == "Typing" && Sign(VoiceState.Waiting, doing: "Typing…", paused: true) == "Paused" && Sign(VoiceState.Waiting, doing: "x", asking: true) == "Your turn");

        Check("while a video plays, it says how to be heard", HandsFreeSign(VoiceState.Off, "", 0, false, false, false, false, null, "Press Alt+V to talk").Words == "Press Alt+V to talk" && HandsFreeSign(VoiceState.Waiting, "", 0, false, false, false, false, null, "Press Alt+V to talk").Words == "Listening");

        // ---- A video's voices aren't yours ----
        using (var sound = new PcSound())
        {
            bool Run(double from, double to, double level) { bool on = false; for (double t = from; t < to; t += 0.25) on = sound.Heard(level, t); return on; }
            Check("a beep isn't a video", !Run(0, 0.5, 0.3) && !Run(0.5, 9, 0) && !Run(9, 9.5, 0.3) && !Run(9.5, 20, 0));
            Check("a video is", Run(20, 22, 0.2));
            Check("a pause in it doesn't end it", Run(22, 25, 0) && Run(25, 26, 0.2));
            Check("silence does", !Run(26, 31, 0));
            Check("too quiet to matter", !Run(31, 40, 0.004));
        }

        // ---- Listening for minutes ----
        const int rate = 16000;
        var noise = new Random(4);
        float[] Quiet(double s) => [.. Enumerable.Range(0, (int)(rate * s)).Select(_ => (float)(noise.NextDouble() - 0.5) * 0.004f)];
        float[] Voiced(double s) => [.. Enumerable.Range(0, (int)(rate * s)).Select(i => (float)Math.Sin(i * 0.09) * 0.2f)];
        using (var mic = new Microphone(rate, 1.9, 240))
        {
            bool spoke = false;
            mic.SpeechStarted += () => spoke = true;
            for (int i = 0; i < 100; i++)
            {
                mic.Feed(Quiet(0.95));
                mic.Feed(Voiced(0.05));
            }
            Check("a hundred clicks in 100 seconds aren't speech", !spoke && !mic.Ended);
            Check("minutes of quiet aren't kept", mic.KeptSeconds < 2.1, $"{mic.KeptSeconds:0.0} s");
            mic.Feed(Quiet(1));
            mic.Feed(Voiced(0.6));
            Check("then a voice is heard", spoke && !mic.Ended);
            Check("with the moment before it", mic.KeptSeconds is > 1.5 and < 3, $"{mic.KeptSeconds:0.0} s");
            mic.Feed(Voiced(40));
            Check("a long request isn't cut at 30 seconds", !mic.Ended);
            mic.Feed(Quiet(2.2));
            Check("a pause ends it", mic.Ended);
        }
        using (var mic = new Microphone(rate, 1.9, 240))
        {
            mic.Feed(Quiet(239));
            Check("four quiet minutes, still open", !mic.Ended);
            mic.Feed(Quiet(3));
            Check("then it starts afresh", mic.Ended);
        }
        using (var mic = new Microphone(rate, 1.9, 7))
        {
            mic.Feed(Quiet(6.5));
            Check("the usual listen is as it was", !mic.Ended && mic.KeptSeconds > 6);
            mic.Feed(Quiet(1));
            Check("and still ends after 7 seconds", mic.Ended);
        }

        // ---- The cat itself: how it moves, where it hangs, what makes way ----
        var alone = new HandsFreeCat(Skin, listens: false);
        Check("Esc once isn't twice", !alone.Esc(1000) && !alone.Esc(1900) && alone.Esc(2200) && !alone.Esc(2300));
        double most = 0, swing = 0, settled = -1;
        for (int i = 0; i < 60 * 8; i++)
        {
            bool moving = alone.Tick(1 / 60.0);
            var (down, angle, signAngle) = alone.Now;
            most = Math.Max(most, down);
            swing = Math.Max(swing, Math.Max(Math.Abs(angle), Math.Abs(signAngle)));
            if (!moving && settled < 0) settled = i / 60.0;
        }
        Check("it drops, bounces a little and hangs still", most is > 1.02 and < 1.4 && settled is > 0.6 and < 4.5 && alone.Now == (1, 0, 0), $"furthest {most:0.00}, still after {settled:0.0} s");
        Check("it swings, not wildly", swing is > 1 and < 14, $"{swing:0.0} degrees");
        Log.Info($"handsfree-test: drops to {most:0.00}, swings {swing:0.0} degrees, still after {settled:0.0} s");
        alone.Close();

        var front = NativeMethods.GetForegroundWindow();
        var cat = new HandsFreeCat(Skin, listens: false);
        cat.Show();
        BesideCat.Cat = () => (cat.Area, new Vector(0, 1));
        cat.Show(HandsFreeMood.Listening, "Listening");
        await Task.Delay(1500);
        var area = SystemParameters.WorkArea;
        var at = cat.Area;
        Check("it hangs in the middle of the top edge", Math.Abs(at.X + at.Width / 2 - area.Left - area.Width / 2) < 2 && Math.Abs(at.Top - area.Top) < 1 && at.Bottom - at.Top < 125, $"{at}");
        Check("the keyboard stays with the app in front", NativeMethods.GetForegroundWindow() == front);
        double small = at.Width;
        cat.Show(HandsFreeMood.Hearing, "open notepad and make a new tab and write today's weather there");
        await Task.Delay(250);
        Check("the sign grows with your words, still in the middle", cat.Area.Width > small + 100 && cat.Area.Width < 440 && Math.Abs(cat.Area.X + cat.Area.Width / 2 - area.Left - area.Width / 2) < 2, $"{cat.Area}");
        var agent = new Core.Ai.WebAgent(_ => throw new InvalidOperationException(), _ => Task.FromResult(false));
        var pill = new AgentPill(agent, sharesMouse: false) { Folded = true };
        pill.Show();
        await Task.Delay(300);
        Check("while it works, only the sign says so", pill.Card.Visibility == Visibility.Collapsed);
        _ = pill.Ask(new Core.Ai.AgentQuestion("Pick a seat", true) { Handover = true, Again = true });
        await Task.Delay(700);
        double cardTop = pill.Top + 12;
        Check("a question shows, under the sign", pill.Card.Visibility == Visibility.Visible && cardTop >= cat.Area.Bottom && cardTop < cat.Area.Bottom + Thought.Room + 8, $"card at {cardTop}, sign to {cat.Area.Bottom}");
        pill.Answer(true);
        await Task.Delay(200);
        Check("answered, it goes again", pill.Card.Visibility == Visibility.Collapsed);
        pill.Close();
        cat.Say("Playing India's Got Latent on YouTube.", good: true);
        await Task.Delay(400);
        Check("an answer shows under the sign", cat.Saying != null && cat.Area.Bottom > at.Bottom + 20);
        cat.Show(HandsFreeMood.Listening, "Listening");
        Check("it stays while it only listens", cat.Saying != null);
        cat.Show(HandsFreeMood.Hearing, "now");
        Check("and makes way when you talk", cat.Saying == null);
        cat.Show(HandsFreeMood.Listening, "Listening");
        cat.Flash("Opening YouTube");
        Check("what it did is a word on the seat, no card", cat.Sign == "Opening YouTube" && cat.Saying == null, cat.Sign);
        cat.Show(HandsFreeMood.Hearing, "and then");
        Check("your words come first", cat.Sign == "and then", cat.Sign);
        cat.Show(HandsFreeMood.Listening, "Listening");
        Check("and it's back to listening", cat.Sign == "Listening", cat.Sign);
        bool gone = false;
        cat.Leave(() => gone = true);
        await Task.Delay(900);
        Check("it climbs out and is gone", gone && !cat.IsVisible && RealScreen.Overlay == IntPtr.Zero);
        Log.Info($"handsfree-test: {ok} ok, {bad} failed");
    }

    /// <summary>The real Notepad with a file of its own: the text goes in whole. Only when Notepad isn't already open; nothing is typed or clicked.</summary>
    static async Task NotepadTest()
    {
        if (Process.GetProcessesByName("notepad").Length > 0) { Log.Info("notepad-test: Notepad is already open, left alone"); return; }
        var file = Path.Combine(Path.GetTempPath(), $"shiki-test-{Environment.ProcessId}.txt");
        File.WriteAllText(file, "");
        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{file}\"") { UseShellExecute = true })?.Dispose();
        IntPtr window = IntPtr.Zero, box = IntPtr.Zero;
        for (int i = 0; i < 50 && box == IntPtr.Zero; i++)
        {
            await Task.Delay(200);
            // Only the tab with this test's own file in it.
            window = Process.GetProcessesByName("notepad").Select(p => p.MainWindowHandle).FirstOrDefault(h => h != IntPtr.Zero && WindowTitle(h).Contains(Path.GetFileNameWithoutExtension(file)));
            if (window != IntPtr.Zero) box = TextBoxes(window).FirstOrDefault();
        }
        if (box == IntPtr.Zero) { Log.Info($"notepad-test FAILED: no text box found in {(window == IntPtr.Zero ? "any Notepad window" : "Notepad")}"); return; }
        var before = PutText.Read(box);
        if (!string.IsNullOrEmpty(before)) { Log.Info("notepad-test FAILED: the box isn't this test's empty file; left alone"); return; }
        var clock = Stopwatch.StartNew();
        bool took = PutText.Replace(box, Weather);
        var ms = clock.ElapsedMilliseconds;
        await Task.Delay(300);
        bool right = PutText.Read(box)?.Replace("\r\n", "\n").Replace("\r", "\n") == Weather;
        Log.Info($"notepad-test {(took && right ? "ok  " : "FAILED")} the whole report went in at once, word for word, in {ms} ms: \"{PutText.Read(box)?[..Math.Min(80, PutText.Read(box)!.Length)]}…\"");
        // As it was: empty again, saved state unchanged, then the window closes.
        SendTo(box, 0x00B1, 0, -1);
        PutText.Replace(box, "");
        await Task.Delay(300);
        PostTo(window, 0x0010, 0, 0);
        await Task.Delay(800);
        File.Delete(file);
    }

    static string WindowTitle(IntPtr window)
    {
        var text = new System.Text.StringBuilder(300);
        TitleOf(window, text, 300);
        return text.ToString();
    }

    static System.Collections.Generic.List<IntPtr> TextBoxes(IntPtr window)
    {
        var found = new System.Collections.Generic.List<IntPtr>();
        EnumChildWindows(window, (h, _) => { if (IsWindowVisible(h) && PutText.IsTextBox(h)) found.Add(h); return true; }, 0);
        return found;
    }

    delegate bool EachWindow(IntPtr window, nint l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr window, EachWindow each, nint l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "GetWindowTextW")] static extern int TitleOf(IntPtr window, System.Text.StringBuilder text, int count);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern nint SendTo(IntPtr window, int message, nint w, nint l);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")] static extern bool PostTo(IntPtr window, int message, nint w, nint l);

    /// <summary>The hands-free cat in each mood, side by side on a made-up desktop.</summary>
    void HandsFreePictures(string file)
    {
        var desk = new LinearGradientBrush(Color.FromRgb(0x7F, 0xB8, 0xD8), Color.FromRgb(0xF2, 0xC9, 0xA0), 45);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Background = desk };
        void Add(CatSkin skin, HandsFreeMood mood, string words, string? say, CatPose pose, int tail)
        {
            var cat = new HandsFreeCat(skin, listens: false);
            grid.Children.Add(cat.Preview(mood, words, say, pose, tail: tail));
            cat.Close();
        }
        Add(Skin, HandsFreeMood.Listening, "Listening", null, CatPose.Idle, 1);
        Add(Skin, HandsFreeMood.Hearing, "draw a house with a red roof and a tree", null, CatPose.Listen, 4);
        Add(Skin, HandsFreeMood.Thinking, "Thinking", null, CatPose.LookRight, 9);
        Add(Skin, HandsFreeMood.Working, "Drawing the roof", null, CatPose.TapLeft, 12);
        Add(Skin, HandsFreeMood.Listening, "Listening", "India's Got Latent S2, episode 8, is 1 hour 12 minutes long.", CatPose.Happy, 3);
        Add(Skin, HandsFreeMood.Paused, "Paused", null, CatPose.Blink, 0);
        DashboardWindow.SaveElement(grid, 520 * 3, file);
        // Every cat, and everything they can wear.
        grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5, Background = desk };
        foreach (var skin in CatSprites.Skins) Add(skin, HandsFreeMood.Listening, "Listening", null, CatPose.Idle, 2);
        foreach (var wear in CatSprites.Accessories) Add(CatSprites.Dressed(Skin, wear.Id), HandsFreeMood.Hearing, "Listening", null, CatPose.Listen, 13);
        foreach (var pose in new[] { CatPose.Talk, CatPose.Grumpy, CatPose.Startled, CatPose.Purr }) Add(CatSprites.Skins[0], HandsFreeMood.Listening, pose.ToString(), null, pose, 6);
        foreach (FrameworkElement one in grid.Children) one.Margin = new Thickness(-110, 0, -110, 0);
        DashboardWindow.SaveElement(grid, 300 * 5, file.Replace(".png", "-cats.png"));
    }
}
