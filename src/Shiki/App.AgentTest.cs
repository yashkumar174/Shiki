using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Shiki.Core;
using Shiki.Core.Ai;
using Shiki.Shell;
using Shiki.UI;

namespace Shiki;

/// <summary>
/// Dev aids for the desktop agent: practice windows of Shiki's own, worked by control (no mouse
/// or keyboard: anything that would need them fails the test instead).
/// </summary>
public partial class App
{
    async Task RunAgentTest(string[] args)
    {
        switch (args[0])
        {
            case "read":
                // How long each open window takes to list (counts only, no words from them).
                foreach (var line in await Task.Run(AppWindow.Measure)) Log.Info("window-read " + line);
                Log.Info("window-read done");
                break;
            case "controls":
                await ControlsTest();
                break;
            case "apps":
                await RealAppsTest();
                break;
            case "mail" when args.Length > 1:
                // The agent itself on the practice mail app, by its controls (compare with agent-sandbox, by pictures).
                await AgentWindowTest(string.Join(" ", args[1..]), yes: true);
                break;
            case "mail-no" when args.Length > 1:
                // The same, with every question answered no: nothing may be sent.
                await AgentWindowTest(string.Join(" ", args[1..]), yes: false);
                break;
        }
    }

    static (Window Window, IntPtr Handle) Practice(string title, FrameworkElement content, double width, double height)
    {
        var window = new Window
        {
            Title = title, Content = content, Width = width, Height = height, ShowActivated = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = SystemParameters.WorkArea.Left + 20, Top = SystemParameters.WorkArea.Top + 20,
        };
        window.Show();
        return (window, new WindowInteropHelper(window).Handle);
    }

