using System.ComponentModel;
using System.Diagnostics;
using WinSweep.Core.Scheduling;
using WinSweep.Core.Utilities;

namespace WinSweep.App;

/// <summary>
/// Keeps the scheduler settings, runs scheduled cleanups in the tray app, and installs or
/// removes the optional Windows service through an elevated helper.
/// </summary>
public sealed class SchedulerCoordinator : IDisposable
{
    private readonly AppServices _services;
    private readonly Func<bool> _canRun;
    private readonly System.Windows.Forms.Timer _timer;
    private SchedulerSettings _settings;
    private bool _running;
    private bool _disposed;
    private WindowsServiceState _serviceStatus = WindowsServiceState.Unknown;

    public event Action? StateChanged;
    public event Action<ScheduledCleanResult>? RunCompleted;

    public SchedulerCoordinator(AppServices services, Func<bool> canRun)
    {
        _services = services;
        _canRun = canRun;
        _settings = SchedulerSettingsStore.Load();
        _serviceStatus = WindowsServiceControl.Query();
        if (_settings.UseWindowsService && _serviceStatus == WindowsServiceState.NotInstalled)
        {
            _settings.UseWindowsService = false;
            try { SchedulerSettingsStore.Save(_settings); } catch { }
        }
        if (_settings.StartWithWindows)
            StartupRegistration.SetEnabled(true, Environment.ProcessPath);

        _timer = new System.Windows.Forms.Timer { Interval = 15000 };
        _timer.Tick += async (_, _) => await TickAsync(DateTime.UtcNow).ConfigureAwait(true);
        _timer.Start();
    }

    public SchedulerSettings Settings => _settings;
    public bool IsRunning => _running;
    public WindowsServiceState ServiceStatus => _serviceStatus;
    public bool IsServiceBusy { get; private set; }
    public bool IsServiceActive => _settings.UseWindowsService && _serviceStatus == WindowsServiceState.Running;

    public string ServiceStatusText => _serviceStatus switch
    {
        WindowsServiceState.NotInstalled => "Windows service: not installed.",
        WindowsServiceState.Running => "Windows service: running · file and folder items only · repeat interval only.",
        WindowsServiceState.Stopped => "Windows service: installed, not running.",
        WindowsServiceState.StartPending => "Windows service: starting…",
        WindowsServiceState.StopPending => "Windows service: stopping…",
        WindowsServiceState.Paused => "Windows service: paused.",
        _ => "Windows service: status unknown."
    };

    public string LastRunText
    {
        get
        {
            var serviceState = ServiceStateStore.Load(_services.DataDir);
            DateTime? latest;
            string? summary;
            if (serviceState.LastRunUtc != null && (_settings.LastRunUtc == null || serviceState.LastRunUtc.Value > _settings.LastRunUtc.Value))
            {
                latest = serviceState.LastRunUtc;
                summary = serviceState.LastResult;
            }
            else
            {
                latest = _settings.LastRunUtc;
                summary = _settings.LastResult;
            }
            if (latest == null) return "Last run: never.";
            return $"Last run: {latest.Value.ToLocalTime():MMM d, HH:mm}" + (string.IsNullOrWhiteSpace(summary) ? "." : $" — {summary}");
        }
    }

    public void Update(Action<SchedulerSettings> change)
    {
        bool wasEnabled = _settings.Enabled;
        bool wasStartWithWindows = _settings.StartWithWindows;
        change(_settings);
        if (!wasEnabled && _settings.Enabled)
        {
            _settings.EnabledAtUtc = DateTime.UtcNow;
            _settings.LastRunUtc = null;
        }
        _settings.Normalize();
        try { SchedulerSettingsStore.Save(_settings); }
        catch (Exception ex) { AppPaths.WriteLog("Could not save scheduler settings: " + ex.Message); }
        if (wasStartWithWindows != _settings.StartWithWindows)
        {
            if (!StartupRegistration.SetEnabled(_settings.StartWithWindows, Environment.ProcessPath))
                AppPaths.WriteLog("Could not update the sign-in startup entry.");
        }
        RaiseStateChanged();
    }

    /// <summary>Re-reads the service state. Clears the service option when the service is gone.</summary>
    public void RefreshServiceStatus(bool silent = false)
    {
        var status = WindowsServiceControl.Query();
        bool changed = status != _serviceStatus;
        _serviceStatus = status;
        if (_settings.UseWindowsService && status == WindowsServiceState.NotInstalled)
        {
            _settings.UseWindowsService = false;
            try { SchedulerSettingsStore.Save(_settings); } catch { }
            changed = true;
        }
        if (changed && !silent) RaiseStateChanged();
    }

    /// <summary>Timer callback: runs a scheduled clean when the settings say it is due.</summary>
    public async Task TickAsync(DateTime nowUtc)
    {
        if (_disposed || _running || !_settings.Enabled) return;
        RefreshServiceStatus();
        // The Windows service handles scheduled runs while it is running, so the app does not run a second timer.
        if (IsServiceActive) return;
        if (!_canRun()) return;
        var idle = IdleUtil.GetIdleTime();
        var onBattery = PowerUtil.IsOnBattery();
        if (!SchedulerPolicy.IsDue(_settings, nowUtc, idle, onBattery, _settings.LastRunUtc)) return;
        if (!_canRun()) return;
        await RunCoreAsync(nowUtc).ConfigureAwait(true);
    }

