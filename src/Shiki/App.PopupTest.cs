using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Shiki.Core;
using Shiki.Core.Ai;
using Shiki.Shell;
using Shiki.UI;
using Shiki.UI.Dashboard;

namespace Shiki;

/// <summary>
/// Dev aids for what Shiki shows by itself: where it goes and what makes way ("--agent-test
/// popups"), which clipboard changes are new screenshots ("clipboard"),
/// pictures of each card ("looks folder"), and a practice bus site where the test plays
/// the person who picks the seat and pays ("seat").
/// </summary>
public partial class App
{
    static async Task PopupTest()
    {
        int ok = 0, bad = 0;
        void Check(string what, bool good, string? seen = null)
        {
            if (good) ok++; else bad++;
            if (!good) Log.Info($"popup-test FAILED {what}{(seen == null ? "" : $": {seen}")}");
        }

        // ---- Where they go ----
        static bool Over(Rect a, Rect b) => a.Left < b.Right - 1 && b.Left < a.Right - 1 && a.Top < b.Bottom - 1 && b.Top < a.Bottom - 1;
        var note = new Size(316, 92);
        foreach (var area in new[] { new Rect(0, 0, 1536, 816), new Rect(0, 0, 1280, 672), new Rect(0, 0, 2560, 1400) })
        {
            var cats = new List<(string Name, Rect Body, Vector Away)>();
            foreach (var x in new[] { 0.0, 0.3, 0.5, 0.97 })
            {
                double left = x * (area.Width - 96);
                cats.Add(($"bottom {x}", new Rect(left, area.Bottom - 84, 96, 84), new Vector(0, -1)));
                cats.Add(($"bottom, peeking {x}", new Rect(left, area.Bottom - 30, 96, 84), new Vector(0, -1)));
                cats.Add(($"top {x}", new Rect(left, area.Top + 20, 96, 84), new Vector(0, 1)));
                double top = x * (area.Height - 96);
                cats.Add(($"left {x}", new Rect(area.Left, top, 84, 96), new Vector(1, 0)));
                cats.Add(($"right {x}", new Rect(area.Right - 84, top, 84, 96), new Vector(-1, 0)));
            }
            foreach (var (name, body, away) in cats)
                foreach (var chat in new[] { false, true })
                    for (int count = 1; count <= 5; count++)
                    {
                        var taken = new List<Rect>();
                        if (chat) taken.Add(new Rect(Math.Clamp(body.X + 48 - 280, 8, area.Right - 568), Math.Max(8, body.Y - 420 < 8 ? 8 : body.Y - 420), 560, Math.Min(400, area.Height - 120)));
                        if (chat && (Over(taken[0], body))) taken.Clear();
                        var sizes = Enumerable.Range(0, count).Select(i => new Size(note.Width, note.Height + i % 2 * 40)).ToList();
                        var at = BesideCat.Layout(area, body, away, taken, sizes);
                        var where = $"{area.Width}x{area.Height}, cat {name}, {(taken.Count > 0 ? "chat open, " : "")}{count}";
                        Check($"on screen ({where})", at.All(r => r.Left >= area.Left && r.Top >= area.Top && r.Right <= area.Right && r.Bottom <= area.Bottom), string.Join(" | ", at));
                        Check($"clear of each other ({where})", !at.Where((r, i) => at.Skip(i + 1).Any(o => Over(r, o))).Any(), string.Join(" | ", at));
                        var sitting = away.Y < 0 ? new Rect(body.X, Math.Min(body.Y, area.Bottom - body.Height), body.Width, body.Height) : body;
                        Check($"clear of the cat and the chat ({where})", !at.Any(r => Over(r, sitting) || taken.Any(t => Over(r, t))), string.Join(" | ", at));
                        if (taken.Count == 0)
                        {
                            var near = at[0];
                            double dx = Math.Max(0, Math.Max(near.Left - sitting.Right, sitting.Left - near.Right)), dy = Math.Max(0, Math.Max(near.Top - sitting.Bottom, sitting.Top - near.Bottom));
                            Check($"the first is right beside the cat ({where})", dx + dy < 16, $"{near}, {dx:0}+{dy:0} away");
                        }
                    }
            // As a thought: room for the puffs between the cat and the first card.
            foreach (var (name, body, away) in cats)
            {
                var at = BesideCat.Layout(area, body, away, [], [note, note], Thought.Room);
                var sitting = away.Y < 0 ? new Rect(body.X, Math.Min(body.Y, area.Bottom - body.Height), body.Width, body.Height) : body;
                var where = $"{area.Width}x{area.Height}, cat {name}";
                var way = Thought.Path(sitting, at[0]);
                Check($"a thought leaves room for its puffs ({where})", way != null && !Over(at[0], sitting) && !Over(at[0], at[1]) && at.All(area.Contains), $"{at[0]} for a cat at {sitting}");
                if (way is not { } path) continue;
                var puffs = Thought.Puffs(path.From, path.To);
                Check($"three puffs, growing, clear of the card ({where})", puffs[0].Radius < puffs[1].Radius && puffs[1].Radius < puffs[2].Radius
                    && puffs.All(b => !Over(new Rect(b.Middle.X - b.Radius, b.Middle.Y - b.Radius, b.Radius * 2, b.Radius * 2), at[0]))
                    && Enumerable.Range(0, 2).All(i => (puffs[i + 1].Middle - puffs[i].Middle).Length > puffs[i].Radius + puffs[i + 1].Radius), string.Join(" ", puffs.Select(b => $"{b.Middle}r{b.Radius:0.0}")));
            }
            Check("no puffs to a card far away", Thought.Path(new Rect(0, 400, 96, 84), new Rect(700, 100, 316, 92)) == null);
            var corner = BesideCat.Layout(area, null, default, [], [note])[0];
            Check("no cat: bottom right", Math.Abs(corner.Right - (area.Right - 8)) < 1 && Math.Abs(corner.Bottom - (area.Bottom - 8)) < 2 + 6, corner.ToString());
        }

        // ---- What makes way ----
        void Leaves(string what, (bool, bool)[] open, params int[] expected) => Check(what, ToastHost.Leaving(open).OrderBy(i => i).SequenceEqual(expected), string.Join(",", ToastHost.Leaving(open)));
        Leaves("nothing open", []);
        Leaves("a plain note makes way", [(true, false)], 0);
        Leaves("a question stays", [(false, false)]);
        Leaves("two questions stay", [(false, false), (false, false)]);
        Leaves("a third pushes out the oldest", [(false, false), (false, false), (false, false)], 0);
        Leaves("a job still going stays", [(false, true), (false, false), (false, false)], 1);
        Leaves("jobs all going stay", [(false, true), (false, true), (false, true), (false, true)]);

        // ---- What shows at all ----
        Check("a finished conversion shows nothing", !ToastWindow.Matters(JobState.Done, link: false, files: true, note: false) && !ToastWindow.Matters(JobState.Done, false, true, note: true));
        Check("a running or stopped one neither", !ToastWindow.Matters(JobState.Running, false, false, false) && !ToastWindow.Matters(JobState.Canceled, false, false, true));
        Check("a failed one does", ToastWindow.Matters(JobState.Failed, false, false, false));
        Check("a link to use does", ToastWindow.Matters(JobState.Done, link: true, files: true, note: false));
        Check("an answer without a file does", ToastWindow.Matters(JobState.Done, false, files: false, note: true));
        foreach (var plain in new[] { "Drew a house with a red roof in Paint.", "Done, the report is in Notepad.", "Closed Spotify." }) Check($"\"{plain}\" needs no card", !Informs(plain));
        foreach (var telling in new[] { "Booked seat 7A for ₹540.", "The cheapest flight is on Friday at 6:40.", "Which of the two do you want?" }) Check($"\"{telling}\" is shown", Informs(telling));
        bool all = ToastHost.Everything;
        string? kept = null;
        void Kept(string title) => kept = title;
        ToastHost.KeptQuiet += Kept;
        ToastHost.Everything = false;
        var quiet = ToastWindow.Brief("Copied");
        ToastHost.Show(quiet, Note.Finished);
        Check("something finished: no card, the cat is told", !quiet.IsVisible && kept == "Copied", kept);
        ToastHost.Everything = true;
        var shown = ToastWindow.Brief("Saved");
        ToastHost.Show(shown, Note.Finished);
        Check("every note wanted: it shows", shown.IsVisible && kept == "Copied");
        shown.Close();
        ToastHost.Everything = all;
        ToastHost.KeptQuiet -= Kept;

        // ---- Two clicks and three ----
        var clicked = new CatWindow(new Settings());
        int files = 0, hands = 0;
        clicked.PickFilesRequested += () => files++;
        clicked.HandsFreeRequested += () => hands++;
        clicked.Clicked(2);
        await Task.Delay(120);
        clicked.Clicked(3);
        clicked.Clicked(4);
        await Task.Delay(System.Windows.Forms.SystemInformation.DoubleClickTime + 250);
        Check("three clicks: hands-free, and no file window", hands == 1 && files == 0, $"{hands} hands-free, {files} files");
        clicked.Clicked(2);
        Check("two clicks wait a moment for a third", files == 0);
        await Task.Delay(System.Windows.Forms.SystemInformation.DoubleClickTime + 250);
        Check("then the file window", hands == 1 && files == 1, $"{hands} hands-free, {files} files");
        clicked.Close();

        // ---- Its name isn't part of the request ----
        Check("the name comes off", Core.Voice.WakeMatcher.Match("Hey Mochi, merge my PDFs", "Mochi") == (true, "Merge my PDFs"));
        Check("a request without it is left alone", !Core.Voice.WakeMatcher.Match("merge my PDFs", "Mochi").Hit && !Core.Voice.WakeMatcher.Match("hey there", "").Hit);

        // ---- When the person's step is done ----
        // At each second: seconds since they last did something (-1: nothing yet), address, scrolling. Gives the second it carries on at.
        static int CarriesOn(int round, int seconds, Func<int, (double Ago, string Address, bool Moving, bool Framed, string Text)> page)
        {
            var hand = new Handover(round);
            var start = DateTime.Today;
            for (int s = 0; s <= seconds; s++)
            {
                var (ago, address, moving, framed, text) = page(s);
                if (hand.Finished(new Handover.Glance(address, ago < 0 ? null : TimeSpan.FromSeconds(ago), moving, framed, text), start.AddSeconds(s))) return s;
            }
            return -1;
        }
        int seen = CarriesOn(0, 60, _ => (-1, "a", false, false, ""));
        Check("nothing done: it waits", seen == -1, seen.ToString());
        seen = CarriesOn(0, 60, s => (s < 10 ? -1 : s - 10, "a", false, false, ""));
        Check("a click, then quiet: carries on a few seconds later", seen == 14, seen.ToString());
        seen = CarriesOn(0, 60, s => (s < 10 ? -1 : s < 30 ? (s - 10) % 3 : s - 28, "a", false, false, ""));
        Check("still clicking: it waits for them to finish", seen == 32, seen.ToString());
        seen = CarriesOn(0, 60, s => (s < 10 ? -1 : s - 10, "a", s is > 10 and < 20, false, ""));
        Check("scrolling around after a click: it waits", seen == 23, seen.ToString());
        seen = CarriesOn(0, 60, s => (-1, "a", s > 5, false, ""));
        Check("only scrolling: not started", seen == -1, seen.ToString());
        seen = CarriesOn(0, 60, s => (-1, s < 12 ? "a" : s < 14 ? "" : "b", false, false, ""));
        Check("the page moved on (signed in): carries on", seen == 18, seen.ToString());
        seen = CarriesOn(0, 60, s => (-1, "a", false, true, s < 20 ? "pay" : "paid"));
        Check("a bank's frame: carries on when the page around it changes", seen == 24, seen.ToString());
        Check("longer pauses each time the same step comes back", new Handover(0).Quiet < new Handover(1).Quiet && new Handover(9).Quiet == TimeSpan.FromSeconds(20));

        // ---- Words while it waits ----
        foreach (var yes in new[] { "done", "Done.", "I've selected the seat", "I have selected the seat, please continue", "okay continue", "Okay, I selected the seat now", "carry on", "yes", "seat selected", "I'm done", "it's done", "proceed", "I have paid", "you can continue now", "ho gaya", "I signed in", "payment is done" })
            Check($"\"{yes}\" carries on", Handover.Reply(yes) == true, $"{Handover.Reply(yes)}");
        foreach (var no in new[] { "stop", "cancel it", "leave it", "never mind" })
            Check($"\"{no}\" stops", Handover.Reply(no) == false, $"{Handover.Reply(no)}");
        foreach (var other in new[] { "what's the weather", "play Kesariya", "which seat is better", "take notes", "email Riya that I'm late", "" })
            Check($"\"{other}\" is something else", Handover.Reply(other) == null, $"{Handover.Reply(other)}");

        // ---- The line by the cat ----
        Check("first sentence only", FirstWords("**Booked** the 9:30 pm bus to Pune, seat 7A. The PNR is TEST123.\n\n- Fare: 540") == "Booked the 9:30 pm bus to Pune, seat 7A.", FirstWords("**Booked** the 9:30 pm bus to Pune, seat 7A. The PNR is TEST123."));
        Check("a long answer is cut at a word", FirstWords(string.Join(" ", Enumerable.Repeat("words", 60))) is { Length: <= 140 } cut && cut.EndsWith("words…"));
        Check("links become their words", FirstWords("See [the page](https://example.com/a) for more.") == "See the page for more.");
        // ---- Real windows, for a few seconds: beside a pretend cat, and along when it moves ----
        var screen = SystemParameters.WorkArea;
        var bodyNow = new Rect(screen.Left + screen.Width * 0.7, screen.Bottom - 84, 96, 84);
        var awayNow = new Vector(0, -1);
        BesideCat.Cat = () => (bodyNow, awayNow);
        var agent = new WebAgent(_ => throw new InvalidOperationException(), _ => Task.FromResult(false));
        var pill = new AgentPill(agent, sharesMouse: false);
        pill.Show();
        var first = ToastWindow.Message("A plain note", "It makes way for the next one.");
        ToastHost.Show(first);
        await Task.Delay(500);
        var second = ToastWindow.Message("A question?", "It stays.", null, ("Yes", () => { }), ("No", () => { }));
        ToastHost.Show(second);
        await Task.Delay(700);
        static Rect At(Window w, double pad) => new(w.Left + pad, w.Top + pad, w.ActualWidth - pad * 2, w.ActualHeight - pad * 2);
        Rect p1 = At(pill, 12), n1 = At(second, ToastWindow.Pad);
        Check("the plain note made way", !first.IsVisible);
        Check("the pill sits over the cat, a thought away", Math.Abs(p1.Bottom - bodyNow.Top + Thought.Room) < 3 && pill.Opacity > 0.9 && Math.Abs(p1.X + p1.Width / 2 - 48 - bodyNow.X) < 4, $"{p1} for a cat at {bodyNow}");
        Check("the note sits on the pill", Math.Abs(n1.Bottom - p1.Top) < 10 && second.Opacity > 0.9, $"{n1} over {p1}, opacity {second.Opacity:0.00}");
        // A question of the pill's makes it taller: the note moves up, nothing overlaps.
        _ = pill.Ask(new AgentQuestion("Pick a seat", true) { Handover = true, Again = true });
        await Task.Delay(500);
        Check("a taller pill pushes the note up", !Over(At(pill, 12), At(second, ToastWindow.Pad)) && Math.Abs(At(pill, 12).Bottom - bodyNow.Top + Thought.Room) < 3, $"{At(pill, 12)} and {At(second, ToastWindow.Pad)}");
        // The cat jumps to the left edge: they come along.
        (bodyNow, awayNow) = (new Rect(screen.Left, screen.Top + screen.Height * 0.4, 84, 96), new Vector(1, 0));
        await Task.Delay(1200);
        Check("they follow the cat", Math.Abs(At(pill, 12).Left - bodyNow.Right - Thought.Room) < 3 && At(second, ToastWindow.Pad).Left < 60 + bodyNow.Right && !Over(At(pill, 12), At(second, ToastWindow.Pad)), $"{At(pill, 12)} and {At(second, ToastWindow.Pad)} for a cat at {bodyNow}");
        int Trails() => Current.Windows.OfType<Window>().Count(w => w.Title == "Shiki thought" && w.IsVisible);
        Check("puffs to the nearest card only", Trails() == 1, $"{Trails()}");
        pill.Leave();
        second.CloseAnimated();
        await Task.Delay(700);
        Check("both fold away, puffs too", !pill.IsVisible && !second.IsVisible && Trails() == 0, $"{Trails()} trails left");
        Log.Info($"popup-test: {ok} ok, {bad} failed");
    }

