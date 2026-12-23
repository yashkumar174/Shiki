using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Shiki.Core.Voice;

/// <summary>
/// Does this start with the cat's name ("Hey Latte, merge my PDFs")? The name isn't part of the
/// request, so it's taken off, allowing small spelling slips.
/// </summary>
public static class WakeMatcher
{
    static readonly string[] Greetings = ["hey", "hi", "hello", "okay", "ok"];

    /// <summary>Lower case, letters and digits only, single spaces: "Hey, Latte!" becomes "hey latte".</summary>
    public static string Normalize(string text) =>
        string.Join(" ", Regex.Replace(text.ToLowerInvariant(), @"[^a-z0-9 ]", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The phrases that count as calling the cat.</summary>
    public static IEnumerable<string> Phrases(string name)
    {
        var n = Normalize(name);
        return n.Length == 0 ? [] : Greetings.Select(g => $"{g} {n}");
    }

    /// <returns>Hit when it starts with the cat's name; After is whatever was said after it ("merge my PDFs").</returns>
    public static (bool Hit, string After) Match(string heard, string name)
    {
        var words = heard.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var plain = words.Select(Normalize).ToList();
        var phrases = Phrases(name).Select(p => p.Replace(" ", "")).ToList();
        int used = 0;
        // Whisper may split or join words ("hey lot a", "heylatte"): try the first one to four words glued together.
        for (int k = 1; k <= Math.Min(4, words.Length) && used == 0; k++)
        {
            var start = string.Concat(plain.Take(k));
            if (start.Length == 0) continue;
            if (phrases.Any(phrase => Distance(start, phrase) <= Slack(phrase))) used = k;
        }
        if (used == 0) return (false, "");
        var rest = string.Join(" ", words.Skip(used)).TrimStart(',', '.', '!', '?', ' ', '-');
        return (true, rest.Length > 1 ? char.ToUpperInvariant(rest[0]) + rest[1..] : rest);
    }

    /// <summary>
    /// Spelling slips allowed: none for short phrases ("heymax" mustn't match "heyman"), one for
    /// most ("heylatte" / "heylattee"), two for long ones.
    /// </summary>
    static int Slack(string phrase) => phrase.Length >= 12 ? 2 : phrase.Length >= 7 ? 1 : 0;

    static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int previous = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int keep = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), previous + (a[i - 1] == b[j - 1] ? 0 : 1));
                previous = keep;
            }
        }
        return row[b.Length];
    }
}
