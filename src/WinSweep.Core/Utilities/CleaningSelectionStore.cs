using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinSweep.Core.Models;

namespace WinSweep.Core.Utilities;

/// <summary>
/// User choices for cleaning: disk check boxes and scan result check boxes.
/// Stored in %LOCALAPPDATA%\WinSweep\cleaning-selection.json.
/// </summary>
public sealed class CleaningPreferences
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>Saved state of each local disk check box, keyed by drive root.</summary>
    public Dictionary<string, bool> Drives { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Item check box states that differ from the rule default, keyed by a stable item key.</summary>
    public Dictionary<string, bool> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class CleaningSelectionStore
{
    public const int MaxStoredItems = 20000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "cleaning-selection.json");

    public static CleaningPreferences Load(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            if (!File.Exists(file)) return new CleaningPreferences();
            var loaded = JsonSerializer.Deserialize<CleaningPreferences>(File.ReadAllText(file), JsonOptions);
            if (loaded == null) return new CleaningPreferences();
            loaded.Version = CleaningPreferences.CurrentVersion;
            loaded.Drives = new Dictionary<string, bool>(loaded.Drives ?? new Dictionary<string, bool>(), StringComparer.OrdinalIgnoreCase);
            loaded.Items = new Dictionary<string, bool>(loaded.Items ?? new Dictionary<string, bool>(), StringComparer.OrdinalIgnoreCase);
            return loaded;
        }
        catch
        {
            // A broken preferences file must not stop the app. Fall back to the rule defaults.
            return new CleaningPreferences();
        }
    }

    public static void Save(CleaningPreferences preferences, string? path = null)
    {
        var file = path ?? DefaultPath;
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(preferences, JsonOptions));
        File.Move(temp, file, overwrite: true);
    }

    /// <summary>
    /// Stable key for one scan result item. It uses the rule, category, kind, name, location
    /// and registry path, so the key stays the same across scans and app restarts.
    /// </summary>
    public static string KeyFor(CleanItem item)
    {
        var key = string.Join("\n", new[]
        {
            item.RuleId ?? "",
            item.Category ?? "",
            ((int)item.Kind).ToString(CultureInfo.InvariantCulture),
            item.Name ?? "",
            item.Location ?? "",
            item.RegistryHive ?? "",
            item.RegistrySubKey ?? ""
        }).ToLowerInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hash, 0, 16).ToLowerInvariant();
    }

    /// <summary>Applies saved check box choices to a new scan report. Unsaved items keep the rule default.</summary>
    public static void Apply(CleaningPreferences preferences, ScanReport report, bool isAdmin)
    {
        foreach (var item in report.Items)
        {
            if (preferences.Items.TryGetValue(KeyFor(item), out var saved))
                item.Selected = saved && (isAdmin || !item.NeedsAdmin);
            else if (!isAdmin && item.NeedsAdmin)
                item.Selected = false;
        }
    }

    /// <summary>
    /// Saves the check box state of each item in the report when it differs from the rule default.
    /// Items that match the default are removed from the overrides, so bulk reset to Recommended works.
    /// </summary>
    public static void Remember(CleaningPreferences preferences, IEnumerable<CleanItem> items, bool isAdmin, int maxItems = MaxStoredItems)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            var key = KeyFor(item);
            seen.Add(key);
            bool effectiveDefault = item.DefaultSelected && (isAdmin || !item.NeedsAdmin);
            // In standard mode admin items are forced off. Keep any saved admin-mode choice.
            if (!isAdmin && item.NeedsAdmin && !item.Selected) continue;
            if (item.Selected == effectiveDefault) preferences.Items.Remove(key);
            else preferences.Items[key] = item.Selected;
        }
        if (preferences.Items.Count <= maxItems) return;

        // Keep the current report first, then keep other saved choices up to the cap.
        var keep = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in preferences.Items)
        {
            if (seen.Contains(pair.Key) && keep.Count < maxItems) keep[pair.Key] = pair.Value;
        }
        foreach (var pair in preferences.Items)
        {
            if (keep.Count >= maxItems) break;
            keep.TryAdd(pair.Key, pair.Value);
        }
        preferences.Items = keep;
    }

    private static string DriveKey(string rootPath)
    {
        try { return PathUtil.Normalize(rootPath); }
        catch { return rootPath; }
    }

    /// <summary>Returns the saved state of a disk check box. A disk with no saved state uses the default.</summary>
    public static bool GetDriveChecked(CleaningPreferences preferences, string rootPath, bool defaultChecked = true)
    {
        if (string.IsNullOrWhiteSpace(rootPath)) return defaultChecked;
        return preferences.Drives.TryGetValue(DriveKey(rootPath), out var saved) ? saved : defaultChecked;
    }

    /// <summary>Saves the current state of all disk check boxes.</summary>
    public static void SetDrives(CleaningPreferences preferences, IEnumerable<(string RootPath, bool Checked)> drives)
    {
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var (root, isChecked) in drives)
        {
            if (!string.IsNullOrWhiteSpace(root)) map[DriveKey(root)] = isChecked;
        }
        preferences.Drives = map;
    }
}
