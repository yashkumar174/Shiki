using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Shiki.Shell;

/// <summary>
/// PowerShell for the person, by asking for it. Every command is sorted before it runs, by
/// PowerShell's own parser (never by Claude's word): one that only looks runs at once, anything
/// else shows the exact command on a card and waits for a yes, and a few are never run from here.
/// It runs as the person, never as administrator, without their profile.
/// </summary>
public static class PowerShellRun
{
    public enum Kind { Looks, Changes, Never, Broken }

    /// <summary>What kind of command it is, and why (in words Claude can pass on).</summary>
    public sealed record Verdict(Kind Kind, string Why);

    /// <summary>Settings: "Run PowerShell commands".</summary>
    public static bool On { get; set; } = true;

    /// <summary>Longer than this can't be read on a card before saying yes.</summary>
    public const int Longest = 900;
    const int MostWords = 6000;

    static readonly string Exe = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    // Never, whatever the answer on the card would be: the person does these themselves, if they mean it.
    static readonly (Regex Pattern, string Why)[] NeverRules =
    [
        (Rule(@"(set|add|remove)-mppreference|netsh\s+(adv)?firewall|set-netfirewall|disable-netfirewall|(new|remove)-netfirewall|(stop|set|remove|suspend)-service\b[^|;]*windefend|\bsc(\.exe)?\s+\w+\s+windefend|set-executionpolicy|enablelua|uninstall-windowsfeature|disable-windowsoptionalfeature"), "it changes the PC's protection"),
        (Rule(@"format-volume|clear-disk|initialize-disk|(remove|resize|new)-partition|diskpart|\bformat(\.com)?\s+[a-z]:|bcdedit|bootrec|reagentc|vssadmin|wbadmin|cipher(\.exe)?\s+/w|remove-physicaldisk"), "it can wipe a drive or stop the PC from starting"),
        (Rule(@"-e(c|n|nc|nco|ncod\w*)?\s+[a-z0-9+/=]{16,}|frombase64|invoke-expression|\biex\b|downloadstring|downloaddata|scriptblock\]?::create|mshta|regsvr32|rundll32"), "it runs something that can't be read here"),
        (Rule(@"-verb\s+['""]?runas|\brunas(\.exe)?\b|\bsudo\b|\bgsudo\b"), "it needs administrator rights"),
        (Rule(@"cmdkey|vaultcmd|get-credential|securestring|credread|credenumerate|passwordvault|login data|[\\/]\.ssh\b|id_rsa|id_ed25519|mimikatz|lsass|ntds\.dit|\\config\\sam|\\microsoft\\credentials|\\microsoft\\protect"), "it touches passwords or keys"),
        (Rule(@"new-localuser|set-localuser|remove-localuser|add-localgroupmember|\bnet1?(\.exe)?\s+(user|localgroup)"), "it changes who can use the PC"),
        (Rule(@"\\shiki(app)?([\\'""\s]|$)"), "it touches my own files"),
        // Deleting a whole drive, Windows, the programs or the person's whole folder.
        (Rule(@"(remove-item|\brm\b|\bri\b|\bdel\b|\berase\b|\brd\b|\brmdir\b|clear-content)[^;|\n]*?[\s'""=,](([a-z]:|\$env:(systemdrive|systemroot|windir|programfiles|userprofile|appdata|localappdata)|\$home|~|\$(desktop|documents|downloads|pictures))[\\/]*(\*(\.\*)?)?|[a-z]:[\\/]+(windows|users|program files( \(x86\))?|programdata)([\\/][^\\/\s'""]*)?[\\/]*(\*(\.\*)?)?|[\\/]+\*?|\.?[\\/]*\*(\.\*)?|\.[\\/]*)['""]?(?=[\s,;|)]|$)"), "it would delete a whole drive or one of your main folders"),
    ];

