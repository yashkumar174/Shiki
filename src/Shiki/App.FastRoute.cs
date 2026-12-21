using System;
using System.Text.RegularExpressions;
using Shiki.Core;
using Shiki.Core.Ai;

namespace Shiki;

/// <summary>
/// The fast route for clear web tasks ("find the cheapest earbuds on Flipkart", "go to
/// wikipedia.org and tell me…"): straight to the web agent, without first asking the chat model
/// what to do and without a card. Anything that would send, book, buy or delete still goes the
/// usual way, with a card.
/// </summary>
public partial class App
{
    /// <summary>Sites people name by name, and any web address ("httpbin.org").</summary>
    static readonly Regex Site = new(
        @"\b(amazon|flipkart|myntra|ajio|nykaa|meesho|wikipedia|redbus|makemytrip|goibibo|ixigo|cleartrip|irctc|zomato|swiggy|imdb|github|reddit|linkedin|naukri|indeed|booking|airbnb|tripadvisor|quora|stack ?overflow|medium|hacker ?news|google flights|bookmyshow|croma|reliance digital|tata cliq|zepto|blinkit|bigbasket)\b"
        + @"|\b[a-z0-9-]+\.(com|in|org|net|io|co|gov|edu|ai|app|dev|info|me|tv)(\.[a-z]{2})?\b",
        RegexOptions.IgnoreCase);

    /// <summary>Words that ask for something to be found, read or worked out on a site.</summary>
    static readonly Regex Wants = new(
        @"\b(find|search|look up|look for|check|compare|tell me|what is|what's|whats|how much|how many|which|who|when|price|prices|cheapest|best|top|list|get me|show me|summari[sz]e|read|fill|go to|go on|on)\b",
        RegexOptions.IgnoreCase);

    /// <summary>A clear web task, safe to start at once: the way to do it, or null for the usual route.</summary>
    Action? WebTask(string said, string words)
    {
        if (!_settings.AiEnabled || !ClaudeKey.Exists) return null;
        if (!Site.IsMatch(said) || !Wants.IsMatch(said)) return null;
        // Sending, booking, buying, deleting: the chat, with its card.
        if (CatChat.Risky(said)) return null;
        // Things that are already instant (a YouTube or Google search, opening a site) stay instant.
        if (Instant(words) != null) return null;
        // Just "open flipkart": opening a page is the instant path's job.
        if (Regex.IsMatch(words, @"^(open|launch|go to|visit)( the)? \S+( website| site)?$")) return null;
        AiLog.Write("fast route", said);
        return () =>
        {
            Chat.Say(new CatDid("\uE774", "On it, in the browser."));
            var started = StartWebAgent(said);
            Log.Info("Fast route: " + started);
        };
    }
}
