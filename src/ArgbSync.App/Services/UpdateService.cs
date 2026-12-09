using System.Reflection;
using Velopack;
using Velopack.Sources;

namespace ArgbSync.App.Services;

/// <summary>Checks GitHub Releases for a newer version and installs it (Velopack).</summary>
public sealed class UpdateService
{
    private const string RepoUrl = "https://github.com/kedarlin/aRGB-components-sync-pc";

    private readonly UpdateManager _manager = new(new GithubSource(RepoUrl, null, false));

    /// <summary>Only an installed copy can update itself; a build run from source can't.</summary>
    public bool CanUpdate => _manager.IsInstalled && !_manager.IsPortable;

    public string CurrentVersion =>
        _manager.CurrentVersion?.ToString()
        ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3)
        ?? "dev";

    public Task<UpdateInfo?> CheckAsync() => _manager.CheckForUpdatesAsync();

    public Task DownloadAsync(UpdateInfo update, Action<int> progress) =>
        _manager.DownloadUpdatesAsync(update, progress);

    /// <summary>Exits the app, swaps in the new version and starts it again.</summary>
    public void ApplyAndRestart(UpdateInfo update) => _manager.ApplyUpdatesAndRestart(update.TargetFullRelease);
}
