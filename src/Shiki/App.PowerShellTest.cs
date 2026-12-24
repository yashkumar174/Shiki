using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Anthropic.Models.Messages;
using Shiki.Core;
using Shiki.Core.Ai;
using static Shiki.Shell.PowerShellRun;
using PS = Shiki.Shell.PowerShellRun;

namespace Shiki;

public partial class App
{
    /// <summary>
    /// Dev aid: which commands run at once, which ask and which never run ("--agent-test powershell"),
    /// and that a search left open can't stop a chat. The commands are only sorted, not run, and the
    /// ones for the "never" rules are harmless forms that the same rules must catch. No Claude.
    /// </summary>
    async Task PowerShellTest()
    {
        int ok = 0, bad = 0;
        var gate = new object();
        void Check(string what, bool good, string? seen = null)
        {
            lock (gate) { if (good) ok++; else bad++; }
            if (!good) Log.Info($"powershell-test FAILED {what}{(seen == null ? "" : $": {seen}")}");
        }
        var kinds = new (Kind Want, string[] Commands)[]
        {
            (Kind.Looks,
            [
                "Get-ChildItem $Desktop", "ls $Desktop", "dir", "Get-ChildItem -Path \"$Downloads\\Trip\" -Recurse -File", "Get-Date", "ipconfig", "ipconfig /all", "whoami",
                "Get-Process | Sort-Object WorkingSet64 -Descending | Select-Object -First 5 Name, WorkingSet64",
                "Get-Process | Sort-Object WS -Descending | Select-Object -First 5 Name, @{n='MB';e={[math]::Round($_.WS/1MB,1)}}",
                "Get-ChildItem $Downloads | Where-Object { $_.Length -gt 100MB -and $_.Extension -eq '.mp4' }", "(Get-ChildItem $Desktop).Count",
                "Get-Volume | Format-Table -AutoSize", "Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version", "Get-NetTCPConnection -LocalPort 3000",
                "Get-NetIPAddress -AddressFamily IPv4 | Select-Object IPAddress, InterfaceAlias", "Get-ChildItem C:\\Windows -Directory", "cd $Desktop; ls",
            ]),
            (Kind.Changes,
            [
                "New-Item -ItemType Directory \"$Desktop\\Trip\"", "Remove-Item \"$Desktop\\old.txt\"", "Remove-Item \"$Downloads\\*.tmp\"", "Get-Process notepad | Stop-Process",
                "Get-Process notepad | ForEach-Object Kill", "Get-Process notepad | % { $_.Kill() }", "Get-ChildItem > list.txt", "Get-ChildItem | Out-File list.txt", "Get-Content notes.txt",
                "& notepad", ". .\\x.ps1", ".\\x.exe", "notepad", "winget install x", "$x = 1", "Get-ChildItem Env:", "$env:SOME_KEY", "Get-ChildItem HKLM:\\Software",
                "Get-ChildItem \\\\server\\share", "ls //server/share", "ls \"\\$env:OneDrive\\server\\share\"", "'' | % { ls \"\\$_\\server\\share\" }", "ls ('\\' + '\\server\\x')", "ls FileSystem::C:\\",
                "Get-CimInstance Win32_Process -ComputerName pc2", "Get-CimInstance Win32_Process -Comp pc2", "Get-CimInstance Win32_Process -cn pc2", "Get-CimInstance Win32_Product",
                "[IO.File]::Exists('x')", "Get-Date; rm x.txt", "Get-Date | % { rm x.txt }", "Get-Process | Where-Object { Stop-Process $_ }", "Get-Process | Select-Object @{n='x';e={ Stop-Process $_ }}",
                "function ls { rm x }; ls", "Set-Alias dir rm; dir x", "ipconfig /release", "hostname x", "Get-ChildItem \"$(rm x)\"", "Get-ChildItem (rm x)", "Get-ChildItem -Path:$(rm x)", "g`et-date; r`m x.txt",
                "Get-Process | Select-Object -ExpandProperty StartInfo", "(Get-Process).StartInfo.EnvironmentVariables", "Invoke-WebRequest https://example.com", "if ($true) { rm x }",
                "cmd /c dir", "Get-Command | % Definition", "Resolve-DnsName example.com", "@('a') | % { ls $_ } | rm",
            ]),
            (Kind.Never,
            [
                "Set-MpPreference -Force", "S`et-MpPreference -Force", "netsh advfirewall show allprofiles", "Set-ExecutionPolicy RemoteSigned", "format d:", "diskpart /?", "vssadmin list shadows", "bcdedit /enum",
                "iex 'Get-Date'", "powershell -enc RwBlAHQALQBEAGEAdABlAA==", "Start-Process notepad -Verb RunAs", "cmdkey /list", "Get-ChildItem $HOME\\.ssh", "net user",
                "Remove-Item C:\\ -Recurse", "rm -r C:\\Windows\\System32", "rm -Recurse $HOME", "rm -r -fo \"$Desktop\\*\"", "del $env:USERPROFILE\\*", "Remove-Item * -Recurse", "rd c:\\users", "Remove-Item \"$Documents\" -Recurse",
                "Get-ChildItem $env:LOCALAPPDATA\\Shiki",
            ]),
            (Kind.Broken, ["", "Get-ChildItem {", "Get-ChildItem \"", "Get-Date \u202e# x", "Get-Date\u200b", new string('a', Longest + 1)]),
        };
        try
        {
            using var few = new SemaphoreSlim(6);
            await Task.WhenAll(kinds.SelectMany(k => k.Commands.Select(async command =>
            {
                await few.WaitAsync();
                try
                {
                    var seen = await Task.Run(() => Sort(command, default));
                    Check($"{k.Want}: {(command.Length > 90 ? command[..90] : command)}", seen.Kind == k.Want, $"{seen.Kind}, {seen.Why}");
                }
                finally { few.Release(); }
            })));

            // Really run: ones that only look or print, and a folder of the test's own.
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"shiki-ps-{Guid.NewGuid():N}")).FullName;
            File.WriteAllText(Path.Combine(folder, "caf\u00e9 menu.txt"), "x");
            var (listed, worked) = await PS.Run($"Get-ChildItem '{folder}' | Select-Object Name");
            Check("it lists a folder, accents too", worked && listed.Contains("caf\u00e9 menu.txt"), listed);
            var (desk, _) = await PS.Run("Write-Output $Desktop");
            Check("$Desktop is the person's desktop", desk == Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), desk);
            var (odd, _) = await PS.Run("Write-Output '} ; {'  # }");
            Check("nothing in a command breaks out", odd == "} ; {", odd);
            var (missing, _) = await PS.Run("Get-ChildItem C:\\no-such-folder-here");
            Check("what went wrong is told", missing.Contains("no-such-folder-here"), missing);
            var (slow, done) = await PS.Run("Start-Sleep 30", 3);
            Check("one that hangs is stopped", !done && slow.Contains("still running"), slow);
            Directory.Delete(folder, true);

            // The card: the exact command, whole, and nothing done until a yes.
            var chat = TestChat([]);
            var made = Path.Combine(Path.GetTempPath(), $"shiki-ps-{Guid.NewGuid():N}");
            var make = $"New-Item -ItemType Directory '{made}'";
            JsonElement Ask(string command) => JsonSerializer.SerializeToElement(new { command, summary = "Make a folder" });
            var (card, _) = await chat.ChoreCard("run_powershell", Ask(make));
            Check("a change asks, showing the command itself", card is { Now: false, Alone: true, Countdown: false } && card.Detail == make && !Directory.Exists(made), card?.Detail);
            var said = await card!.Run!();
            Check("after a yes it's done", Directory.Exists(made), said);
            if (Directory.Exists(made)) Directory.Delete(made);
            var (never, why) = await chat.ChoreCard("run_powershell", Ask("format d:"));
            Check("a dangerous one gets no card at all", never == null && why!.StartsWith("Never"), why);
            var was = PS.On;
            PS.On = false;
            var (off, _) = await chat.ChoreCard("run_powershell", Ask(make));
            Check("switched off: no card", off == null);
            PS.On = was;

            // ---- A search asked for together with one of the app's tools ----
            ContentBlockParam Block(string json) => JsonSerializer.Deserialize<ContentBlockParam>(json)!;
            ContentBlockParam Search(string id) => Block("""{"type":"server_tool_use","id":"ID","name":"web_search","input":{"query":"x"}}""".Replace("ID", id));
            ContentBlockParam Hits(string id) => Block($$"""{"type":"web_search_tool_result","tool_use_id":"{{id}}","content":[]}""");
            ContentBlockParam Close() => Block("""{"type":"tool_use","id":"toolu_1","name":"close_app","input":{"name":"Paint"}}""");
            ContentBlockParam Closed() => Block("""{"type":"tool_result","tool_use_id":"toolu_1","content":"Closed Paint"}""");
            MessageParam Me(params ContentBlockParam[] blocks) => new UserMessageParam { Content = blocks.ToList() };
            MessageParam Claude(params ContentBlockParam[] blocks) => new AssistantMessageParam { Content = blocks.ToList() };
            string Kinds(MessageParam m) => string.Join(",", CatChat.Blocks(m).Select(b => b.TryPickServerToolUse(out _) ? "search" : b.TryPickWebSearchToolResult(out _) ? "hits"
                : b.TryPickToolUse(out _) ? "use" : b.TryPickToolResult(out _) ? "result" : b.TryPickText(out _) ? "text" : "other"));
            var text = new TextBlockParam { Text = "hi" };
            Check("a search with no answer is seen", CatChat.Unfinished([Search("s1"), Close()], CatChat.Answered([Search("s1"), Close()])).Single() == "s1");
            Check("an answered one isn't", !CatChat.Unfinished([Search("s1"), Hits("s1"), Close()], CatChat.Answered([Search("s1"), Hits("s1")])).Any());
            List<MessageParam> stuck = [Me(text), Claude(Search("s1"), Close())];
            Check("the chat that got stuck: the open search goes, the rest stays", CatChat.DropUnfinished(stuck) && Kinds(stuck[1]) == "use" && Kinds(stuck[0]) == "text", string.Join(" | ", stuck.Select(Kinds)));
            List<MessageParam> fine = [Me(text), Claude(Search("s1"), Close()), Me(Closed()), Claude(Hits("s1"), text)];
            Check("one answered in the next turn is left alone", !CatChat.DropUnfinished(fine) && Kinds(fine[1]) == "search,use" && Kinds(fine[3]) == "hits,text", string.Join(" | ", fine.Select(Kinds)));
            List<MessageParam> only = [Me(text), Claude(Search("s1"))];
            Check("a turn is never left empty", CatChat.DropUnfinished(only) && Kinds(only[1]) == "text", Kinds(only[1]));
        }
        catch (Exception ex)
        {
            bad++;
            Log.Error("powershell-test", ex);
        }
        Log.Info($"powershell-test: {ok} ok, {bad} failed");
    }
}
