using WinSweep.Core.Updates;
using WinSweep.Core.Utilities;

namespace WinSweep.App;

/// <summary>Checks for updates, keeps the auto-update setting and runs the silent installer.</summary>
public sealed class UpdateCoordinator
{
    private readonly Action _exitApp;
    private readonly Func<bool> _canInstallNow;
    private readonly bool _isInstalledCopy;
    private UpdateSettings _settings;
    private CancellationTokenSource? _cts;

    public UpdateCoordinator(Action exitApp, Func<bool> canInstallNow)
    {
        _exitApp = exitApp;
        _canInstallNow = canInstallNow;
        _isInstalledCopy = UpdateService.IsInstalledCopy();
        _settings = UpdateSettingsStore.Load();
    }

    public event Action? StateChanged;

    public UpdateSettings Settings => _settings;

    public bool AutoUpdate
    {
        get => _settings.AutoUpdate;
        set
        {
            if (_settings.AutoUpdate == value) return;
            _settings.AutoUpdate = value;
            SaveSettings();
            StateChanged?.Invoke();
        }
    }

    public bool IsBusy { get; private set; }
    public bool UpdateAvailable { get; private set; }
    public bool HasError { get; private set; }
    public bool InstallInitiated { get; private set; }
    public string StatusText { get; private set; } = $"WinSweep checks {AppPaths.WebsiteUrl} for updates.";
    public UpdateManifest? Latest { get; private set; }
    public bool IsInstalledCopy => _isInstalledCopy;

    public bool CanInstallAutomatically =>
        _isInstalledCopy && UpdateAvailable && Latest != null &&
        UpdateService.IsHttpsUrl(Latest.InstallerUrl) && UpdateService.IsSha256Hex(Latest.InstallerSha256);

    private void SaveSettings()
    {
        try
        {
            UpdateSettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Could not save update settings: " + ex.Message);
        }
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText = text;
        HasError = error;
        StateChanged?.Invoke();
    }

    public void MarkNotified(string? version)
    {
        if (string.IsNullOrWhiteSpace(version) || _settings.LastNotifiedVersion == version) return;
        _settings.LastNotifiedVersion = version;
        SaveSettings();
    }

    public async Task CheckAsync(bool manual)
    {
        if (IsBusy) return;
        IsBusy = true;
        UpdateAvailable = false;
        InstallInitiated = false;
        HasError = false;
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        SetStatus("Checking for updates…");

        try
        {
            var result = await UpdateService.CheckForUpdatesAsync(
                AppPaths.VersionLabel,
                AppPaths.UpdateFeedUrl,
                cancellationToken: _cts.Token).ConfigureAwait(true);

            if (!result.Success)
            {
                AppPaths.WriteLog("Update check failed: " + result.Message);
                SetStatus(result.Message, error: true);
                return;
            }

            Latest = result.Manifest;
            UpdateAvailable = result.IsUpdateAvailable;
            if (UpdateAvailable)
            {
                AppPaths.WriteLog($"Update available: v{result.LatestVersion} (current v{AppPaths.VersionLabel}).");
                SetStatus($"WinSweep {result.LatestVersion} is available. You have v{AppPaths.VersionLabel}.");
            }
            else
            {
                if (manual) AppPaths.WriteLog("Update check: WinSweep is up to date.");
                SetStatus($"WinSweep is up to date. You have v{AppPaths.VersionLabel}.");
            }
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Update check error: " + ex);
            SetStatus("Could not check for updates. Try again later.", error: true);
        }
        finally
        {
            IsBusy = false;
            StateChanged?.Invoke();
        }
    }

    /// <summary>Downloads the installer, verifies its checksum and starts the silent update.</summary>
    public async Task InstallLatestAsync()
    {
        if (IsBusy || !UpdateAvailable || Latest == null || InstallInitiated) return;

        if (!CanInstallAutomatically)
        {
            SetStatus(_isInstalledCopy
                ? "The update has no verified installer. Opening the download page instead."
                : "Automatic install is for the installed app. Opening the download page instead.");
            ShellActions.OpenUrl(AppPaths.WebsiteUrl);
            return;
        }

        if (!_canInstallNow())
        {
            SetStatus("Wait for the scan or cleanup to finish before installing the update.");
            return;
        }

        IsBusy = true;
        HasError = false;
        SetStatus($"Downloading WinSweep {Latest.Version}…");

        try
        {
            var progress = new Progress<double>(p =>
            {
                if (p >= 0) SetStatus($"Downloading WinSweep {Latest.Version}… {p * 100:0}%");
            });
            var installer = await UpdateService.DownloadInstallerAsync(
                Latest,
                progress,
                _cts?.Token ?? CancellationToken.None).ConfigureAwait(true);
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
                throw new InvalidOperationException("The app path could not be found.");

            AppPaths.WriteLog($"Update {Latest.Version} installer verified and started: {installer}");
            SetStatus($"Installing WinSweep {Latest.Version}… WinSweep will restart.");
            InstallInitiated = true;
            UpdateService.StartInstallerAndRestart(installer, exe);
            _exitApp();
        }
        catch (OperationCanceledException)
        {
            SetStatus("The update was cancelled.", error: true);
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Update failed: " + ex);
            SetStatus("Update failed: " + ex.Message, error: true);
        }
        finally
        {
            IsBusy = false;
            StateChanged?.Invoke();
        }
    }
}
