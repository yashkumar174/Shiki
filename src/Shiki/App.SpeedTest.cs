using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Shiki.Core;
using Shiki.Core.Ai;
using Shiki.Shell;

namespace Shiki;

/// <summary>
/// The speed test: the same few web tasks every time, run one after another in Shiki's browser,
/// each one timed (whole run, turns with Claude, thinking, doing). Results go to
/// speed-tests\results.csv in Shiki's data folder, so a change can be compared with numbers.
/// </summary>
public partial class App
{
    static readonly (string Name, string Task)[] SpeedTasks =
    [
        ("wiki-search", "Go to https://en.wikipedia.org/wiki/Main_Page. Use the search box on the page (type into it and press Enter) to search for Pune, open the article and tell me its population."),
        ("hn-top", "Open https://news.ycombinator.com and tell me the titles of the top 3 stories."),
        ("form", "Go to https://httpbin.org/forms/post and fill in: customer name Riya, telephone 9100000000, e-mail riya@example.com, size Large, toppings Bacon and Onion, delivery time 19:30, comments \"ring twice\". Then submit the order."),
        ("books", "Go to https://books.toscrape.com, open the Travel category and tell me the cheapest book there and its price."),
        ("wiki-two", "On Wikipedia, find the heights of Mount Everest and of K2 and tell me the difference in metres."),
        ("quotes", "Go to https://quotes.toscrape.com, go to page 2 and tell me who said the first quote there."),
    ];

    bool _speedTesting;

    async Task RunSpeedTest(string label)
    {
        if (_speedTesting || ClaudeKey.Read() is not { } key) { Log.Info("speed-test: already running, or no Claude key"); return; }
        _speedTesting = true;
        var folder = Path.Combine(Log.DataDir, "speed-tests");
        Directory.CreateDirectory(folder);
        var csv = Path.Combine(folder, "results.csv");
        if (!File.Exists(csv)) File.WriteAllText(csv, "when,label,task,seconds,turns,thinking_s,doing_s,actions,cost_usd,answer\n");
        var rows = new List<(string Name, WebAgent Agent)>();
        try
        {
            foreach (var (name, task) in SpeedTasks)
            {
                // Asked to send or submit, the test says no: it measures the work up to there.
                var agent = new WebAgent(async ct => BrowserBridge.Current is { Connected: true } own ? own : await ShikiBrowser.Start(ct), _ => Task.FromResult(false));
                string answer;
                try { answer = await agent.Run(task, key); }
                catch (Exception ex) { answer = "failed: " + ex.Message; }
                rows.Add((name, agent));
                string Csv(string s) => "\"" + s.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
                File.AppendAllText(csv, string.Join(",",
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), Csv(label), name,
                    agent.Total.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture), agent.Turns,
                    agent.Thinking.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture), agent.Doing.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture),
                    agent.Steps, agent.Cost.ToString("0.000", CultureInfo.InvariantCulture), Csv(answer.Length > 160 ? answer[..160] : answer)) + "\n");
                Log.Info($"speed-test {label} {name}: {agent.Total.TotalSeconds:0.0} s, {agent.Turns} turns, thinking {agent.Thinking.TotalSeconds:0.0} s, doing {agent.Doing.TotalSeconds:0.0} s");
                _settings.AiSpentUsd += agent.Cost;
            }
            var total = rows.Sum(r => r.Agent.Total.TotalSeconds);
            Log.Info($"speed-test {label} done: {total:0.0} s for {rows.Count} tasks ({total / Math.Max(1, rows.Count):0.0} s each), {rows.Sum(r => r.Agent.Turns)} turns, ${rows.Sum(r => r.Agent.Cost):0.000}");
            _settings.Save();
        }
        finally { _speedTesting = false; }
    }
}
