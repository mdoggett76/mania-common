using Velopack;
using Velopack.Sources;

namespace Mania.Common.Updates;

/// <summary>Where a program's updates come from, and what puts them in place.</summary>
public interface IUpdateSource
{
    /// <summary>False for a development copy, which has no updates.</summary>
    bool IsInstalled { get; }

    string? CurrentVersion { get; }

    /// <summary>The newer version there is, or null. Remembered for the other calls.</summary>
    Task<string?> FindAsync();

    Task DownloadAsync(Action<int>? percent);

    /// <summary>Closes the program at once, puts the downloaded version in place and opens it.</summary>
    void ApplyAndRestart();

    /// <summary>As <see cref="ApplyAndRestart"/>, but waits for the program to close by itself, which it must do within a minute.</summary>
    void ApplyAfterExit();
}

/// <summary>A program's GitHub releases, through Velopack, the tool that installed it.</summary>
/// <param name="token">Only for trying a private copy of the repository.</param>
/// <param name="feed">A folder or address holding a Velopack release feed, to try an update without publishing it.</param>
public sealed class GitHubUpdates(string repository, string? token = null, string? feed = null) : IUpdateSource
{
    /// <summary>
    /// Made at first use: Velopack refuses before the program has run VelopackApp, and some of the ways a program is
    /// started (a service, a helper) never do.
    /// </summary>
    private readonly Lazy<UpdateManager> _made = new(() => string.IsNullOrEmpty(feed)
        ? new UpdateManager(new GithubSource(repository, token, prerelease: false))
        : new UpdateManager(feed));

    private UpdateManager Manager => _made.Value;

    private UpdateInfo? _found;

    public bool IsInstalled => Manager.IsInstalled;

    public string? CurrentVersion => Manager.CurrentVersion?.ToString();

    public async Task<string?> FindAsync()
    {
        _found = await Manager.CheckForUpdatesAsync().ConfigureAwait(false);
        return _found?.TargetFullRelease.Version.ToString();
    }

    public Task DownloadAsync(Action<int>? percent) => _found is { } found ? Manager.DownloadUpdatesAsync(found, percent) : Task.CompletedTask;

    public void ApplyAndRestart()
    {
        if (_found is { } found) Manager.ApplyUpdatesAndRestart(found.TargetFullRelease);
    }

    public void ApplyAfterExit()
    {
        if (_found is { } found) Manager.WaitExitThenApplyUpdates(found.TargetFullRelease, silent: false, restart: true);
    }
}
