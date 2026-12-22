using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Shiki.Core.Ai;

/// <summary>
/// The app in front as a numbered list of controls, and those controls used directly. Numbers
/// are from the latest list.
/// </summary>
public interface IAgentControls
{
    Task<string> Read(CancellationToken ct);
    /// <summary>The list once the app has finished reacting to what was just done.</summary>
    Task<string> Settled(CancellationToken ct);
    /// <summary>Opens something, waits for its window (at most this many milliseconds), and lists it.</summary>
    Task<string> Opened(Func<string> open, int most, CancellationToken ct);
    Task<string> Click(int n, string how, CancellationToken ct);
    /// <param name="n">The box, or null for wherever the keyboard is.</param>
    /// <param name="add">Add to what's there, or replace it; null picks what fits the box.</param>
    Task<string> Type(int? n, string text, bool? add, CancellationToken ct);
    Task<string> Choose(int n, string option, CancellationToken ct);
    Task<string> Press(string keys, int times, CancellationToken ct);
    Task<string> Scroll(int? n, bool down, CancellationToken ct);
    Task<string> Switch(string title, CancellationToken ct);

    /// <summary>What pressing this would do that needs the person's yes first (send, delete, pay…); null when harmless.</summary>
    string? Risk(int n);
    string? RiskAt(int x, int y);
    string? RiskOfKeys(string keys);
    /// <summary>The keyboard is in a password or code box.</summary>
    bool KeyboardInSecret();
}

/// <summary>Which buttons need a yes first, going by the words on them.</summary>
public static class AgentRisk
{
    const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    static readonly Regex Risky = new(
        @"\b(send|submit|post|publish|pay|buy|purchase|place order|order now|check ?out|book|reserve|confirm|delete|remove|erase|uninstall|install|unsubscribe|subscribe|transfer|sign up|register|accept|agree|share|upload|sign out|log ?out|shut ?down|restart|reset|discard|overwrite|call|join now)\b"
        + @"|\bdon.?t save\b|\bempty recycle bin\b|\breplace the files?\b|^format(…|\.\.\.)?$|^order$", Any);

    // "Send to back", "Post-it", "Delete" in a list of undoable edits… stay risky: a question too many is better than one too few.
    static readonly Regex Harmless = new(@"^(address book|notebook|call history|reset (zoom|filters?|view)|share price)$", Any);

    static readonly Regex Enter = new(@"^(send|send now|send message|post|publish|submit|pay|pay now|buy now|place order|reply|comment)\b(?! to\b)", Any);

    static readonly Regex Yes = new(@"^&?(yes|ok|okay|continue|proceed|allow|yes to all|do it|next)$", Any);

    static readonly Regex Question = new(
        @"\b(delete|remove|erase|uninstall|install|send|submit|pay|overwrite|replace|discard|permanently|reset|format|sign out|shut down|restart|changes to this|make changes)\b|can.?t be undone|cannot be undone|will be lost|lose (your|any|all|unsaved)", Any);

    static readonly Regex Hidden = new(@"\b(password|passcode|pass phrase|pin|m?pin|otp|one.?time (code|password)|cvv|cvc|card number|security code|verification code|upi pin)\b", Any);

    public static bool Button(string name) => Risky.IsMatch(name) && !Harmless.IsMatch(name.Trim());
    /// <summary>A button Enter would press, in a chat or a form.</summary>
    public static bool EnterPresses(string name) => Enter.IsMatch(name.Trim());
    public static bool Agrees(string name) => Yes.IsMatch(name.Trim());
    /// <summary>A dialog asking about something that can't be taken back.</summary>
    public static bool Asks(string words) => Question.IsMatch(words);
    public static bool Secret(string name) => Hidden.IsMatch(name);
}
