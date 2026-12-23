using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Shiki.Core;

/// <summary>
/// The videos YouTube finds for some words, read from its own results page (no key, no Claude), so
/// "play … on YouTube" opens the video itself and it starts playing.
/// </summary>
public static class YouTube
{
    public sealed record Video(string Id, string Title)
    {
        public string Link => $"https://www.youtube.com/watch?v={Id}";
    }

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };

    /// <summary>What was searched for last, so "play the first one" knows which.</summary>
    public static string? LastSearch { get; set; }

    public static string SearchLink(string words) => $"https://www.youtube.com/results?search_query={Uri.EscapeDataString(words)}";

    /// <summary>Best match first; empty when YouTube didn't answer or its page has changed.</summary>
    public static async Task<IReadOnlyList<Video>> Find(string words, CancellationToken ct = default)
    {
        try
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, SearchLink(words));
            ask.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            ask.Headers.TryAddWithoutValidation("Accept-Language", "en");
            using var answer = await Http.SendAsync(ask, ct);
            answer.EnsureSuccessStatusCode();
            var found = Read(await answer.Content.ReadAsStringAsync(ct));
            if (found.Count == 0) Log.Info("YouTube's results page had no videos to read");
            return found;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            Log.Error("YouTube's search didn't answer", ex);
            return [];
        }
    }

    /// <summary>The videos in a results page, in order (adverts and channels left out).</summary>
    public static List<Video> Read(string page) =>
        Regex.Matches(page, @"""videoRenderer"":\{""videoId"":""(?<id>[\w-]{11})"".{0,4000}?""title"":\{""runs"":\[\{""text"":(?<title>""(?:[^""\\]|\\.)*"")", RegexOptions.Singleline)
            .Select(m => new Video(m.Groups["id"].Value, JsonSerializer.Deserialize<string>(m.Groups["title"].Value) ?? ""))
            .DistinctBy(v => v.Id).ToList();

    /// <summary>"Play X on YouTube", "YouTube pe X chalao", "play the YouTube video of X": the X. Null when it's something else.</summary>
    public static string? Asked(string words)
    {
        var m = Regex.Match(words, @"^(play|start|put on|chalao|bajao|watch) (?<q>.+?) (on|in|from) (the )?youtube$|^(play|watch) on youtube (?<q>.+)$|^open youtube and (play|search for and play) (?<q>.+)$|^youtube (pe|par) (?<q>.+?) (chalao|bajao|lagao|laga do)$|^(?<q>.+?) youtube (pe|par) (chalao|bajao|lagao|laga do)$", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var q = Regex.Replace(m.Groups["q"].Value, @"^(the |a |an |some )?(youtube )?(videos?|songs?) (of|by|called|named|about) |^(some|the) ", "", RegexOptions.IgnoreCase).Trim();
        // "Play it on YouTube", "play the first video on YouTube": only the talk so far says what.
        return q.Length < 2 || Regex.IsMatch(q, @"^(it|that|this|them|one|something|anything|music|video|videos|(the )?(first|second|third|next|last|same)( (one|video|song))?)$", RegexOptions.IgnoreCase) ? null : q;
    }
}
