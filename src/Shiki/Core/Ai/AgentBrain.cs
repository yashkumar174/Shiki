using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Models.Messages;

namespace Shiki.Core.Ai;

/// <summary>One thing Claude wants done.</summary>
public sealed record AgentUse(string ID, string Name, string? Toolset, JsonElement Input);

/// <summary>What Claude answered: its message to send back with the results, what it wants done, and its words if nothing.</summary>
public sealed record AgentReply(List<ContentBlockParam> Echo, List<AgentUse> Uses, string Said, bool Refused, long SentIn, long Cached, long Out, TimeSpan Took);

/// <summary>
/// The thinking behind both agents (websites and desktop apps). Each action starts the moment it's
/// written, while Claude is still writing the next one. It runs on Sonnet: measured in December 2026,
/// Haiku answered a little sooner but took more steps, so tasks were slower (websites) or given up
/// half-way (a longer form in an app).
/// </summary>
public sealed class AgentBrain(string key)
{
    /// <summary>US dollars per million tokens.</summary>
    public sealed record Mind(string Model, string Name, double Input, double Output, double CacheWrite, double CacheRead, bool Thinks);

    public static readonly Mind Quick = new("claude-haiku-5-5", "Claude Haiku 5.5", 0.10, 0.50, 0.125, 0.01, false);
    public static readonly Mind QuickThinking = Quick with { Thinks = true };
    public static readonly Mind Careful = new("claude-sonnet-5-5", "Claude Sonnet 5.5", 2.0, 10.0, 2.5, 0.10, true);

    /// <summary>Dev aid for the speed tests: always this one.</summary>
    public static Mind? Only { get; set; }

    readonly AnthropicClient _client = new() { ApiKey = key };

    public Mind Now { get; } = Only ?? Careful;
    public double Cost { get; private set; }
    public int Turns { get; private set; }
    public TimeSpan Thinking { get; private set; }

    // Where the last request's part to keep ended, and whether Claude takes such marks at all.
    int _kept;
    bool _marks = true;

    /// <summary>
    /// Asks for the next step. Each action goes to act as soon as it's complete, one at a time, in order.
    /// The first "stable" messages won't change any more: Claude keeps those, with the instructions, and
    /// reads them again for a twentieth of the price. (Older screens are cut to a line later on, so
    /// keeping everything up to the end meant paying extra every step for something never read again.)
    /// </summary>
    public async Task<AgentReply> Ask(string system, List<ToolUnion> tools, List<MessageParam> messages, int stable, Func<AgentUse, Task> act, CancellationToken stop)
    {
        try
        {
            var reply = await AskOnce(system, tools, _marks ? Marked(messages, _kept, stable) : messages, act, stop);
            _kept = stable;
            return reply;
        }
        catch (Anthropic.Exceptions.AnthropicBadRequestException ex) when (_marks && ex.Message.Contains("cache", StringComparison.OrdinalIgnoreCase))
        {
            // Refused before anything was done: the same step again, plainly.
            Log.Error("Claude refused the marks for what to keep; going on without them", ex);
            _marks = false;
            return await AskOnce(system, tools, messages, act, stop);
        }
    }

    /// <summary>
    /// The conversation with a mark at the end of each part to keep: the one from the step before
    /// (to read it again, however much came after) and the new one. The messages themselves stay as they are.
    /// </summary>
    internal static List<MessageParam> Marked(List<MessageParam> messages, params int[] ends)
    {
        var marked = messages.ToList();
        foreach (int end in ends.Distinct())
        {
            if (end < 1 || end > messages.Count) continue;
            var blocks = CatChat.Blocks(messages[end - 1]).ToList();
            for (int i = blocks.Count - 1; i >= 0; i--)
            {
                // (Thinking can't carry one, and the computer's own actions are left as they came.)
                ContentBlockParam? with = blocks[i].TryPickText(out var text) && text.Text.Length > 0 ? text with { CacheControl = new CacheControlEphemeral() }
                    : blocks[i].TryPickToolResult(out var result) && result.ToolsetName == null ? result with { CacheControl = new CacheControlEphemeral() }
                    : blocks[i].TryPickToolUse(out var use) && use.ToolsetName == null ? use with { CacheControl = new CacheControlEphemeral() } : null;
                if (with == null) continue;
                blocks[i] = with;
                marked[end - 1] = messages[end - 1].TryPickAssistant(out _) ? new AssistantMessageParam { Content = blocks } : new UserMessageParam { Content = blocks };
                break;
            }
        }
        return marked;
    }

