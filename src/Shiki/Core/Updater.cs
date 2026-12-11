using System;
using System.Threading;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace Shiki.Core;

/// <summary>
/// Shiki keeps itself up to date from its GitHub Releases: a look a minute after it starts and
/// every few hours after, a quiet download, then a note with "Restart now". If the person doesn't
/// restart, the update goes in the next time Shiki closes.
/// </summary>
public static class Updater
{
    public const string Repo = "https://github.com/yashkumar174/Shiki";

    static UpdateManager? _manager;
    static UpdateInfo? _ready;
    static Timer? _timer;
    static int _checking;

    /// <summary>A new version is downloaded and ready (its number, e.g. "2.63.0").</summary>
    public static event Action<string>? Ready;

    public static string? ReadyVersion => _ready?.TargetFullRelease.Version.ToString();

    public static void Start()
    {
        if (_timer != null) return;
        _timer = new Timer(_ => _ = Check(), null, TimeSpan.FromMinutes(1), TimeSpan.FromHours(6));
    }

    public static void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>Looks for a newer release now; downloads it if there is one. What it found, for a log line.</summary>
    public static async Task<string> Check()
    {
        if (Interlocked.Exchange(ref _checking, 1) == 1) return "already checking";
        try
        {
            var manager = _manager ??= new UpdateManager(new GithubSource(Repo, null, false));
            // A copy run from a build folder (not installed) can't update itself.
            if (!manager.IsInstalled) return "not installed, so no updates";
            if (_ready != null) return $"{ReadyVersion} is already downloaded";
            var update = await manager.CheckForUpdatesAsync();
            if (update == null) return $"up to date ({manager.CurrentVersion})";
            var version = update.TargetFullRelease.Version.ToString();
            Log.Info($"Update: downloading {version}");
            await manager.DownloadUpdatesAsync(update);
            _ready = update;
            // Goes in by itself once Shiki closes, if the person doesn't restart for it now.
            manager.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: true, restart: false);
            Log.Info($"Update: {version} is ready");
            Ready?.Invoke(version);
            return $"{version} downloaded";
        }
        catch (Exception ex)
        {
            Log.Error("Checking for updates", ex);
            return "couldn't check: " + ex.Message;
        }
        finally { Interlocked.Exchange(ref _checking, 0); }
    }

    /// <summary>Closes Shiki, puts the new version in and opens it again.</summary>
    public static void RestartNow()
    {
        if (_manager == null || _ready == null) return;
        _manager.ApplyUpdatesAndRestart(_ready.TargetFullRelease);
    }
}
