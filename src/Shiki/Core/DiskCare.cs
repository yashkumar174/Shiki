using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Shiki.Core;

/// <summary>
/// Freeing space safely. It only ever looks in a short list of known places that hold copies and
/// leftovers (installers' temporary files, crash reports, browsers' and developer tools' download
/// caches), leaves anything recent or in use, never follows links to other folders, and never
/// touches the person's own files. The Recycle Bin is offered separately, never ticked by itself.
/// Nothing is deleted without a yes: Clean is only called from a button or a card.
/// </summary>
public static class DiskCare
{
    /// <summary>Where the known places are (made-up folders in the tests).</summary>
    public sealed record Places(string Home, string Local, string Temp)
    {
        public static Places Real => new(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            // Not %TEMP%, which can point anywhere.
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"));
    }

    public enum Way
    {
        /// <summary>Old files in caches, one by one.</summary>
        Files,
        /// <summary>Temporary files: each folder as a whole, only when nothing in it is recent or in use.</summary>
        Wholes,
        Bin,
    }

    /// <summary>A kind of thing that can go. Programs: it has to wait while one of these runs.</summary>
    public sealed record Spot(string Id, string Name, string Why, Way Way, string[] Roots, TimeSpan Older, bool Ticked, string[] Programs);

    /// <summary>What a spot holds right now. Blocked: why it can't be cleaned yet.</summary>
    public sealed record Found(Spot Spot, long Bytes, long Count, string? Blocked);

    public sealed record Outcome(long Bytes, long Count, int Skipped);

    public static string Drive => Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "C:\\";

    /// <summary>Free and total bytes on the Windows drive.</summary>
    public static (long Free, long Total) Room()
    {
        var drive = new DriveInfo(Drive);
        return (drive.AvailableFreeSpace, drive.TotalSize);
    }

    /// <summary>Nearly full: under 10 GB, or under 5% on a small part of a big drive (at most 25 GB).</summary>
    public static bool Low(long free, long total) => free < 10L << 30 || (free < 25L << 30 && free < total / 20);

    // Work someone may have left in a temporary folder (an attachment opened and edited): never deleted.
    static readonly HashSet<string> Work = new(StringComparer.OrdinalIgnoreCase)
        { ".doc", ".docx", ".xls", ".xlsx", ".xlsm", ".ppt", ".pptx", ".odt", ".ods", ".psd", ".ai", ".blend", ".kra", ".prproj", ".aep", ".dwg", ".one", ".pst", ".kdbx" };

    public static List<Spot> Spots(Places at)
    {
        string L(params string[] parts) => Path.Combine([at.Local, .. parts]);
        var day = TimeSpan.FromDays(1);
        var spots = new List<Spot>
        {
            new("temp", "Temporary files", "Left behind by installers and apps. Only what hasn't been touched for a week.", Way.Wholes, [at.Temp], TimeSpan.FromDays(7), true, []),
            new("crashes", "Crash reports", "Saved when an app crashed, for its makers. You don't need them.", Way.Files,
                [L("CrashDumps"), L("Microsoft", "Windows", "WER", "ReportArchive"), L("Microsoft", "Windows", "WER", "ReportQueue")], day, true, []),
        };
        foreach (var (id, name, program, data) in new[]
        {
            ("chrome", "Chrome", "chrome", L("Google", "Chrome", "User Data")),
            ("edge", "Edge", "msedge", L("Microsoft", "Edge", "User Data")),
            ("brave", "Brave", "brave", L("BraveSoftware", "Brave-Browser", "User Data")),
        })
            spots.Add(new(id, $"{name}'s saved copies of websites", "Pictures and page parts kept to open sites faster. You stay signed in; sites load a little slower the first time.", Way.Files,
                [.. Profiles(data).SelectMany(p => new[] { Path.Combine(p, "Cache"), Path.Combine(p, "Code Cache"), Path.Combine(p, "GPUCache") })], TimeSpan.Zero, true, [program]));
        spots.Add(new("npm", "npm downloads", "Copies of packages for JavaScript projects. Downloaded again when a project needs them.", Way.Files, [L("npm-cache", "_cacache")], day, true, []));
        spots.Add(new("pip", "pip downloads", "Copies of packages for Python projects. Downloaded again when a project needs them.", Way.Files, [L("pip", "cache")], day, true, []));
        spots.Add(new("nuget", "NuGet downloads", "Lists and copies for .NET projects. Downloaded again when a project needs them.", Way.Files, [L("NuGet", "v3-cache")], day, true, []));
        spots.Add(new("bin", $"Recycle Bin on {Drive.TrimEnd('\\')}", "What you've deleted. Emptying it is for good, so look inside first if you're not sure.", Way.Bin, [], TimeSpan.Zero, false, []));
        return spots;
    }