    static Regex Rule(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Reads the command with PowerShell's parser, without running any of it. Only what's on these
    // lists counts as looking; anything it doesn't know is a change, and asks.
    const string Sorter = """
        $ProgressPreference = 'SilentlyContinue'
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $tokens = $null; $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseInput($env:SHIKI_COMMAND, [ref]$tokens, [ref]$errors)
        if ($errors.Count) { 'BROKEN ' + $errors[0].Message; exit }
        $look = @('Get-ChildItem','Get-Item','Get-Location','Set-Location','Test-Path','Get-Date','Get-TimeZone','Get-Culture','Get-Process','Get-Service','Get-ComputerInfo','Get-CimInstance',
            'Get-Volume','Get-Disk','Get-PhysicalDisk','Get-Partition','Get-PSDrive','Get-NetIPAddress','Get-NetIPConfiguration','Get-NetAdapter','Get-NetTCPConnection','Get-DnsClientServerAddress',
            'Get-HotFix','Get-Command','Get-StartApps','Get-AppxPackage','Get-ScheduledTask','Get-Printer','Get-FileHash','Get-Acl','Get-MpComputerStatus',
            'Where-Object','ForEach-Object','Select-Object','Sort-Object','Group-Object','Measure-Object','Compare-Object','Get-Unique',
            'Format-Table','Format-List','Format-Wide','Out-String','Out-Null','Write-Output','Write-Host','ConvertTo-Json','ConvertTo-Csv')
        $short = @{ ls='Get-ChildItem'; dir='Get-ChildItem'; gci='Get-ChildItem'; gi='Get-Item'; pwd='Get-Location'; gl='Get-Location'; cd='Set-Location'; chdir='Set-Location'; sl='Set-Location'
            ps='Get-Process'; gps='Get-Process'; gsv='Get-Service'; gcim='Get-CimInstance'; gcm='Get-Command'; gdr='Get-PSDrive'; where='Where-Object'; '?'='Where-Object'; foreach='ForEach-Object'; '%'='ForEach-Object'
            select='Select-Object'; sort='Sort-Object'; group='Group-Object'; measure='Measure-Object'; compare='Compare-Object'; gu='Get-Unique'; ft='Format-Table'; fl='Format-List'; fw='Format-Wide'; echo='Write-Output'; write='Write-Output' }
        $programs = @{ ipconfig=@('','/all'); whoami=@(''); hostname=@(''); systeminfo=@(''); tasklist=@('') }
        $names = @('_','PSItem','true','false','null','HOME','PWD','Desktop','Documents','Downloads','Pictures','env:USERPROFILE','env:USERNAME','env:COMPUTERNAME','env:TEMP','env:APPDATA','env:LOCALAPPDATA','env:ProgramFiles','env:SystemRoot','env:SystemDrive','env:PUBLIC','env:OneDrive','env:PATH','env:NUMBER_OF_PROCESSORS')
        $kinds = @('ScriptBlockAst','NamedBlockAst','StatementBlockAst','PipelineAst','CommandAst','CommandExpressionAst','CommandParameterAst','StringConstantExpressionAst','ConstantExpressionAst','ExpandableStringExpressionAst',
            'ArrayLiteralAst','VariableExpressionAst','MemberExpressionAst','InvokeMemberExpressionAst','ScriptBlockExpressionAst','BinaryExpressionAst','UnaryExpressionAst','ParenExpressionAst','HashtableAst','TypeExpressionAst')
        $compare = '^(I|C)?(eq|ne|gt|ge|lt|le|like|notlike|match|notmatch|contains|notcontains|in|notin)$|^(and|or|divide|minus)$'
        function Change($why) { 'CHANGES ' + $why; exit }
        if ($ast.ScriptRequirements) { Change 'it has requirements' }
        foreach ($node in $ast.FindAll({ $true }, $true)) {
            $kind = $node.GetType().Name
            if ($kinds -notcontains $kind) { Change "it uses $kind" }
            switch ($kind) {
                'CommandAst' {
                    if ($node.InvocationOperator -ne 'Unknown' -or $node.Redirections.Count) { Change 'it calls or writes to something' }
                    $first = $node.CommandElements[0]
                    if ($first -isnot [Management.Automation.Language.StringConstantExpressionAst]) { Change 'its name is worked out while it runs' }
                    $name = $first.Value
                    if ($programs.ContainsKey($name)) {
                        $rest = (@($node.CommandElements | Select-Object -Skip 1 | ForEach-Object { $_.Extent.Text }) -join ' ')
                        if ($programs[$name] -notcontains $rest) { Change "$name with $rest" }
                        break
                    }
                    if ($short.ContainsKey($name)) { $name = $short[$name] }
                    if ($look -notcontains $name) { Change "$name isn't one that only looks" }
                    if ($name -eq 'ForEach-Object') {
                        # "ForEach-Object Kill" calls a method: only { … } will do.
                        if ($node.CommandElements.Count -ne 2 -or $node.CommandElements[1] -isnot [Management.Automation.Language.ScriptBlockExpressionAst]) { Change 'it calls something on each one' }
                    }
                    foreach ($arg in $node.CommandElements | Select-Object -Skip 1) {
                        if ($arg -is [Management.Automation.Language.ParenExpressionAst]) { Change 'it works out what to look at' }
                    }
                }
                'CommandParameterAst' {
                    $p = $node.ParameterName
                    foreach ($far in 'ComputerName','CimSession','Credential','VMName','Session') { if ($far.StartsWith($p, 'OrdinalIgnoreCase')) { Change 'it may reach another computer' } }
                    if ($p -eq 'cn') { Change 'it may reach another computer' }
                }
                'VariableExpressionAst' {
                    if ($node.Splatted -or $names -notcontains $node.VariablePath.UserPath) { Change ('it reads $' + $node.VariablePath.UserPath) }
                }
                { $_ -in 'StringConstantExpressionAst','ExpandableStringExpressionAst' } {
                    # Network places, web addresses, the registry, env: (which can hold keys), certificates.
                    if ($node.Value -match '[\\/]{2}|::|^\s*[a-z][a-z0-9+.-]+:|win32_product|startinfo|environmentvar') { Change 'it looks outside the files here' }
                }
                'ExpandableStringExpressionAst' {
                    if ($node.Value -match '[\\/]\s*\$' ) { Change 'it works out a place' }
                    foreach ($n in $node.NestedExpressions) {
                        if ($n -isnot [Management.Automation.Language.VariableExpressionAst] -or $n.VariablePath.UserPath -in '_','PSItem','null','true','false') { Change 'it works out a text' }
                    }
                }
                'BinaryExpressionAst' { if ("$($node.Operator)" -notmatch $compare) { Change 'it works something out' } }
                'UnaryExpressionAst' { if ("$($node.TokenKind)" -notin 'Not','Exclaim','Minus') { Change 'it changes a value' } }
                'MemberExpressionAst' { if ($node.Static) { Change 'it uses a .NET type' } }
                'InvokeMemberExpressionAst' {
                    if ($node.Expression -isnot [Management.Automation.Language.TypeExpressionAst] -or $node.Expression.TypeName.FullName -ne 'math' -or "$($node.Member)" -notin 'Round','Floor','Ceiling') { Change 'it calls a method' }
                }
                'TypeExpressionAst' { if ($node.TypeName.FullName -ne 'math') { Change 'it uses a .NET type' } }
            }
        }
        'LOOKS'
        """;

    // Fixed text; the command itself travels beside it (never inside it), so nothing in it can break out.
    const string Runner = """
        $ProgressPreference = 'SilentlyContinue'
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $Desktop = $env:SHIKI_DESKTOP; $Documents = $env:SHIKI_DOCUMENTS; $Downloads = $env:SHIKI_DOWNLOADS; $Pictures = $env:SHIKI_PICTURES
        $shikiCommand = $env:SHIKI_COMMAND
        Get-ChildItem Env:SHIKI_* | Remove-Item
        """;
    const string Hidden = Runner + "\n& ([ScriptBlock]::Create($shikiCommand)) 2>&1 | Out-String -Width 170";
    const string Shown = Runner + "\nWrite-Host \"PS $PWD> $shikiCommand\" -ForegroundColor Cyan\n. ([ScriptBlock]::Create($shikiCommand))";

    static (string Command, Verdict Verdict)? _last;

    /// <summary>Sorts a command without running any of it.</summary>
    public static async Task<Verdict> Check(string command, CancellationToken ct = default)
    {
        if (_last is { } last && last.Command == command) return last.Verdict;
        var verdict = await Sort(command, ct);
        _last = (command, verdict);
        return verdict;
    }

    internal static async Task<Verdict> Sort(string command, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command)) return new(Kind.Broken, "there's no command");
        if (command.Length > Longest) return new(Kind.Broken, $"it's longer than {Longest} letters, too long to read on a card; do it in smaller steps");
        // Letters that don't show, or turn the text round: what's read on the card must be what runs.
        if (command.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t') || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.PrivateUse))
            return new(Kind.Broken, "it has letters in it that can't be seen");
        // PowerShell skips a ` (and cmd a ^) in the middle of a word.
        var plain = Regex.Replace(command, "[`^]", "");
        foreach (var (pattern, why) in NeverRules)
            if (pattern.IsMatch(command) || pattern.IsMatch(plain)) return new(Kind.Never, why);
        var (text, _, timedOut) = await Start(Sorter, command, 20, ct);
        text = text.Trim();
        if (text == "LOOKS") return new(Kind.Looks, "it only looks");
        if (text.StartsWith("BROKEN ")) return new(Kind.Broken, "PowerShell can't read it: " + text[7..]);
        return new(Kind.Changes, timedOut || !text.StartsWith("CHANGES ") ? "it couldn't be checked" : text[8..]);
    }

