using Velopack;
using Velopack.Sources;

namespace Myosteady.App.Services;

/// <summary>
/// Velopack update client for direct-download installs. Store builds compile this class out
/// of the user experience (the Store manages updates there).
/// </summary>
public sealed class UpdateService
{
    private readonly Action<string> _onStatus;
    private UpdateManager? _manager;
    private VelopackAsset? _pendingAsset;

    public UpdateService(Action<string> onStatus)
    {
        _onStatus = onStatus;
    }

    public bool UpdateReady => _pendingAsset is not null;

    public string? ReadyVersion { get; private set; }

    public async Task CheckAndDownloadAsync(bool userInitiated, CancellationToken cancellationToken = default)
    {
        if (AppInfo.IsStoreBuild)
        {
            return;
        }

        try
        {
            _manager ??= new UpdateManager(
                new GithubSource(AppInfo.RepoUrl, null, false),
                new UpdateOptions { ExplicitChannel = AppInfo.UpdateChannel },
                null);
            if (!_manager.IsInstalled)
            {
                if (userInitiated)
                {
                    _onStatus("Updates are available in the installed version. This copy is running outside an installation.");
                }

                return;
            }

            if (_manager.UpdatePendingRestart is { } alreadyPending)
            {
                _pendingAsset = alreadyPending;
                ReadyVersion = alreadyPending.Version.ToString();
                _onStatus($"Update {ReadyVersion} is ready. Restart Myosteady to finish installing it.");
                return;
            }

            if (_pendingAsset is not null)
            {
                _onStatus($"Update {ReadyVersion} is downloaded and ready. Restart Myosteady to apply it.");
                return;
            }

            _onStatus("Checking for updates…");
            var update = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (update is null)
            {
                if (userInitiated)
                {
                    _onStatus($"You're up to date (v{AppInfo.VersionText}).");
                }

                return;
            }

            var version = update.TargetFullRelease.Version.ToString();
            _onStatus($"Downloading v{version}…");
            await _manager.DownloadUpdatesAsync(update, _ => { }, cancellationToken).ConfigureAwait(false);
            _pendingAsset = update.TargetFullRelease;
            ReadyVersion = version;
            _onStatus($"Update v{version} is downloaded and ready. Restart Myosteady to apply it.");
        }
        catch (OperationCanceledException)
        {
            // Shutdown or timeout; nothing to report.
        }
        catch (Exception ex)
        {
            Log.Error("Update check failed", ex);
            _onStatus(userInitiated
                ? "Couldn't check for updates right now. Details are in the local log."
                : "Automatic update check failed; Myosteady will keep working normally.");
        }
    }

    public void ApplyAndRestart()
    {
        if (_manager is null || _pendingAsset is null)
        {
            _onStatus("No downloaded update is waiting to be applied.");
            return;
        }

        try
        {
            _manager.ApplyUpdatesAndRestart(_pendingAsset);
        }
        catch (Exception ex)
        {
            Log.Error("Applying update failed", ex);
            _onStatus("Couldn't start the update. Try again, or download the latest installer from GitHub Releases.");
        }
    }
}
