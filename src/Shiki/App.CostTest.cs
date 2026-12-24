using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Anthropic.Models.Messages;
using Shiki.Core;
using Shiki.Core.Ai;

namespace Shiki;

public partial class App
{
    /// <summary>
    /// Dev aid ("--agent-test cost"): tests can't read the person's Claude key, and what an agent asks
    /// Claude to keep really is the same in the next step (otherwise it's paid for in full). No Claude.
    /// </summary>
    static void CostTest()
    {
        int ok = 0, bad = 0;
        void Check(string what, bool good, string? seen = null)
        {
            if (good) ok++; else bad++;
            if (!good) Log.Info($"cost-test FAILED {what}{(seen == null ? "" : $": {seen}")}");
        }
        try
        {
            Check("the person's key can't be read in a test", ClaudeKey.Testing && ClaudeKey.Read() == ClaudeKey.ForTests());
            Check("without a key of its own a test has none", Environment.GetEnvironmentVariable("SHIKI_TEST_KEY") != null || ClaudeKey.ForTests() == null);

            static string Json(MessageParam m) => JsonSerializer.Serialize(m);
            static int Marks(IEnumerable<MessageParam> all) => all.Sum(m => Json(m).Split("\"cache_control\":{").Length - 1);
            // The same words, without the marks: that's what has to match from one step to the next.
            static string Plain(MessageParam m) => Json(m).Replace(",\"cache_control\":{\"type\":\"ephemeral\"}", "").Replace("\"cache_control\":{\"type\":\"ephemeral\"},", "");

            MessageParam Say(int turn) => new AssistantMessageParam { Content = new List<ContentBlockParam> { new ToolUseBlockParam { ID = $"t{turn}", Name = "press", Input = new Dictionary<string, JsonElement>() } } };
            MessageParam Seen(int turn, bool whole) => new UserMessageParam { Content = new List<ContentBlockParam> { new ToolResultBlockParam { ToolUseID = $"t{turn}", Content = whole ? $"Pressed. The window now: {turn} …" : "Pressed." } } };
            // Both agents' ways: the newest window whole (apps), the newest three pages whole (websites).
            foreach (int keep in new[] { 1, 3 })
            {
                List<MessageParam> messages = [new UserMessageParam { Content = new List<ContentBlockParam> { new TextBlockParam { Text = "The task: draw a cat" } } }];
                var older = new List<(int Index, int Turn, bool Done)>();
                List<string>? kept = null;
                int last = 0, grew = 0;
                for (int turn = 0; turn < 12; turn++)
                {
                    for (int o = 0; o < older.Count - keep; o++)
                        if (!older[o].Done)
                        {
                            messages[older[o].Index] = Seen(older[o].Turn, false);
                            older[o] = older[o] with { Done = true };
                        }
                    int stable = ComputerAgent.Stable(older.Count + 1 > keep ? older.Where(o => !o.Done).Select(o => o.Index) : [], messages.Count);
                    if (kept != null) Check($"keep {keep}, step {turn}: what was kept is still the same", messages.Take(kept.Count).Select(Plain).SequenceEqual(kept));
                    var before = messages.Select(Json).ToList();
                    var sent = AgentBrain.Marked(messages, last, stable);
                    Check($"keep {keep}, step {turn}: at most two marks, besides the instructions", Marks(sent) is >= 1 and <= 2, $"{Marks(sent)}, {last} and {stable} of {messages.Count}");
                    Check($"keep {keep}, step {turn}: only marks were added", sent.Select(Plain).SequenceEqual(before) && messages.Select(Json).SequenceEqual(before));
                    if (stable > last) grew++;
                    kept = messages.Take(stable).Select(Plain).ToList();
                    last = stable;
                    messages.Add(Say(turn));
                    messages.Add(Seen(turn, true));
                    older.Add((messages.Count - 1, turn, false));
                }
                Check($"keep {keep}: the kept part grows with the task", grew >= 9, $"{grew} of 12");
            }
            // The computer's own actions and thinking never carry a mark; nothing to mark is fine.
            List<MessageParam> odd = [new AssistantMessageParam { Content = new List<ContentBlockParam> { new ThinkingBlockParam { Thinking = "x", Signature = "y" }, new ToolUseBlockParam { ID = "c", Name = "click", ToolsetName = "computer", Input = new Dictionary<string, JsonElement>() } } }];
            Check("no mark where there can't be one", Marks(AgentBrain.Marked(odd, 0, 1, 9)) == 0);
        }
        catch (Exception ex)
        {
            bad++;
            Log.Error("cost-test", ex);
        }
        Log.Info($"cost-test: {ok} ok, {bad} failed");
    }
}
