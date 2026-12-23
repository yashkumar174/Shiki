using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Shiki.Core.Ai;

/// <summary>
/// A step the web agent hands to the person (which seat, a sign-in, a code, paying): when they've
/// finished it, told from what happens on the page, so nobody has to say "done". And what the
/// person's words mean when they do say something while it waits.
/// </summary>
public sealed class Handover
{
    /// <summary>What the page says about the person: how long ago they last did something in it (null: not yet), and whether they're in a frame Shiki can't see into.</summary>
    public readonly record struct Glance(string Address, TimeSpan? Touched, bool Moving, bool InFrame, string Text);

    readonly TimeSpan _quiet;
    string? _address, _text;
    DateTime? _last;

    /// <param name="round">How many times in a row this step was handed over: a page that needs several goes gets longer pauses.</param>
    public Handover(int round) => _quiet = TimeSpan.FromSeconds(Math.Min(20, 3.5 * Math.Pow(1.5, Math.Max(0, round))));

    public TimeSpan Quiet => _quiet;

    /// <summary>Looked at about once a second: true once the person has done something and then left the page alone for a moment.</summary>
    public bool Finished(Glance now, DateTime at)
    {
        // Between two pages: they pressed something, and it isn't there yet.
        if (now.Address.Length == 0)
        {
            if (_address != null) _last = at;
            return false;
        }
        if (_address != null && now.Address != _address) _last = at;
        _address = now.Address;
        // In a frame (a bank's box, a sign-in) their clicks can't be seen, only what changes around it.
        if (now.InFrame && _text != null && now.Text != _text) _last = at;
        _text = now.InFrame ? now.Text : null;
        if (now.Touched is { } ago && (_last == null || at - ago > _last)) _last = at - ago;
        // Scrolling around counts as not finished yet, but only once they've started.
        if (now.Moving && _last != null) _last = at;
        return _last is { } last && at - last >= _quiet;
    }

    static readonly string[] Go =
    [
        "done", "all done", "its done", "it is done", "im done", "i am done", "finished", "ready", "continue", "carry on", "go on", "proceed", "go ahead", "next", "keep going", "resume",
        "yes", "yeah", "yep", "ok", "okay", "ok done", "okay done", "yes done", "ho gaya", "ho gya", "hogaya", "kar diya", "kar liya", "aage badho", "aage chalo", "chalo", "haan", "han",
    ];
    static readonly string[] Off = ["stop", "stop it", "cancel", "cancel it", "leave it", "forget it", "never mind", "nevermind", "ruk jao", "rehne do", "band karo", "no", "no thanks"];
    // "I've selected the seat", "seat is booked", "I have paid": the step is done.
    static readonly Regex Told = new(@"^(i |ive |i have |seat |seats |the seat |payment )?(just |already )?(have |has |is |are )?(been )?(selected|picked|chosen|chose|booked|paid|signed|logged|entered|filled|typed|put|done|finished|completed|solved)\b", RegexOptions.IgnoreCase);

    /// <summary>What was said or typed while it waits for the person's step: true carry on, false stop, null something else.</summary>
    public static bool? Reply(string said)
    {
        var words = Regex.Replace(said.ToLowerInvariant().Replace("'", "").Replace("’", ""), @"[^a-z ]", " ");
        words = string.Join(" ", words.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        // "okay, I have selected the seat, please continue"
        words = Regex.Replace(words, @"^(okay|ok|yes|yeah|hey|now|so|haan) (?=.)", "");
        words = Regex.Replace(words, @"( now| please| thanks| thank you| you can)+$", "");
        if (words.Length == 0) return null;
        if (Off.Contains(words)) return false;
        if (Go.Contains(words)) return true;
        if (words.Split(' ').Length > 14) return null;
        if (Told.IsMatch(words)) return true;
        return Regex.IsMatch(words, @"^(you can |please )?(continue|proceed|carry on|go ahead|resume)\b") ? true : null;
    }
}