    /// <summary>Runs a cleanup of the pre-marked items right away, even when the schedule is off.</summary>
    public async Task<ScheduledCleanResult?> RunNowAsync()
    {
        if (_disposed || _running) return null;
        return await RunCoreAsync(DateTime.UtcNow).ConfigureAwait(true);
    }

    private async Task<ScheduledCleanResult?> RunCoreAsync(DateTime nowUtc)
    {
        if (_running) return null;
        _running = true;
        RaiseStateChanged();

        ScheduledCleanResult result;
        try
        {
            var rulesDir = _services.RulesDir;
            var backupsDir = _services.BackupsDir;
            var drives = DriveUtil.GetFixedDrives().Select(d => d.RootPath).ToList();
            bool isAdmin = _services.IsAdmin;
            result = await Task.Run(() => SchedulerRunner.RunOnce(rulesDir, backupsDir, drives, isAdmin, includeRegistry: true, CancellationToken.None)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            result = new ScheduledCleanResult { Success = false, StartedLocal = DateTime.Now, Summary = "Scheduled clean failed: " + ex.Message, Error = ex.Message };
        }

        try
        {
            AppPaths.WriteLog($"[Scheduler] {result.Summary}");
            _settings.LastRunUtc = nowUtc;
            _settings.LastResult = result.Summary;
            SchedulerSettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Could not save scheduler run state: " + ex.Message);
        }

        _running = false;
        RaiseStateChanged();
        try { RunCompleted?.Invoke(result); } catch { }
        return result;
    }

    /// <summary>Asks for administrator rights, installs the service and turns the service option on.</summary>
    public async Task<(bool ok, string message)> InstallServiceAsync()
    {
        if (IsServiceBusy) return (false, "A service action is already running.");
        IsServiceBusy = true;
        RaiseStateChanged();
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe)) return (false, "WinSweep could not find its own program file.");
            var pointer = new ServicePointer
            {
                AppExePath = exe,
                TargetDataDir = AppPaths.DataDir,
                TargetLocalAppData = AppPaths.LocalAppData,
                TargetRoamingAppData = AppPaths.RoamingAppData,
                TargetUserProfile = AppPaths.UserProfile
            };
            var pending = Path.Combine(AppPaths.DataDir, "service-pending.json");
            ServicePointerStore.Save(pointer, pending);
            var (ok, exitCode, message) = await RunElevatedAsync($"--service-install \"{pending}\"").ConfigureAwait(true);
            try { if (File.Exists(pending)) File.Delete(pending); } catch { }
            RefreshServiceStatus(silent: true);
            if (ok && _serviceStatus != WindowsServiceState.NotInstalled && _serviceStatus != WindowsServiceState.Unknown)
            {
                _settings.UseWindowsService = true;
                try { SchedulerSettingsStore.Save(_settings); } catch { }
                return (true, "Windows service installed and running.");
            }
            if (ok) return (false, "The service was installed, but its status could not be read.");
            if (exitCode == 4) return (false, "Windows could not start the service. See C:\\ProgramData\\WinSweep\\service.log.");
            return (false, message);
        }
        finally
        {
            IsServiceBusy = false;
            RaiseStateChanged();
        }
    }

    /// <summary>Asks for administrator rights, stops and removes the service.</summary>
    public async Task<(bool ok, string message)> RemoveServiceAsync()
    {
        if (IsServiceBusy) return (false, "A service action is already running.");
        IsServiceBusy = true;
        RaiseStateChanged();
        try
        {
            var (ok, _, message) = await RunElevatedAsync("--service-remove").ConfigureAwait(true);
            RefreshServiceStatus(silent: true);
            if (ok && _serviceStatus == WindowsServiceState.NotInstalled)
            {
                _settings.UseWindowsService = false;
                try { SchedulerSettingsStore.Save(_settings); } catch { }
                return (true, "Windows service removed.");
            }
            return (false, ok ? "The service is still installed. Try again as administrator." : message);
        }
        finally
        {
            IsServiceBusy = false;
            RaiseStateChanged();
        }
    }

    private static async Task<(bool ok, int exitCode, string message)> RunElevatedAsync(string arguments)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe)) return (false, -1, "WinSweep could not find its own program file.");
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var dll = Path.Combine(AppContext.BaseDirectory, "WinSweep.dll");
                psi.FileName = exe;
                psi.Arguments = File.Exists(dll) ? $"\"{dll}\" {arguments}" : arguments;
            }
            else
            {
                psi.Arguments = arguments;
            }
            using var process = Process.Start(psi);
            if (process == null) return (false, -1, "Windows could not start the service helper.");
            await process.WaitForExitAsync().ConfigureAwait(true);
            int code = process.ExitCode;
            return (code == 0, code, code == 0 ? "" : $"The service helper failed (code {code}). See C:\\ProgramData\\WinSweep\\service.log.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, 1223, "Administrator permission was not given. The Windows service was not changed.");
        }
        catch (Exception ex)
        {
            return (false, -1, "The service helper could not start: " + ex.Message);
        }
    }

    private void RaiseStateChanged()
    {
        if (_disposed) return;
        try { StateChanged?.Invoke(); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _timer.Stop(); _timer.Dispose(); } catch { }
    }
}
