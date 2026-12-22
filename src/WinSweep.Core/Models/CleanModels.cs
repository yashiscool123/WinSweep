using WinSweep.Core.Utilities;

namespace WinSweep.Core.Models;

public enum RiskLevel
{
    Safe = 0,
    Review = 1,
    Caution = 2
}

public enum ItemKind
{
    DirectoryContents,
    Files,
    RegistryKey,
    RegistryValues,
    DriverPackage,
    Dism
}

public sealed class CategoryInfo
{
    public required string Name { get; init; }
    public required string ShortName { get; init; }
    public required string Description { get; init; }
    public string AccentHex { get; init; } = "#2DD4BF";
}

public static class Categories
{
    public const string AiCache = "AI Application Cache";
    public const string AiHistory = "AI Application History";
    public const string AiModels = "AI Model Downloads";
    public const string WindowsTemp = "Windows Temporary Files";
    public const string WindowsUpdate = "Windows Update Leftovers";
    public const string OldDrivers = "Old Drivers";
    public const string OldInstallers = "Old Software Installers";
    public const string AppLogs = "Application Logs & Temp";
    public const string BrowserCleaning = "Browser Cleaning";
    public const string DeveloperCaches = "Developer Caches";
    public const string Leftovers = "Uninstalled App Leftovers";
    public const string Registry = "Registry Junk";
    public const string Sensitive = "Sign-in, License & Keys";

    public static readonly IReadOnlyList<CategoryInfo> All = new[]
    {
        new CategoryInfo { Name = AiCache, ShortName = "AI app cache", Description = "Caches, logs and crash reports from AI desktop apps and coding assistants.", AccentHex = "#2DD4BF" },
        new CategoryInfo { Name = AiHistory, ShortName = "AI app history", Description = "Local chat history, workspaces and sign-in state. Off by default.", AccentHex = "#A78BFA" },
        new CategoryInfo { Name = AiModels, ShortName = "AI models", Description = "Downloaded model weights. They can be downloaded again. Off by default.", AccentHex = "#F472B6" },
        new CategoryInfo { Name = WindowsTemp, ShortName = "Windows temp", Description = "Temporary files, crash dumps, error reports and old Windows logs.", AccentHex = "#60A5FA" },
        new CategoryInfo { Name = WindowsUpdate, ShortName = "Windows Update", Description = "Update download caches, old upgrade folders and component cleanup.", AccentHex = "#38BDF8" },
        new CategoryInfo { Name = OldDrivers, ShortName = "Old drivers", Description = "Older copies of third-party driver packages. The newest copy is kept.", AccentHex = "#FB923C" },
        new CategoryInfo { Name = OldInstallers, ShortName = "Old installers", Description = "Installers in your folders for versions older than the app already installed.", AccentHex = "#FACC15" },
        new CategoryInfo { Name = AppLogs, ShortName = "App logs & temp", Description = "Logs, caches, update leftovers and crash reports from other apps.", AccentHex = "#34D399" },
        new CategoryInfo { Name = BrowserCleaning, ShortName = "Browser caches", Description = "Caches, shader caches, service-worker scripts and crash reports from web browsers. History, cookies and passwords are not touched.", AccentHex = "#22D3EE" },
        new CategoryInfo { Name = DeveloperCaches, ShortName = "Developer caches", Description = "Package manager download caches that can be fetched again. Off by default.", AccentHex = "#94A3B8" },
        new CategoryInfo { Name = Leftovers, ShortName = "App leftovers", Description = "Files and registry keys left behind by apps that are no longer installed. Check each item before removal. Off by default.", AccentHex = "#F59E0B" },
        new CategoryInfo { Name = Registry, ShortName = "Registry junk", Description = "Stale program names, missing App Paths, orphaned uninstall entries and privacy traces.", AccentHex = "#F87171" },
        new CategoryInfo { Name = Sensitive, ShortName = "Sign-in & keys", Description = "Saved passwords, cookies, license files, keys and browsing history. Never selected by Recommended. Select items only if you want them removed.", AccentHex = "#FB7185" }
    };

    public static bool IsSensitive(string? category) =>
        !string.IsNullOrEmpty(category) && category.Equals(Sensitive, StringComparison.OrdinalIgnoreCase);

    private static readonly Dictionary<string, int> Order =
        All.Select((c, i) => (c.Name, i)).ToDictionary(x => x.Name, x => x.i, StringComparer.OrdinalIgnoreCase);

    public static int OrderOf(string category) => Order.TryGetValue(category, out var i) ? i : 99;

    public static CategoryInfo? Find(string category) => All.FirstOrDefault(c => c.Name.Equals(category, StringComparison.OrdinalIgnoreCase));
}

