using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Shiki.Core.Ai;

/// <summary>One line of a saved chat, in plain words (what the person and the cat said, what was done).</summary>
public sealed record SavedItem(
    string Kind,
    string? Text = null,
    bool Spoken = false,
    string? Glyph = null,
    List<string[]>? Rows = null,
    List<string>? Options = null,
    string? Picked = null,
    string? State = null,
    string? Outcome = null,
    List<SavedSource>? Sources = null);

public sealed record SavedSource(string Title, string Url);

/// <summary>A conversation with the cat, as it's kept on this PC.</summary>
public sealed class SavedChat
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime Started { get; set; }
    public DateTime Updated { get; set; }
    public double Cost { get; set; }
    public List<SavedItem> Items { get; set; } = [];
}

/// <summary>
/// The person's chats with the cat, kept as files in Shiki's data folder (chats\*.json) on this PC
/// only, so a chat is still there after a restart and older ones can be opened again.
/// </summary>
public static class ChatStore
{
    static string Folder => Path.Combine(Log.DataDir, "chats");
    static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public static void Save(SavedChat chat)
    {
        if (chat.Items.Count == 0 || chat.Id.Length == 0) return;
        try
        {
            Directory.CreateDirectory(Folder);
            var file = Path.Combine(Folder, chat.Id + ".json");
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(chat, Options));
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) { Log.Error("Saving the chat", ex); }
    }

    public static SavedChat? Load(string id)
    {
        try
        {
            var file = Path.Combine(Folder, id + ".json");
            return File.Exists(file) ? JsonSerializer.Deserialize<SavedChat>(File.ReadAllText(file)) : null;
        }
        catch (Exception ex)
        {
            Log.Error("Reading a saved chat", ex);
            return null;
        }
    }

    /// <summary>Every saved chat, newest first: its id, title, when it was last used and how long it is.</summary>
    public static List<(string Id, string Title, DateTime Updated, int Count)> List()
    {
        var list = new List<(string, string, DateTime, int)>();
        try
        {
            if (!Directory.Exists(Folder)) return list;
            foreach (var file in Directory.GetFiles(Folder, "*.json"))
            {
                try
                {
                    var chat = JsonSerializer.Deserialize<SavedChat>(File.ReadAllText(file));
                    if (chat != null && chat.Items.Count > 0) list.Add((chat.Id, chat.Title, chat.Updated, chat.Items.Count));
                }
                catch (Exception) { }
            }
        }
        catch (Exception ex) { Log.Error("Listing saved chats", ex); }
        return list.OrderByDescending(c => c.Item3).ToList();
    }

    /// <summary>The chat used last, to carry on with when Shiki starts.</summary>
    public static SavedChat? Latest() => List().FirstOrDefault() is { Id: { Length: > 0 } id } ? Load(id) : null;

    public static void Delete(string id)
    {
        try { File.Delete(Path.Combine(Folder, id + ".json")); }
        catch (Exception ex) { Log.Error("Deleting a saved chat", ex); }
    }
}

static class IntClamp
{
    public static int ClampAtLeast(this int value, int least) => value < least ? least : value;
}
