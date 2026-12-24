using System.Text.Json;
using System.Text.Json.Serialization;
using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scheduling;

public enum SchedulerTrigger
{
    Idle = 0,
    Interval = 1,
    Both = 2
}

/// <summary>User settings for the background scheduler. Stored in %LOCALAPPDATA%\WinSweep\scheduler.json.</summary>
public sealed class SchedulerSettings
{
    public const int MinIntervalMinutes = 15;
    public const int MaxIntervalMinutes = 1440;
    public const int MinIdleMinutes = 1;
    public const int MaxIdleMinutes = 720;

    /// <summary>The scheduler is opt-in. It is off until the user turns it on.</summary>
    public bool Enabled { get; set; }
    public SchedulerTrigger Trigger { get; set; } = SchedulerTrigger.Interval;
    public int IntervalMinutes { get; set; } = 60;
    public int IdleMinutes { get; set; } = 15;
    public bool RunOnBattery { get; set; }
    public bool RunInBackground { get; set; }
    public bool StartWithWindows { get; set; }
    public bool UseWindowsService { get; set; }
    public DateTime? EnabledAtUtc { get; set; }
    public DateTime? LastRunUtc { get; set; }
    public string? LastResult { get; set; }

    public SchedulerSettings Normalize()
    {
        if (!Enum.IsDefined(Trigger)) Trigger = SchedulerTrigger.Interval;
        IntervalMinutes = Math.Clamp(IntervalMinutes, MinIntervalMinutes, MaxIntervalMinutes);
        IdleMinutes = Math.Clamp(IdleMinutes, MinIdleMinutes, MaxIdleMinutes);
        if (LastResult is { Length: > 400 }) LastResult = LastResult[..400];
        return this;
    }
}

public static class SchedulerSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "scheduler.json");

    public static SchedulerSettings Load(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            if (!File.Exists(file)) return new SchedulerSettings().Normalize();
            return (JsonSerializer.Deserialize<SchedulerSettings>(File.ReadAllText(file), JsonOptions) ?? new SchedulerSettings()).Normalize();
        }
        catch
        {
            // A broken settings file must not start a background cleanup. Fall back to off.
            return new SchedulerSettings().Normalize();
        }
    }

    public static void Save(SchedulerSettings settings, string? path = null)
    {
        settings.Normalize();
        var file = path ?? DefaultPath;
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(file, JsonSerializer.Serialize(settings, JsonOptions));
    }
}

/// <summary>Decides when the scheduler is due and which scan items it may clean.</summary>
public static class SchedulerPolicy
{
    /// <summary>
    /// The scheduler is due when it is enabled, power rules allow it, and either the repeat
    /// interval passed or the PC was idle long enough. An idle run waits at least the repeat
    /// interval after the previous run, so it never runs again every few seconds while idle.
    /// </summary>
    public static bool IsDue(SchedulerSettings settings, DateTime nowUtc, TimeSpan idleTime, bool onBattery, DateTime? lastRunUtc)
    {
        if (settings == null || !settings.Enabled) return false;
        if (onBattery && !settings.RunOnBattery) return false;

        var previous = later(lastRunUtc, settings.LastRunUtc);
        var interval = TimeSpan.FromMinutes(Math.Clamp(settings.IntervalMinutes, SchedulerSettings.MinIntervalMinutes, SchedulerSettings.MaxIntervalMinutes));
        var idleNeeded = TimeSpan.FromMinutes(Math.Clamp(settings.IdleMinutes, SchedulerSettings.MinIdleMinutes, SchedulerSettings.MaxIdleMinutes));

        bool intervalTrigger = settings.Trigger is SchedulerTrigger.Interval or SchedulerTrigger.Both;
        bool idleTrigger = settings.Trigger is SchedulerTrigger.Idle or SchedulerTrigger.Both;

        if (intervalTrigger)
        {
            // The first interval run happens one interval after the scheduler was turned on.
            var baseline = previous ?? settings.EnabledAtUtc;
            if (baseline == null || nowUtc - baseline.Value >= interval) return true;
        }

        if (idleTrigger && idleTime >= idleNeeded)
        {
            if (previous == null || nowUtc - previous.Value >= interval) return true;
        }

        return false;
    }

    private static DateTime? later(DateTime? a, DateTime? b)
    {
        if (a == null) return b;
        if (b == null) return a;
        return a.Value >= b.Value ? a : b;
    }

    /// <summary>
    /// Returns the items a scheduled run may clean: only the pre-marked entries (Safe rules that
    /// are on by default). Sign-in, license and key entries, history, leftovers, DISM and other
    /// off-by-default items are never included. Items that need administrator rights are skipped
    /// in standard mode, and registry items are skipped when the run cannot use the user's hive.
    /// </summary>
    public static List<CleanItem> SelectItems(IEnumerable<CleanItem> items, bool isAdmin, bool includeRegistry)
    {
        var result = new List<CleanItem>();
        foreach (var item in items)
        {
            if (!item.DefaultSelected || item.Risk != RiskLevel.Safe) continue;
            if (Categories.IsSensitive(item.Category)) continue;
            if (item.Category.Equals(Categories.Leftovers, StringComparison.OrdinalIgnoreCase)) continue;
            if (item.Category.Equals(Categories.AiHistory, StringComparison.OrdinalIgnoreCase)) continue;
            if (item.Kind == ItemKind.Dism) continue;
            if (item.NeedsAdmin && !isAdmin) continue;
            if (!includeRegistry && item.Kind is ItemKind.RegistryKey or ItemKind.RegistryValues) continue;
            var copy = item.Clone();
            copy.Selected = true;
            result.Add(copy);
        }
        return result;
    }
}
