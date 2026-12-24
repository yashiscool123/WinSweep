using System.Text.Json;
using System.Text.Json.Serialization;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scheduling;

/// <summary>
/// Machine-level pointer to the user data folder the scheduler service works for.
/// Stored in %ProgramData%\WinSweep\service.json. It holds no secrets.
/// </summary>
public sealed class ServicePointer
{
    public string AppExePath { get; set; } = "";
    public string TargetDataDir { get; set; } = "";
    public string TargetLocalAppData { get; set; } = "";
    public string TargetRoamingAppData { get; set; } = "";
    public string TargetUserProfile { get; set; } = "";

    public bool IsValid() =>
        IsRooted(TargetDataDir) && IsRooted(TargetLocalAppData) &&
        IsRooted(TargetRoamingAppData) && IsRooted(TargetUserProfile);

    private static bool IsRooted(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path);
}

public static class ServicePointerStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string ProgramDataDir => Path.Combine(AppPaths.ProgramDataDir, "WinSweep");
    public static string DefaultPath => Path.Combine(ProgramDataDir, "service.json");

    public static ServicePointer? Load(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            if (!File.Exists(file)) return null;
            return JsonSerializer.Deserialize<ServicePointer>(File.ReadAllText(file), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(ServicePointer pointer, string? path = null)
    {
        var file = path ?? DefaultPath;
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(file, JsonSerializer.Serialize(pointer, JsonOptions));
    }
}

/// <summary>Last run written by the Windows service. Stored in the user's WinSweep data folder.</summary>
public sealed class ServiceState
{
    public DateTime? LastRunUtc { get; set; }
    public string? LastResult { get; set; }
}

public static class ServiceStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string PathFor(string dataDir) => Path.Combine(dataDir, "service-state.json");

    public static ServiceState Load(string dataDir)
    {
        try
        {
            var file = PathFor(dataDir);
            if (!File.Exists(file)) return new ServiceState();
            return JsonSerializer.Deserialize<ServiceState>(File.ReadAllText(file), JsonOptions) ?? new ServiceState();
        }
        catch
        {
            return new ServiceState();
        }
    }

    public static void Save(string dataDir, ServiceState state)
    {
        Directory.CreateDirectory(dataDir);
        File.WriteAllText(PathFor(dataDir), JsonSerializer.Serialize(state, JsonOptions));
    }
}

/// <summary>
/// One service tick: reads the service pointer and the user's scheduler settings, and runs a
/// cleanup when the schedule is due. The service cannot see session input idle time, so it uses
/// the repeat interval for every trigger type. It cleans file and folder items only, because
/// it runs as LocalSystem and must not touch the user's registry hive.
/// </summary>
public static class SchedulerService
{
    public static ScheduledCleanResult? Tick(
        DateTime nowUtc,
        string exeDir,
        string? pointerPath = null,
        bool? onBatteryOverride = null,
        IReadOnlyList<string>? driveRoots = null,
        bool? isAdminOverride = null,
        bool writeServiceLog = true)
    {
        var pointer = ServicePointerStore.Load(pointerPath);
        if (pointer == null || !pointer.IsValid()) return null;

        var dataDir = pointer.TargetDataDir;
        if (!Directory.Exists(dataDir)) return null;

        var settings = SchedulerSettingsStore.Load(Path.Combine(dataDir, "scheduler.json"));
        if (!settings.Enabled || !settings.UseWindowsService) return null;

        var state = ServiceStateStore.Load(dataDir);
        var previous = later(state.LastRunUtc, settings.LastRunUtc);
        bool onBattery = onBatteryOverride ?? PowerUtil.IsOnBattery();

        // TimeSpan.MaxValue stands in for "idle long enough" so interval gating applies.
        if (!SchedulerPolicy.IsDue(settings, nowUtc, TimeSpan.MaxValue, onBattery, previous)) return null;

        var rulesDir = Path.Combine(dataDir, "Rules");
        if (!File.Exists(Path.Combine(rulesDir, "cleanup-rules.tsv")))
            rulesDir = Path.Combine(exeDir, "rules");
        if (!File.Exists(Path.Combine(rulesDir, "cleanup-rules.tsv"))) return null;

        var backupsDir = Path.Combine(dataDir, "Backups");
        Directory.CreateDirectory(backupsDir);
        var drives = driveRoots ?? DriveUtil.GetFixedDrives().Select(d => d.RootPath).ToList();
        if (drives.Count == 0) return null;
        bool isAdmin = isAdminOverride ?? PathUtil.IsAdmin();

        ScheduledCleanResult result;
        using (AppPaths.UseUserEnvironment(pointer.TargetLocalAppData, pointer.TargetRoamingAppData, pointer.TargetUserProfile))
        {
            result = SchedulerRunner.RunOnce(rulesDir, backupsDir, drives, isAdmin, includeRegistry: false, CancellationToken.None);
            AppPaths.WriteLog($"[Scheduler service] {result.Summary}", dataDir);
        }

        state.LastRunUtc = nowUtc;
        state.LastResult = result.Summary;
        try { ServiceStateStore.Save(dataDir, state); } catch { }
        if (writeServiceLog)
            ServiceLog.Write($"[Scheduler service] Run for {pointer.TargetUserProfile}: {result.Summary}");
        return result;
    }

    private static DateTime? later(DateTime? a, DateTime? b)
    {
        if (a == null) return b;
        if (b == null) return a;
        return a.Value >= b.Value ? a : b;
    }
}

/// <summary>Plain text log for the Windows service and the elevated helper. Best effort.</summary>
public static class ServiceLog
{
    public static void Write(string message)
    {
        try
        {
            var dir = ServicePointerStore.ProgramDataDir;
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "service.log");
            var info = new FileInfo(path);
            if (info.Exists && info.Length > 512 * 1024)
            {
                try { File.Copy(path, path + ".old", overwrite: true); } catch { }
                File.WriteAllText(path, "");
            }
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never stop the service.
        }
    }
}