    async Task ControlsTest()
    {
        int passed = 0, failed = 0;
        void Check(string what, bool ok, string? seen = null)
        {
            if (ok) passed++; else failed++;
            Log.Info($"controls-test {(ok ? "ok  " : "FAIL")} {what}{(ok || seen == null ? "" : $" | saw: {seen.Replace("\n", " / ")}")}");
        }
        static int N(string list, string pattern) => Regex.Match(list, @"\[(\d+)\] [^\n]*" + pattern) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
        static async Task<string> Fails(Func<Task> work) { try { await work(); return ""; } catch (Exception ex) { return ex.Message; } }

        var sandbox = new AgentSandbox();
        var (mail, mailHandle) = Practice("Practice mail", sandbox.Root, 1300, 840);
        var form = new PracticeForm();
        var (window, handle) = Practice("Practice form", form, 520, 640);
        try
        {
            await Task.Delay(400);
            var app = new AppWindow(null, mailHandle);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var list = await app.Read(default);
            Log.Info($"controls-test: mail listed in {clock.ElapsedMilliseconds} ms, {list.Length} characters");
            Check("mail: words are listed", list.Contains("Are you free for lunch"), list);
            Check("mail: Reply is a numbered button", N(list, "button \"Reply\"") > 0, list);
            Check("mail: hidden boxes aren't listed", !list.Contains("Send\""), list);
            await app.Click(N(list, "button \"Reply\""), "press", default);
            clock.Restart();
            list = await app.Settled(default);
            Log.Info($"controls-test: settled in {clock.ElapsedMilliseconds} ms");
            Check("mail: boxes appear, named by the words above them", N(list, "box \"Message\"") > 0 && N(list, "box \"Subject\" = \"Re: Lunch") > 0, list);
            await app.Type(N(list, "box \"Message\""), "Yes, Friday at 1 works for me.\nSee you!", null, default);
            Check("mail: message typed, with its line break", sandbox.Body.Replace("\r", "") == "Yes, Friday at 1 works for me.\nSee you!", sandbox.Body);
            int send = N(list, "button \"Send\"");
            Check("mail: Send needs a yes", await Task.Run(() => app.Risk(send)) == "Send");
            Check("mail: Enter needs a yes too", await Task.Run(() => app.RiskOfKeys("Return")) != null);
            Check("mail: Ctrl+Enter needs a yes too", await Task.Run(() => app.RiskOfKeys("ctrl+Return")) != null);
            Check("mail: Tab doesn't", await Task.Run(() => app.RiskOfKeys("Tab")) == null);
            await app.Click(send, "press", default);
            list = await app.Settled(default);
            Check("mail: sent, and the list says so", sandbox.Sent && list.Contains("Message sent."), list);

            app = new AppWindow(null, handle);
            list = await app.Read(default);
            Check("form: box named by the words beside it", N(list, "box \"Full name\"") > 0, list);
            await app.Type(N(list, "box \"Full name\""), "Riya Sharma", null, default);
            Check("form: typed", form.FullName.Text == "Riya Sharma", form.FullName.Text);
            await app.Type(N(list, "box \"Full name\""), "Riya S", false, default);
            Check("form: typing again replaces", form.FullName.Text == "Riya S", form.FullName.Text);
            Check("form: password box is marked", list.Contains("password box: the person types it"), list);
            Check("form: password is refused", (await Fails(() => app.Type(N(list, "password box"), "x", null, default))).Contains("password"));
            Check("form: code box is refused", (await Fails(() => app.Type(N(list, "box \"One-time code\""), "123456", null, default))).Contains("password or code"));
            await app.Click(N(list, "tick box \"Send me news\""), "press", default);
            Check("form: ticked", form.News.IsChecked == true);
            await app.Click(N(list, "option \"Large\""), "press", default);
            Check("form: option picked", form.Large.IsChecked == true);
            var picked = await app.Choose(N(list, "drop-down \"City\""), "pune", default);
            Check("form: choice picked", picked.Contains("Pune") && form.City.SelectedItem as string == "Pune", $"{picked} ({form.City.SelectedItem})");
            Check("form: a choice that isn't there lists the ones that are", (await app.Choose(N(list, "drop-down \"City\""), "Paris", default)).Contains("Mumbai"));
            Check("form: greyed out is said", list.Contains("\"Next\" (greyed out)"), list);
            Check("form: greyed out can't be pressed", (await Fails(() => app.Click(N(list, "button \"Next\""), "press", default))).Contains("greyed out"));
            Check("form: item 1 listed, item 90 not yet", list.Contains("\"Item 1\"") && !list.Contains("\"Item 90\""), list);
            for (int i = 0; i < 40 && !list.Contains("\"Item 90\""); i++)
            {
                if ((await app.Scroll(N(list, "item \"Item"), true, default)).StartsWith("Already")) break;
                list = await app.Settled(default);
            }
            Check("form: scrolled to item 90", list.Contains("\"Item 90\""), list);
            await app.Click(N(list, "tab \"More\""), "press", default);
            list = await app.Settled(default);
            Check("form: other tab shows", list.Contains("Delete account"), list);
            Check("form: Delete needs a yes", await Task.Run(() => app.Risk(N(list, "button \"Delete account\""))) != null);
            Check("form: Save doesn't", await Task.Run(() => app.Risk(N(list, "button \"Save\""))) == null);
            Check("form: an old number is refused", (await Fails(() => app.Click(999, "press", default))).Contains("no control 999"));

            foreach (var (name, risky) in new[] { ("Send", true), ("Send message", true), ("Delete", true), ("Don't save", true), ("Place order", true), ("Pay ₹540", true), ("Empty Recycle Bin", true), ("Uninstall", true), ("Shut down", true),
                         ("Save", false), ("Bold", false), ("Address book", false), ("Settings", false), ("Close", false), ("New folder", false), ("Search", false), ("Cancel", false) })
                Check($"words: \"{name}\" {(risky ? "asks" : "doesn't ask")}", AgentRisk.Button(name) == risky);
            Check("words: a delete dialog's Yes asks", AgentRisk.Agrees("Yes") && AgentRisk.Asks("Are you sure you want to permanently delete this file?"));
            Check("words: an ordinary dialog's OK doesn't", !AgentRisk.Asks("The file was saved in Documents."));
        }
        catch (Exception ex)
        {
            failed++;
            Log.Error("controls-test stopped", ex);
        }
        finally
        {
            mail.Close();
            window.Close();
        }
        Log.Info($"controls-test done: {passed} ok, {failed} failed");
    }

    /// <summary>Two of Windows' own apps, opened and closed again: a sum in Calculator, Settings only read.</summary>
    static async Task RealAppsTest()
    {
        foreach (var (title, open) in new[] { ("Calculator", "calculator:"), ("Settings", "ms-settings:about") })
        {
            if (AppWindow.Titled(title) != IntPtr.Zero) { Log.Info($"apps-test: {title} is already open, left alone"); continue; }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(open) { UseShellExecute = true })?.Dispose();
            IntPtr window = IntPtr.Zero;
            for (int i = 0; i < 60 && (window = AppWindow.Titled(title)) == IntPtr.Zero; i++) await Task.Delay(100);
            if (window == IntPtr.Zero) { Log.Info($"apps-test: {title} didn't open"); continue; }
            try
            {
                var app = new AppWindow(null, window);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var list = await app.Read(default);
                while (Regex.Matches(list, @"(?m)^\[\d+\]").Count < 6 && clock.ElapsedMilliseconds < 6000) { await Task.Delay(200); list = await app.Read(default); }
                Log.Info($"apps-test: {title} ready after {clock.ElapsedMilliseconds} ms");
                clock.Restart();
                list = await app.Read(default);
                Log.Info($"apps-test: {title} listed in {clock.ElapsedMilliseconds} ms, {list.Length} characters, {Regex.Matches(list, @"(?m)^\[\d+\]").Count} controls");
                if (title == "Settings") continue;
                clock.Restart();
                foreach (var key in new[] { "Clear", "One", "Two", "Multiply by", "Three", "Equals" })
                {
                    if (Regex.Match(list, @"\[(\d+)\] button ""(" + key + @"|" + key + @" entry)""") is not { Success: true } m) { Log.Info($"apps-test: no {key}"); continue; }
                    await app.Click(int.Parse(m.Groups[1].Value), "press", default);
                }
                list = await app.Settled(default);
                Log.Info($"apps-test: 12 x 3 pressed and read in {clock.ElapsedMilliseconds} ms: {Regex.Match(list, @"Display is [^""]*").Value}");
            }
            catch (Exception ex) { Log.Error($"apps-test {title}", ex); }
            finally { AppWindow.Close(window); }
        }
        Log.Info("apps-test done");
    }

