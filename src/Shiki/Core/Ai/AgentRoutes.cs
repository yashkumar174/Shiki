using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Shiki.Core.Ai;

/// <summary>
/// How tasks were done last time, so the next one like it goes straight there: the sites and apps
/// opened, and the names of the buttons and boxes used. Kept on this PC only, never what was typed
/// or what the pages said. It's a hint for Claude, nothing more: every check and question stays.
/// </summary>
public static class AgentRoutes
{
    public sealed record Route(string Kind, string[] Words, string[] Steps, int Turns, DateTime When);

    const int Most = 100, KeepDays = 90, MostSteps = 14;
    static readonly object Lock = new();

    public static bool On { get; set; } = true;
    public static string File { get; set; } = Path.Combine(Log.DataDir, "agent-routes.json");

    static readonly HashSet<string> Small = [.. "a an the and or of in on at to from for with by is are was were be it its this that my me i you your please can could would tell show give find get open go look what who which how when where there then just now do did does not dont saying say http https www com org net co en html".Split(' ')];

    /// <summary>A task's telling words, in a plain form ("stories" and "story" are one).</summary>
    public static string[] WordsOf(string task) =>
        [.. Regex.Matches(task.ToLowerInvariant().Replace("'", ""), @"[\p{L}]{2,}").Select(m => m.Value).Where(w => !Small.Contains(w))
            .Select(w => w.EndsWith("ies") && w.Length > 4 ? w[..^3] + "y" : w.EndsWith('s') && !w.EndsWith("ss") && w.Length > 3 ? w[..^1] : w).Distinct().Take(40)];

    static double Alike(string[] a, string[] b)
    {
        int shared = a.Intersect(b).Count();
        return shared < 2 ? 0 : (double)shared / a.Union(b).Count();
    }

    static Route? Nearest(List<Route> all, string kind, string[] words) =>
        all.Where(r => r.Kind == kind).Select(r => (Route: r, How: Alike(r.Words, words))).Where(r => r.How >= 0.5)
            .OrderByDescending(r => r.How).ThenByDescending(r => r.Route.When).Select(r => r.Route).FirstOrDefault();

    /// <summary>The way a task like this went last time, as a note to put after the task; empty when there's none.</summary>
    public static string Hint(string kind, string task)
    {
        if (!On) return "";
        Route? route;
        lock (Lock) route = Nearest(Load(), kind, WordsOf(task));
        if (route == null) return "";
        Log.Info($"Agent: going by how a task like this was done before ({route.Steps.Length} steps, {route.Turns} turns)");
        return "\n\nShiki's own note of how a task like this was done before. It's only a hint: the details differ this time, pages and windows change, so go by what you see, and ask first exactly as always. Skip any detour:\n"
            + string.Join("\n", route.Steps.Select((s, i) => $"{i + 1}. {s}"));
    }

    /// <summary>A task finished: a good, quicker way is kept; a way that led nowhere is forgotten.</summary>
    public static void Learn(string kind, string task, IReadOnlyList<string> steps, int turns, bool worked)
    {
        if (!On) return;
        try
        {
            lock (Lock)
            {
                var words = WordsOf(task);
                var all = Load();
                var before = Nearest(all, kind, words);
                // Collapse repeats ("Scroll", "Scroll"), and leave out tasks too long to be a good example.
                var way = steps.Where((s, i) => i == 0 || steps[i - 1] != s).ToArray();
                bool keep = worked && words.Length >= 2 && way.Length is > 0 and <= MostSteps;
                if (!keep && (worked || before == null)) return;
                if (keep && before != null && before.Turns < turns)
                {
                    // The old way was quicker: it stays (and stays fresh).
                    all[all.IndexOf(before)] = before with { When = DateTime.Now };
                }
                else
                {
                    if (before != null) all.Remove(before);
                    if (keep) all.Add(new Route(kind, words, way, turns, DateTime.Now));
                }
                Directory.CreateDirectory(Path.GetDirectoryName(File)!);
                var temp = File + ".tmp";
                System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(all.OrderByDescending(r => r.When).Take(Most)));
                System.IO.File.Move(temp, File, overwrite: true);
            }
        }
        catch (Exception ex) { Log.Error("Keeping how a task was done", ex); }
    }

    /// <summary>Forgets every route (when it's switched off).</summary>
    public static void Forget()
    {
        lock (Lock)
            try { System.IO.File.Delete(File); }
            catch (Exception ex) { Log.Error("Forgetting how tasks were done", ex); }
    }

    static List<Route> Load()
    {
        try
        {
            if (!System.IO.File.Exists(File)) return [];
            var since = DateTime.Now.AddDays(-KeepDays);
            return (JsonSerializer.Deserialize<List<Route>>(System.IO.File.ReadAllText(File)) ?? []).Where(r => r.When > since).ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>An address without what's personal in it: search words, ids and codes become "…".</summary>
    public static string Address(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) return "";
        var path = string.Join("/", uri.AbsolutePath.Split('/').Select(p =>
            p.Length > 40 || p.Contains('@') || p.Contains("%40") || Regex.IsMatch(p, @"\d{5,}") || !Regex.IsMatch(p, @"^[\w.~%()+,!:-]*$") ? "…" : p));
        var query = string.Join("&", uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Take(6)
            .Select(q => q.Split('=')[0]).Where(k => Regex.IsMatch(k, @"^\w{1,20}$")).Select(k => k + "=…"));
        return $"{uri.Scheme}://{uri.Authority}{path}{(query.Length > 0 ? "?" + query : "")}";
    }

    /// <summary>A button's or box's name, if it's plain and short (a page can't slip a message in here).</summary>
    public static string Name(string label)
    {
        var name = Regex.Replace(label, @"\s+", " ").Trim();
        return name.Length is > 0 and <= 30 && name.Split(' ').Length <= 4 && Regex.IsMatch(name, @"^[\p{L}\p{M} &+/'-]+$") ? $" \"{name}\"" : "";
    }
}