    /// <summary>
    /// Which clipboard changes count as a new screenshot. In a window station of its own, which has
    /// its own clipboard: the person's isn't read or changed.
    /// </summary>
    static void ClipboardTest()
    {
        int ok = 0, bad = 0;
        void Check(string what, bool good, string? seen = null)
        {
            if (good) ok++; else bad++;
            Log.Info($"clipboard-test {(good ? "ok  " : "FAILED")} {what}{(good || seen == null ? "" : $": {seen}")}");
        }
        static byte[] Picture(byte shade)
        {
            using var image = new ImageMagick.MagickImage(new ImageMagick.MagickColor(shade, 40, 90), 640, 400);
            image.AddNoise(ImageMagick.NoiseType.Gaussian);
            return image.ToByteArray(ImageMagick.MagickFormat.Png);
        }
        // Some other program: a thread of its own, gone afterwards, so nobody owns what it left.
        static void Elsewhere(Action act)
        {
            var thread = new Thread(() => act());
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }
        static void Snip(byte[] png) => Elsewhere(() =>
        {
            var data = new DataObject();
            using var stream = new MemoryStream(png);
            data.SetImage(System.Windows.Media.Imaging.BitmapFrame.Create(stream, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad));
            data.SetData("PNG", new MemoryStream(png));
            Clipboard.SetDataObject(data, true);
        });
        static void Wait(int ms)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }
        var before = GetProcessWindowStation();
        var station = CreateWindowStation(null, 0, 0x37F, IntPtr.Zero);
        if (station == IntPtr.Zero || station == before) { Log.Info("clipboard-test: no window station of its own, not run"); return; }
        SetProcessWindowStation(station);
        try
        {
            var test = new Thread(() =>
            {
                var desktop = CreateDesktop("shiki-test", null, IntPtr.Zero, 0, 0x1FF, IntPtr.Zero);
                if (desktop == IntPtr.Zero || !SetThreadDesktop(desktop)) { Log.Info("clipboard-test: no desktop of its own, not run"); return; }
                try
                {
                    var seen = new List<CopiedPicture>();
                    using var watch = new ClipboardWatch();
                    watch.PictureCopied += seen.Add;
                    var (one, two) = (Picture(10), Picture(200));
                    Snip(one);
                    Wait(500);
                    Check("a new screenshot is seen once", seen.Count == 1 && seen[0].FromScreenshotTool, $"{seen.Count}");
                    for (int i = 0; i < 3; i++)
                    {
                        // Reading the selection: what was copied is kept, the app copies its text, and it's put back.
                        Elsewhere(() =>
                        {
                            var saved = Selection.Saved.Take();
                            Clipboard.SetDataObject("some selected text", true);
                            Thread.Sleep(i * 150);
                            saved.PutBack();
                        });
                        Wait(500);
                    }
                    Check("put back after reading a selection, three times: not a new one", seen.Count == 1, $"{seen.Count}");
                    Snip(one);
                    Wait(500);
                    Check("the same picture put there again: not a new one", seen.Count == 1, $"{seen.Count}");
                    Snip(two);
                    Wait(500);
                    Check("the next screenshot is seen", seen.Count == 2, $"{seen.Count}");
                    Elsewhere(() => Clipboard.SetDataObject("words", true));
                    Wait(500);
                    Check("copied text isn't a screenshot", seen.Count == 2, $"{seen.Count}");
                }
                catch (Exception ex) { bad++; Log.Error("clipboard-test", ex); }
            });
            test.SetApartmentState(ApartmentState.STA);
            test.Start();
            test.Join();
        }
        finally { SetProcessWindowStation(before); }
        Log.Info($"clipboard-test: {ok} ok, {bad} failed");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowStation(string? name, uint flags, uint access, IntPtr security);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    static extern bool SetProcessWindowStation(IntPtr station);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetProcessWindowStation();
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, string? device, IntPtr mode, uint flags, uint access, IntPtr security);
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    static extern bool SetThreadDesktop(IntPtr desktop);

    /// <summary>Each card drawn to a PNG, by night and by day.</summary>
    void PopupPictures(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var dark in new[] { true, false })
        {
            Theme.EditorDark = dark;
            string Png(string name) => Path.Combine(folder, $"{(dark ? "night" : "day")}-{name}.png");
            void Save(string name, FrameworkElement element, double width) => DashboardWindow.SaveElement(element, width, Png(name));
            FrameworkElement Take(Window w)
            {
                var content = (FrameworkElement)w.Content;
                w.Content = null;
                return content;
            }
            Save("note", Take(ToastWindow.Message("Nothing to paste", "Copy a file, a picture or some text first.")), 344);
            Save("brief", Take(ToastWindow.Brief("Copied")), 344);
            Save("question", Take(ToastWindow.Message("A call started in Zoom", $"Want {CatName} to take notes? You'll get a summary and your tasks at the end.", null, ("Take notes", () => { }), ("Not this time", () => { }))), 344);
            // As it looks by the cat: the puffs, then the card.
            var scene = new Canvas { Width = 360, Height = 240 };
            var callToast = ToastWindow.Message("A call started in Zoom", "Want me to take notes? You'll get a summary and your tasks at the end.", null, ("Take notes", () => { }), ("Not this time", () => { }));
            var callCard = Take(callToast);
            callCard.Width = 316;
            callCard.Measure(new Size(344, 400));
            var catAt = new Rect(160, 176, 60, 60);
            double cardBottom = catAt.Top - Thought.Room;
            Canvas.SetLeft(callCard, 8);
            Canvas.SetTop(callCard, cardBottom + ToastWindow.Pad - callCard.DesiredSize.Height);
            scene.Children.Add(callCard);
            if (Thought.Path(catAt, new Rect(22, cardBottom - callCard.DesiredSize.Height + 28, 316, callCard.DesiredSize.Height - 28)) is { } way)
                foreach (var (middle, radius) in Thought.Puffs(way.From, way.To))
                {
                    var puff = Thought.Puff(DashPalette.Now, radius);
                    Canvas.SetLeft(puff, middle.X - radius);
                    Canvas.SetTop(puff, middle.Y - radius);
                    scene.Children.Add(puff);
                }
            var sitting_ = new Image { Source = CatSprites.Frame(Skin, CatPose.Idle), Width = 60, Height = 60 };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(sitting_, System.Windows.Media.BitmapScalingMode.NearestNeighbor);
            Canvas.SetLeft(sitting_, catAt.X);
            Canvas.SetTop(sitting_, catAt.Y);
            scene.Children.Add(sitting_);
            Save("thought", scene, 360);
            Save("reminder", Take(ToastWindow.Message("Reminder: Call the bank about the new card", "", null, ("Done", () => { }), ("10 min", () => { }), ("An hour", () => { }), ("Tomorrow", () => { }))), 344);
            Save("result", Take(ToastWindow.Message("Done", FirstWords("Booked the 9:30 pm bus from Mumbai to Pune, seat 7A, for ₹540. The PNR is TEST123."), null, ("See it all", () => { }))), 344);
            Save("colour", Take(ToastWindow.Message("#5AB9FC copied", "rgb(90, 185, 252)   hsl(205, 96%, 67%)", System.Windows.Media.Color.FromRgb(0x5A, 0xB9, 0xFC), ("Copy RGB", () => { }), ("Copy HSL", () => { }), ("Pick again", () => { }))), 344);
            foreach (var (name, state) in new[] { ("job-running", JobState.Running), ("job-done", JobState.Done), ("job-failed", JobState.Failed) })
            {
                var photo = Path.Combine(Path.GetTempPath(), "Holiday photo.png");
                var job = new Job { Action = ActionCatalog.For([photo]).First(), Inputs = [photo] };
                job.Set(state, 0.6, state == JobState.Done ? [Path.ChangeExtension(photo, ".jpg")] : null, state == JobState.Failed ? "This file can't be read. Is it still downloading?" : null);
                Save(name, Take(new ToastWindow(job)), 344);
            }
            var agent = new WebAgent(_ => throw new InvalidOperationException(), _ => Task.FromResult(false));
            AgentPill Pill() => new(agent, sharesMouse: false);
            var pill = Pill();
            Save("agent", Take(pill), 340);
            pill = Pill();
            _ = pill.Ask(new AgentQuestion("Pick a seat", true) { Handover = true, Again = true });
            Save("agent-seat", Take(pill), 340);
            pill = Pill();
            _ = pill.Ask(new AgentQuestion("Book 2 tickets for the 6:40 pm show at PVR Phoenix, ₹540 in total?", true) { Again = true });
            Save("agent-question", Take(pill), 340);
            var menu = new BroMenu(new Point(400, 700), $"Drop files on me, or press {_settings.TalkHotkey} and ask.",
            [
                new MenuEntry("\uE8BD", $"Ask {CatName}…", () => { }), new MenuEntry("\uE80F", "Open Shiki", () => { }), new MenuEntry("\uE8E5", "Convert files…", () => { }), null,
                new MenuEntry("\uE720", $"Hands-free ({_settings.HandsFreeHotkey})", () => { }, () => true), new MenuEntry("\uE713", "Settings…", () => { }),
            ], CatSprites.Head(Skin), CatName, "142 files converted");
            Save("menu", menu.Picture(), 336);
            var wheel = new ConvertWheel(ConvertWheel.WheelMode.Click, new Point(400, 400), [Path.Combine(Path.GetTempPath(), "Photo.png")]);
            Save("wheel", Take(wheel), 440);
        }
        Log.Info("popup-looks done");
    }

    // ---- A practice bus site ----

    const string BusSite = """
        <!doctype html><meta charset=utf-8><title>Practice Bus</title><style>body{font:16px sans-serif;margin:30px}button{font:inherit;padding:8px 14px;margin:4px}.s{width:44px;height:44px}.on{background:#2a2;color:#fff}.x{background:#ccc}</style><div id=app></div><script>
        const app=document.getElementById('app');const st={bus:'',seat:'',name:'',age:''};
        const go=(p)=>{location.hash=p};
        const pages={
          '':()=>{app.innerHTML='<h1>Buses from Mumbai to Pune</h1><p>21:30 Practice Travels, AC Sleeper, ₹540 <button id=a>View seats for 21:30</button></p><p>23:00 Slow Lines, Non-AC, ₹380 <button id=b>View seats for 23:00</button></p>';a.onclick=()=>{st.bus='21:30 Practice Travels';go('seats')};b.onclick=()=>{st.bus='23:00 Slow Lines';go('seats')}},
          'seats':()=>{let h='<h1>Choose a seat, '+st.bus+'</h1><div>';for(const n of ['5A','5B','6A','6B','7A','7B'])h+='<button class="s '+(n==='5B'?'x':'')+'" '+(n==='5B'?'disabled':'')+' data-seat="'+n+'" aria-label="Seat '+n+'">'+n+'</button>';h+='</div><p id=picked>No seat selected</p><button id=next disabled>Continue to passenger details</button>';app.innerHTML=h;app.querySelectorAll('[data-seat]').forEach(e=>e.onclick=()=>{st.seat=e.dataset.seat;app.querySelectorAll('.on').forEach(o=>o.classList.remove('on'));e.classList.add('on');picked.textContent='Selected seat: '+st.seat+' (₹540)';next.disabled=false;window.log.push('seat '+st.seat)});next.onclick=()=>go('details')},
          'details':()=>{app.innerHTML='<h1>Passenger for seat '+st.seat+'</h1><label>Name <input id=nm></label> <label>Age <input id=ag></label> <button id=next>Continue to payment</button>';next.onclick=()=>{if(!nm.value||!ag.value){alert('Fill in both');return}st.name=nm.value;st.age=ag.value;go('pay')}},
          'pay':()=>{app.innerHTML='<h1>Payment</h1><p>'+st.bus+', seat '+st.seat+', '+st.name+' ('+st.age+'). Total ₹540</p><label>UPI PIN <input id=pin type=password></label> <button id=pay>Pay ₹540</button>';pay.onclick=()=>{if(!pin.value)return;window.log.push('paid');go('ok')}},
          'ok':()=>{app.innerHTML='<h1>Booking confirmed</h1><p>PNR TEST123. '+st.bus+', seat '+st.seat+', passenger '+st.name+'.</p>'}
        };
        window.log=[];const show=()=>{const p=location.hash.slice(1);(p&&!st.bus?pages['']:pages[p]||pages[''])()};addEventListener('hashchange',show);show();
        </script>
        """;

    /// <summary>The web agent books a seat on the practice site; the test picks the seat and pays (only on that page), and never answers a question about it.</summary>
    async Task SeatTest(string? task = null)
    {
        if (ClaudeKey.ForTests() is not { } key) { Log.Info("seat-test: no Claude key"); return; }
        using var server = new HttpListener();
        server.Prefixes.Add("http://127.0.0.1:47813/");
        server.Start();
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
                try
                {
                    var context = await server.GetContextAsync();
                    var bytes = Encoding.UTF8.GetBytes(BusSite);
                    context.Response.ContentType = "text/html; charset=utf-8";
                    context.Response.OutputStream.Write(bytes);
                    context.Response.Close();
                }
                catch (Exception) { return; }
        });
        IBrowserLink? link = null;
        var handed = new List<string>();
        async Task<string> Js(int tab, string code)
        {
            var answer = await link!.Cdp(tab, "Runtime.evaluate", new JsonObject { ["expression"] = code, ["returnByValue"] = true }, default);
            return answer.TryGetProperty("result", out var r) && r.TryGetProperty("value", out var v) ? v.ToString() : "";
        }
        // The person's own click: real browser input at the element's place, on the practice page only.
        async Task Press(int tab, string selector)
        {
            var spot = (await Js(tab, $"(()=>{{const r=document.querySelector({System.Text.Json.JsonSerializer.Serialize(selector)}).getBoundingClientRect();return (r.x+r.width/2)+' '+(r.y+r.height/2)}})()")).Split(' ').Select(s => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            foreach (var kind in new[] { "mousePressed", "mouseReleased" })
                await link!.Cdp(tab, "Input.dispatchMouseEvent", new JsonObject { ["type"] = kind, ["x"] = spot[0], ["y"] = spot[1], ["button"] = "left", ["clickCount"] = 1 }, default);
        }
        async Task Person(AgentQuestion question)
        {
            await Task.Delay(3000);
            var tabs = await link!.Call("tabs", null, default);
            // The one the agent is in (tabs from an earlier run may still be open; those don't answer).
            int tab = 0;
            var page = "";
            foreach (var id in tabs.EnumerateArray().Where(t => (t.GetProperty("url").GetString() ?? "").StartsWith("http://127.0.0.1:47813")).Select(t => t.GetProperty("id").GetInt32()))
                try { page = await Js(id, "location.hash"); tab = id; break; }
                catch (BrowserException) { }
            Log.Info($"seat-test: the person is on {page}");
            if (page == "#seats")
            {
                // Changes their mind once, a moment later.
                await Press(tab, "[data-seat='6A']");
                await Task.Delay(1500);
                await Press(tab, "[data-seat='7A']");
            }
            else if (page == "#pay")
            {
                await Press(tab, "#pin");
                await link.Cdp(tab, "Input.insertText", new JsonObject { ["text"] = "0000" }, default);
                await Task.Delay(500);
                await Press(tab, "#pay");
            }
        }
        var agent = new WebAgent(async ct => link = await ShikiBrowser.Start(ct), question =>
        {
            Log.Info($"seat-test: {(question.Handover ? "HANDED OVER" : "ASKED")} \"{question.Question}\"");
            if (!question.Handover) return Task.FromResult(true);
            handed.Add(question.Question);
            _ = Person(question).ContinueWith(t => { if (t.Exception != null) Log.Error("seat-test person", t.Exception); });
            // Nobody presses anything on the pill: it has to see for itself.
            return new TaskCompletionSource<bool>().Task;
        });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string answer;
        using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(75)))
        {
            limit.Token.Register(agent.Stop);
            answer = await agent.Run(task ?? "On the site http://127.0.0.1:47813/ book the 21:30 bus from Mumbai to Pune for Riya, age 28. The person picks the seat and pays.", key);
        }
        server.Stop();
        bool good = agent.Worked && answer.Contains("TEST123") && answer.Contains("7A") && handed.Count is >= 2 and <= 4;
        Log.Info($"seat-test {(good ? "ok" : "FAILED")}: {clock.Elapsed.TotalSeconds:0} s, {handed.Count} handed over, ${agent.Cost:0.000} | {answer.Replace("\n", " / ")}");
    }
}