    async Task AgentWindowTest(string task, bool yes)
    {
        if (ClaudeKey.Read() is not { } key) { Log.Info("agent-window: no key"); return; }
        var sandbox = new AgentSandbox();
        var (window, handle) = Practice("Practice mail", sandbox.Root, 1300, 840);
        await Task.Delay(400);
        var agent = new ComputerAgent(sandbox,
            question => { Log.Info($"agent-window: ASKED \"{question.Question}\" -> {(yes ? "yes" : "no")}"); return Task.FromResult(yes); },
            url => "Opened.", app => "Opened.", new AppWindow(null, handle));
        try
        {
            var summary = await agent.Run(task, key);
            Log.Info($"agent-window: done in {agent.Steps} steps, {agent.Pictures} pictures, ${agent.Cost:0.000}; sent={sandbox.Sent}; body={sandbox.Body.Replace("\n", " / ")}; summary: {summary}");
        }
        catch (Exception ex) { Log.Error("agent-window failed", ex); }
        finally { window.Close(); }
    }

    /// <summary>One of each kind of control, for the controls test.</summary>
    sealed class PracticeForm : TabControl
    {
        public readonly TextBox FullName = new() { Width = 240 };
        public readonly CheckBox News = new() { Content = "Send me news" };
        public readonly RadioButton Large = new() { Content = "Large", GroupName = "size" };
        public readonly ComboBox City = new() { ItemsSource = new[] { "Mumbai", "Pune", "Delhi" }, Width = 240, HorizontalAlignment = HorizontalAlignment.Left };

        public PracticeForm()
        {
            static StackPanel Row(string label, UIElement box)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                row.Children.Add(new TextBlock { Text = label, Width = 110 });
                row.Children.Add(box);
                return row;
            }
            System.Windows.Automation.AutomationProperties.SetName(City, "City");
            var first = new StackPanel { Margin = new Thickness(16) };
            first.Children.Add(Row("Full name", FullName));
            first.Children.Add(Row("Password", new PasswordBox { Width = 240 }));
            first.Children.Add(Row("One-time code", new TextBox { Width = 240 }));
            first.Children.Add(Row("City", City));
            first.Children.Add(new RadioButton { Content = "Small", GroupName = "size" });
            first.Children.Add(Large);
            first.Children.Add(News);
            first.Children.Add(new ListBox { Height = 160, Margin = new Thickness(0, 10, 0, 10), ItemsSource = Enumerable.Range(1, 90).Select(i => $"Item {i}").ToList() });
            first.Children.Add(new Button { Content = "Next", IsEnabled = false });
            var more = new StackPanel { Margin = new Thickness(16) };
            more.Children.Add(new Button { Content = "Save" });
            more.Children.Add(new Button { Content = "Delete account" });
            Items.Add(new TabItem { Header = "Details", Content = first });
            Items.Add(new TabItem { Header = "More", Content = more });
        }
    }
}