    async Task<AgentReply> AskOnce(string system, List<ToolUnion> tools, List<MessageParam> messages, Func<AgentUse, Task> act, CancellationToken stop)
    {
        // One slow answer mustn't hang the agent: two minutes per step at most.
        using var step = CancellationTokenSource.CreateLinkedTokenSource(stop);
        step.CancelAfter(TimeSpan.FromMinutes(2));
        var clock = Stopwatch.StartNew();
        var aggregator = new Anthropic.Helpers.MessageContentAggregator();
        var todo = Channel.CreateUnbounded<AgentUse>();
        var uses = new List<AgentUse>();
        bool lost = false;
        async Task Do()
        {
            await foreach (var use in todo.Reader.ReadAllAsync(stop))
            {
                if (lost) return;
                await act(use);
            }
        }
        var doing = Do();
        try
        {
            ToolUseBlock? open = null;
            var json = new StringBuilder();
            await foreach (var ev in _client.Messages.CreateStreaming(new MessageCreateParams
            {
                Model = Now.Model,
                MaxTokens = 8000,
                System = new List<TextBlockParam> { new() { Text = system, CacheControl = _marks ? new CacheControlEphemeral() : null } },
                Tools = tools,
                Messages = messages,
                // Low effort: quick steps; every action shows what came of it, so mistakes are seen.
                OutputConfig = new OutputConfig { Effort = Effort.Low },
                Thinking = Now.Thinks ? new ThinkingConfigAdaptive() : new ThinkingConfigDisabled(),
            }, step.Token).CollectAsync(aggregator))
            {
                if (ev.TryPickContentBlockStart(out var start))
                {
                    open = start.ContentBlock.TryPickToolUse(out var use) ? use : null;
                    json.Clear();
                }
                else if (open != null && ev.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickInputJson(out var piece)) json.Append(piece.PartialJson);
                else if (open != null && ev.TryPickContentBlockStop(out _))
                {
                    // Cut off half-way (out of room): not a whole action, so it isn't done.
                    if (Parse(json.ToString()) is { } input)
                    {
                        var ready = new AgentUse(open.ID, open.Name, open.ToolsetName, input);
                        uses.Add(ready);
                        todo.Writer.TryWrite(ready);
                    }
                    open = null;
                }
                // Something in the app or browser broke badly: no point listening on.
                if (doing.IsFaulted) break;
            }
        }
        catch
        {
            // The answer broke off: what was still to be done isn't, and nothing is left running behind.
            lost = true;
            todo.Writer.TryComplete();
            try { await doing; } catch (Exception ex) when (ex is not OutOfMemoryException) { }
            throw;
        }
        todo.Writer.TryComplete();
        var took = clock.Elapsed;
        Thinking += took;
        Turns++;
        await doing;

        var response = aggregator.Message();
        var u = response.Usage;
        long written = u.CacheCreationInputTokens ?? 0, read = u.CacheReadInputTokens ?? 0;
        Cost += (u.InputTokens * Now.Input + written * Now.CacheWrite + read * Now.CacheRead + u.OutputTokens * Now.Output) / 1_000_000;
        var echo = new List<ContentBlockParam>();
        var said = new StringBuilder();
        foreach (var block in response.Content)
        {
            if (block.TryPickText(out var text))
            {
                echo.Add(new TextBlockParam { Text = text.Text });
                said.Append(text.Text);
            }
            else if (block.TryPickThinking(out var thinking)) echo.Add(new ThinkingBlockParam { Thinking = thinking.Thinking, Signature = thinking.Signature });
            else if (block.TryPickRedactedThinking(out var redacted)) echo.Add(new RedactedThinkingBlockParam { Data = redacted.Data });
            else if (block.TryPickToolUse(out var use) && uses.Any(w => w.ID == use.ID))
                echo.Add(new ToolUseBlockParam { ID = use.ID, Name = use.Name, Input = use.Input, ToolsetName = use.ToolsetName });
        }
        return new AgentReply(echo, uses, said.ToString().Trim(), response.StopReason == "refusal", u.InputTokens + written + read, read, u.OutputTokens, took);
    }

    /// <summary>
    /// Now and then Claude writes an action out as words ("done({...})") instead of doing it.
    /// A written "done" gives its summary; anything else gives null in Summary and has to be asked for again.
    /// </summary>
    public static (bool Written, string? Summary) Unsaid(string said, IEnumerable<string> tools)
    {
        var m = System.Text.RegularExpressions.Regex.Match(said, @"(?:^|\n)\s*`{0,3}(\w+)\s*\(\s*(\{.*\})\s*\)?\s*;?\s*`{0,3}\s*$", System.Text.RegularExpressions.RegexOptions.Singleline);
        if (!m.Success || !tools.Contains(m.Groups[1].Value)) return (false, null);
        var summary = m.Groups[1].Value == "done" && Parse(m.Groups[2].Value) is { ValueKind: JsonValueKind.Object } input && input.TryGetProperty("summary", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
        return (true, summary);
    }

    static JsonElement? Parse(string json)
    {
        try { return JsonDocument.Parse(json.Trim().Length == 0 ? "{}" : json).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }
}