    /// <summary>Runs it out of sight; what it printed (secrets hidden, cut when long).</summary>
    public static async Task<(string Text, bool Worked)> Run(string command, int seconds = 45, CancellationToken ct = default)
    {
        var (text, exit, timedOut) = await Start(Hidden, command, seconds, ct);
        text = Core.Ai.PrivacyGuard.Clean(text.Replace("\r\n", "\n").Trim()).Text;
        if (text.Length > MostWords) text = text[..MostWords] + $"\n…(cut: {text.Length - MostWords:N0} more letters)";
        if (timedOut) return ($"It was still running after {seconds} seconds, so it was stopped. {text}".Trim(), false);
        return (text.Length == 0 ? "It ran and printed nothing." : text, exit == 0);
    }

    /// <summary>Opens a PowerShell window with the command and what it prints; the window stays open.</summary>
    public static void Show(string command)
    {
        var start = Prepare(Shown, command);
        start.ArgumentList.Insert(0, "-NoExit");
        using var _ = Process.Start(start);
    }

    static ProcessStartInfo Prepare(string script, string command)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var start = new ProcessStartInfo(Exe) { UseShellExecute = false, WorkingDirectory = home };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) }) start.ArgumentList.Add(arg);
        start.Environment["SHIKI_COMMAND"] = command;
        start.Environment["SHIKI_DESKTOP"] = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        start.Environment["SHIKI_DOCUMENTS"] = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        start.Environment["SHIKI_PICTURES"] = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        start.Environment["SHIKI_DOWNLOADS"] = Path.Combine(home, "Downloads");
        return start;
    }

    static async Task<(string Text, int Exit, bool TimedOut)> Start(string script, string command, int seconds, CancellationToken ct)
    {
        var start = Prepare(script, command);
        start.ArgumentList.Insert(0, "-NonInteractive");
        start.CreateNoWindow = true;
        start.RedirectStandardOutput = start.RedirectStandardError = start.RedirectStandardInput = true;
        start.StandardOutputEncoding = Encoding.UTF8;
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var words = new StringBuilder();
        // Kept as it comes, up to a limit: a command that never stops printing can't fill the memory.
        process.OutputDataReceived += (_, e) => { lock (words) if (e.Data != null && words.Length < 200_000) words.Append(e.Data).Append('\n'); };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        bool timedOut = false;
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (Exception) { /* It ended by itself. */ }
            ct.ThrowIfCancellationRequested();
            timedOut = true;
        }
        lock (words) return (words.ToString(), timedOut ? -1 : process.ExitCode, timedOut);
    }
}
