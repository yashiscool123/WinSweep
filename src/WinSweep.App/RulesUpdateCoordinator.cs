using WinSweep.Core.Updates;
using WinSweep.Core.Utilities;

namespace WinSweep.App;

/// <summary>Checks the separate rules database feed, installs new rules and asks the app to restart.</summary>
public sealed class RulesUpdateCoordinator
{
    private readonly Action _restartApp;
    private readonly Func<bool> _canUpdateNow;
    private UpdateSettings _settings;
    private CancellationTokenSource? _cts;

    public RulesUpdateCoordinator(Action restartApp, Func<bool> canUpdateNow)
    {
        _restartApp = restartApp;
        _canUpdateNow = canUpdateNow;
        _settings = UpdateSettingsStore.Load();
        CurrentVersion = RuleDatabaseVersionStore.Load().Version;
    }

    public event Action? StateChanged;

    public bool IsBusy { get; private set; }
    public bool HasError { get; private set; }
    public bool UpdateAvailable { get; private set; }
    public bool RestartInitiated { get; private set; }
    public string CurrentVersion { get; private set; }
    public string? LatestVersion { get; private set; }
    public string StatusText { get; private set; } = "WinSweep checks the website for rules database updates.";

    public bool AutoUpdateRules
    {
        get => _settings.AutoUpdateRules;
        set
        {
            if (_settings.AutoUpdateRules == value) return;
            _settings.AutoUpdateRules = value;
            SaveSettings();
            StateChanged?.Invoke();
        }
    }

    public void RefreshVersion()
    {
        CurrentVersion = RuleDatabaseVersionStore.Load().Version;
        StateChanged?.Invoke();
    }

    private void SaveSettings()
    {
        try
        {
            UpdateSettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Could not save rules update settings: " + ex.Message);
        }
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText = text;
        HasError = error;
        StateChanged?.Invoke();
    }

    /// <summary>Checks the feed. A newer rules database is downloaded, checked, installed and the app restarts.</summary>
    public async Task CheckAsync(bool manual)
    {
        if (IsBusy || RestartInitiated) return;
        IsBusy = true;
        UpdateAvailable = false;
        HasError = false;
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        RefreshCurrentVersionOnly();
        SetStatus("Checking for rules database updates…");

        try
        {
            var result = await RulesUpdateService.CheckForUpdatesAsync(
                CurrentVersion,
                AppPaths.RulesFeedUrl,
                cancellationToken: _cts.Token).ConfigureAwait(true);

            if (!result.Success)
            {
                AppPaths.WriteLog("Rules update check failed: " + result.Message);
                SetStatus(result.Message, error: true);
                return;
            }

            LatestVersion = result.LatestVersion;
            UpdateAvailable = result.IsUpdateAvailable;
            if (!UpdateAvailable)
            {
                if (manual) AppPaths.WriteLog("Rules update check: the rules database is up to date.");
                SetStatus($"The rules database is up to date (v{CurrentVersion}).");
                return;
            }

            AppPaths.WriteLog($"Rules database update available: v{result.LatestVersion} (current v{CurrentVersion}).");
            if (!manual && !AutoUpdateRules)
            {
                SetStatus($"Rules database v{result.LatestVersion} is available.");
                return;
            }

            if (!_canUpdateNow())
            {
                AppPaths.WriteLog("Rules update is waiting for the current scan or cleanup to finish.");
                SetStatus($"Rules database v{result.LatestVersion} is available. Update it when the scan or cleanup is done.");
                return;
            }

            var manifest = result.Manifest!;
            var progress = new Progress<double>(p =>
            {
                if (p >= 0) SetStatus($"Downloading rules database v{manifest.Version}… {p * 100:0}%");
            });
            var applied = await RulesUpdateService.DownloadAndApplyAsync(
                manifest,
                AppPaths.RulesFeedUrl,
                AppPaths.RulesDir,
                AppPaths.BackupsDir,
                AppPaths.RulesVersionFile,
                progress,
                _cts.Token).ConfigureAwait(true);

            CurrentVersion = applied.Version;
            UpdateAvailable = false;
            AppPaths.WriteLog($"Rules database updated to v{applied.Version}. Previous rules backed up to {applied.BackupDir}.");
            SetStatus($"Rules database v{applied.Version} is installed. Restarting WinSweep…");
            RestartInitiated = true;
            _restartApp();
        }
        catch (OperationCanceledException)
        {
            SetStatus("The rules update was cancelled.", error: true);
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Rules update failed: " + ex);
            SetStatus("Rules update failed: " + ex.Message, error: true);
        }
        finally
        {
            IsBusy = false;
            StateChanged?.Invoke();
        }
    }

    private void RefreshCurrentVersionOnly()
    {
        CurrentVersion = RuleDatabaseVersionStore.Load().Version;
    }
}