public sealed class CleanItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string RuleId { get; set; } = "";
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public string Description { get; set; } = "";
    public RiskLevel Risk { get; set; } = RiskLevel.Safe;
    public bool DefaultSelected { get; set; }
    public bool Selected { get; set; }
    public bool NeedsAdmin { get; set; }
    public ItemKind Kind { get; set; }
    public long Bytes { get; set; }
    public int FileCount { get; set; }
    public int EntryCount { get; set; }
    public bool SizeUnknown { get; set; }

    // File items: directory roots whose contents are removed, or explicit files.
    public List<string> Paths { get; set; } = new();
    public bool DeleteRoot { get; set; }
    public DateTime? OlderThanUtc { get; set; }

    // Registry items.
    public string RegistryHive { get; set; } = "";
    public string RegistrySubKey { get; set; } = "";
    public List<string>? ValueNames { get; set; }

    // Driver items.
    public string DriverPublishedName { get; set; } = "";
    public string DriverOriginalName { get; set; } = "";
    public string DriverVersion { get; set; } = "";
    public string DriverProvider { get; set; } = "";

    // DISM action.
    public string DismArguments { get; set; } = "";

    public string RegistryPath =>
        string.IsNullOrEmpty(RegistrySubKey) ? RegistryHive :
        string.IsNullOrEmpty(RegistryHive) ? RegistrySubKey :
        $"{RegistryHive}\\{RegistrySubKey}";

    public string SizeText => Kind switch
    {
        ItemKind.RegistryKey => "1 key",
        ItemKind.RegistryValues => $"{Math.Max(EntryCount, ValueNames?.Count ?? 0)} {(Math.Max(EntryCount, ValueNames?.Count ?? 0) == 1 ? "value" : "values")}",
        ItemKind.Dism => "DISM action",
        _ => SizeUnknown ? "Unknown" : ByteFormatter.Format(Bytes)
    };

    public string RiskLabel => Risk switch
    {
        RiskLevel.Safe => "Safe",
        RiskLevel.Review => "Review",
        _ => "Caution"
    };

    public CleanItem Clone() => (CleanItem)MemberwiseClone();
}

public sealed record DriveSummary(string RootPath, string Name, string Label, long TotalBytes, long FreeBytes)
{
    public double FreeFraction => TotalBytes > 0 ? Math.Clamp((double)FreeBytes / TotalBytes, 0, 1) : 0;
}

public sealed record ScanProgress(string Phase, string Detail, int RulesDone, int RulesTotal, int ItemsFound, long BytesFound)
{
    public double Fraction => RulesTotal <= 0 ? 0 : Math.Clamp((double)RulesDone / RulesTotal, 0, 1);
}

public sealed class ScanReport
{
    public List<CleanItem> Items { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public DateTime StartedAt { get; set; }
    public TimeSpan Duration { get; set; }
    public int RulesScanned { get; set; }
    public int RulesTotal { get; set; }
    public long SkippedItems { get; set; }

    public long TotalBytes => Items.Sum(i => i.Bytes);
    public int TotalItems => Items.Count;
    public long TotalSelectedBytes => Items.Where(i => i.Selected).Sum(i => i.Bytes);
    public int TotalSelectedItems => Items.Count(i => i.Selected);

    public long RegistryEntryCount => Items
        .Where(i => i.Kind is ItemKind.RegistryKey or ItemKind.RegistryValues)
        .Sum(i => i.Kind == ItemKind.RegistryKey ? 1 : Math.Max(i.EntryCount, i.ValueNames?.Count ?? 0));

    public long BytesFor(params string[] categories)
    {
        var set = new HashSet<string>(categories, StringComparer.OrdinalIgnoreCase);
        return Items.Where(i => set.Contains(i.Category)).Sum(i => i.Bytes);
    }

    public int CountFor(params string[] categories)
    {
        var set = new HashSet<string>(categories, StringComparer.OrdinalIgnoreCase);
        return Items.Count(i => set.Contains(i.Category));
    }
}

public sealed record CleanProgress(string Detail, int ItemsDone, int ItemsTotal, int ItemPercent);

public enum ItemOutcome
{
    Cleaned,
    Partial,
    Failed,
    Skipped,
    NotBackedUp
}

public sealed class ItemResult
{
    public string ItemId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public ItemOutcome Outcome { get; set; }
    public long BytesFreed { get; set; }
    public int FilesDeleted { get; set; }
    public int FilesSkipped { get; set; }
    public string Message { get; set; } = "";
}

public sealed class CleanResult
{
    public DateTime StartedAt { get; set; }
    public TimeSpan Duration { get; set; }
    public long BytesFreed { get; set; }
    public int FilesDeleted { get; set; }
    public int FilesSkipped { get; set; }
    public int ItemsCleaned { get; set; }
    public int ItemsPartial { get; set; }
    public int ItemsFailed { get; set; }
    public int ItemsSkipped { get; set; }
    public int RegistryKeysRemoved { get; set; }
    public int RegistryValuesRemoved { get; set; }
    public int RegistryItemsBackedUp { get; set; }
    public string? RegistryBackupPath { get; set; }
    public string? ManifestPath { get; set; }
    public long? SystemDriveFreeBefore { get; set; }
    public long? SystemDriveFreeAfter { get; set; }
    public List<ItemResult> ItemResults { get; set; } = new();
    public List<string> Errors { get; set; } = new();
    public bool Canceled { get; set; }
}

public sealed class CleanManifest
{
    public string App { get; set; } = "WinSweep";
    public int Version { get; set; } = 1;
    public DateTime StartedAt { get; set; }
    public DateTime FinishedAt { get; set; }
    public string? RegistryBackup { get; set; }
    public long BytesFreed { get; set; }
    public int FilesDeleted { get; set; }
    public int FilesSkipped { get; set; }
    public int RegistryKeysRemoved { get; set; }
    public int RegistryValuesRemoved { get; set; }
    public bool Canceled { get; set; }
    public List<ItemResult> Items { get; set; } = new();
    public List<string> Errors { get; set; } = new();
}

public enum BackupKind
{
    RegistryBackup,
    CleanupManifest
}

public sealed class BackupInfo
{
    public BackupKind Kind { get; set; }
    public string FilePath { get; set; } = "";
    public DateTime CreatedLocal { get; set; }
    public long SizeBytes { get; set; }
    public string Summary { get; set; } = "";
}