    static IEnumerable<string> Profiles(string data)
    {
        try
        {
            return Directory.Exists(data)
                ? Directory.GetDirectories(data).Where(d => Path.GetFileName(d) is var n && (n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal))).ToList()
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>What could go, biggest first. Read-only.</summary>
    public static List<Found> Scan(Places at, CancellationToken ct, Func<string, bool>? running = null) =>
        [.. Spots(at).AsParallel().WithDegreeOfParallelism(3).Select(s => Look(s, at, running ?? Running, ct)).Where(f => f.Bytes > 0).ToList().OrderByDescending(f => f.Bytes)];

    static Found Look(Spot spot, Places at, Func<string, bool> running, CancellationToken ct)
    {
        if (spot.Way == Way.Bin)
        {
            var (size, items) = Bin();
            return new(spot, size, items, null);
        }
        long bytes = 0, count = 0;
        foreach (var file in Candidates(spot, at, ct))
        {
            bytes += file.Length;
            count++;
        }
        var busy = spot.Programs.FirstOrDefault(running);
        return new(spot, bytes, count, busy == null ? null : $"Close {spot.Name.Split('\'')[0]} first, then check again.");
    }

    static bool Running(string program)
    {
        var all = Process.GetProcessesByName(program);
        foreach (var p in all) p.Dispose();
        return all.Length > 0;
    }

    /// <summary>The files a spot would delete, looked up afresh each time.</summary>
    static IEnumerable<FileInfo> Candidates(Spot spot, Places at, CancellationToken ct)
    {
        var before = DateTime.UtcNow - spot.Older;
        foreach (var root in spot.Roots.Where(r => Allowed(r, at)))
        {
            if (spot.Way == Way.Wholes)
            {
                foreach (var whole in Wholes(root, before, ct))
                    foreach (var file in whole is FileInfo f ? [f] : Tree((DirectoryInfo)whole, ct).OfType<FileInfo>()) yield return file;
            }
            else
                foreach (var file in Tree(new DirectoryInfo(root), ct).OfType<FileInfo>().Where(f => Old(f, before))) yield return file;
        }
    }

    // Unpacked files keep an old "changed" date, so when they arrived counts too.
    static bool Old(FileSystemInfo e, DateTime before) => e.LastWriteTimeUtc <= before && e.CreationTimeUtc <= before;

    static bool IsLink(FileSystemInfo e) => e.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>Everything under a folder (folders after what's in them), never through a link.</summary>
    static IEnumerable<FileSystemInfo> Tree(DirectoryInfo folder, CancellationToken ct)
    {
        FileSystemInfo[] inside;
        try { inside = folder.GetFileSystemInfos(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { yield break; }
        foreach (var e in inside)
        {
            if (ct.IsCancellationRequested) yield break;
            if (IsLink(e)) continue;
            if (e is DirectoryInfo d)
                foreach (var deeper in Tree(d, ct)) yield return deeper;
            yield return e;
        }
    }

    /// <summary>Files and whole folders right inside a temporary folder that nobody has touched since then.</summary>
    static IEnumerable<FileSystemInfo> Wholes(string root, DateTime before, CancellationToken ct)
    {
        FileSystemInfo[] top;
        try { top = new DirectoryInfo(root).GetFileSystemInfos(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { yield break; }
        var programs = ProgramPaths();
        foreach (var e in top)
        {
            if (ct.IsCancellationRequested) yield break;
            if (IsLink(e) || !Old(e, before)) continue;
            if (e is FileInfo file)
            {
                if (!Work.Contains(file.Extension)) yield return file;
                continue;
            }
            // A program running from here (a portable app) keeps its whole folder.
            var folder = e.FullName + "\\";
            if (programs.Any(p => p.StartsWith(folder, StringComparison.OrdinalIgnoreCase))) continue;
            // A folder that can't be read to the end, holds a link, something recent or someone's work stays as it is.
            if (Untouched((DirectoryInfo)e, before, ct)) yield return e;
        }
    }

    static bool Untouched(DirectoryInfo folder, DateTime before, CancellationToken ct)
    {
        try
        {
            foreach (var e in folder.EnumerateFileSystemInfos())
            {
                if (ct.IsCancellationRequested || IsLink(e) || !Old(e, before) || (e is FileInfo f && Work.Contains(f.Extension))) return false;
                if (e is DirectoryInfo d && !Untouched(d, before, ct)) return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    static List<string> ProgramPaths()
    {
        var paths = new List<string>();
        foreach (var p in Process.GetProcesses())
            using (p)
                try { if (p.MainModule?.FileName is { } path) paths.Add(path); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
        return paths;
    }

    /// <summary>
    /// The last check on a folder before anything in it goes: it's really under this person's app
    /// data, isn't one of their own folders (or above one), and no part of the way there is a link.
    /// </summary>
    internal static bool Allowed(string root, Places at)
    {
        try
        {
            var full = Path.GetFullPath(root).TrimEnd('\\');
            var local = Path.GetFullPath(at.Local).TrimEnd('\\');
            if (!full.StartsWith(local + "\\", StringComparison.OrdinalIgnoreCase) || !Directory.Exists(full)) return false;
            foreach (var own in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic }
                .Select(Environment.GetFolderPath).Append(Path.Combine(at.Home, "Downloads")).Where(p => p.Length > 0))
                if ((own + "\\").StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase) || (full + "\\").StartsWith(own.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            for (var d = new DirectoryInfo(full); d != null && d.FullName.Length > local.Length; d = d.Parent)
                if (IsLink(d)) return false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
    }

    /// <summary>Deletes what these spots hold now (checked again file by file). For good: nothing goes to the Recycle Bin.</summary>
    public static Outcome Clean(Places at, IReadOnlyCollection<string> ids, IProgress<string>? progress, CancellationToken ct, Func<string, bool>? running = null)
    {
        long bytes = 0, count = 0;
        int skipped = 0;
        void Delete(FileInfo file)
        {
            try
            {
                long size = file.Length;
                if (file.IsReadOnly) file.IsReadOnly = false;
                file.Delete();
                bytes += size;
                count++;
            }
            // In use, or not ours to delete: it stays.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; }
        }
        static void DropEmpty(DirectoryInfo folder)
        {
            try { folder.Delete(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        foreach (var spot in Spots(at).Where(s => ids.Contains(s.Id)))
        {
            if (ct.IsCancellationRequested) break;
            if (spot.Programs.Any(running ?? Running)) { skipped++; continue; }
            progress?.Report(spot.Name);
            if (spot.Way == Way.Bin)
            {
                var (size, items) = Bin();
                // No sound, no window of its own: the yes was given here.
                if (items > 0 && SHEmptyRecycleBin(IntPtr.Zero, Drive, 7) == 0) (bytes, count) = (bytes + size, count + items);
                else if (items > 0) skipped++;
                continue;
            }
            var before = DateTime.UtcNow - spot.Older;
            foreach (var root in spot.Roots.Where(r => Allowed(r, at)))
            {
                if (spot.Way == Way.Wholes)
                {
                    foreach (var whole in Wholes(root, before, ct).ToList())
                    {
                        if (ct.IsCancellationRequested) break;
                        if (whole is FileInfo loose) { Delete(loose); continue; }
                        // Renaming fails while anything inside is open: then the folder stays, complete.
                        var folder = (DirectoryInfo)whole;
                        try { folder.MoveTo(Path.Combine(root, $"shiki-clean-{Guid.NewGuid():N}")); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; continue; }
                        foreach (var e in Tree(folder, default))
                            if (e is FileInfo f) Delete(f); else DropEmpty((DirectoryInfo)e);
                        DropEmpty(folder);
                    }
                    continue;
                }
                foreach (var e in Tree(new DirectoryInfo(root), ct))
                    if (e is FileInfo f) { if (Old(f, before)) Delete(f); }
                    else if (e.CreationTimeUtc <= before) DropEmpty((DirectoryInfo)e);
            }
        }
        Log.Info($"Disk clean-up ({string.Join(", ", ids)}): {FileChores.Size(bytes)} in {count:N0} files deleted, {skipped} left (in use)");
        return new(bytes, count, skipped);
    }

    /// <summary>The person's own biggest files, and big folders that only they can judge. Only shown, never deleted here.</summary>
    public static List<(string Path, string Note, long Bytes, bool Folder)> Big(Places at, CancellationToken ct)
    {
        var list = new List<(string, string, long, bool)>();
        foreach (var (path, note) in new[]
        {
            (Path.Combine(at.Home, ".gradle", "caches"), "Android and Java projects' downloads"),
            (Path.Combine(at.Home, ".cache"), "Kept by developer and AI tools (often AI models)"),
            (Path.Combine(at.Local, "npm-cache", "_npx"), "Tools started with npx (some may be running)"),
            (Path.Combine(at.Local, "ms-playwright"), "Browsers for testing websites"),
        })
            if (Directory.Exists(path) && Tree(new DirectoryInfo(path), ct).OfType<FileInfo>().Sum(f => f.Length) is > 500L << 20 and var size) list.Add((path, note, size, true));
        foreach (var name in new[] { "Downloads", "Desktop", "Documents", "Pictures", "Videos", "Music" })
        {
            var folder = new DirectoryInfo(Path.Combine(at.Home, name));
            if (!folder.Exists) continue;
            foreach (var f in Tree(folder, ct).OfType<FileInfo>().Where(f => f.Length > 200L << 20))
                list.Add((f.FullName, $"In {name}, changed {f.LastWriteTime:d MMM yyyy}", f.Length, false));
        }
        return [.. list.OrderByDescending(b => b.Item3).Take(12)];
    }

    /// <summary>What the Windows drive's Recycle Bin holds.</summary>
    public static (long Bytes, long Items) Bin()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(Drive, ref info) == 0 ? (info.i64Size, info.i64NumItems) : (0, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBin(string? rootPath, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(IntPtr hwnd, string? rootPath, uint flags);
}
