using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

public sealed class ScanContext
{
    public required RuleSet Rules { get; init; }
    public required HashSet<string> SelectedDrives { get; init; }
    public required CancellationToken CancellationToken { get; init; }

    /// <summary>Folders already reported by an earlier rule. Later rules skip these folders and their children.</summary>
    public HashSet<string> Claimed { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Warnings { get; } = new();
    public long SkippedItems { get; set; }

    public void Claim(string directory)
    {
        try { Claimed.Add(PathUtil.Normalize(directory)); }
        catch { }
    }

    public bool IsClaimed(string path)
    {
        string? current;
        try { current = PathUtil.Normalize(path); }
        catch { return false; }

        while (!string.IsNullOrEmpty(current))
        {
            if (Claimed.Contains(current)) return true;
            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || parent.Equals(current, StringComparison.OrdinalIgnoreCase)) break;
            current = parent;
        }
        return false;
    }

    /// <summary>Returns true when another rule has claimed a folder inside this directory.</summary>
    public bool HasClaimUnder(string directory)
    {
        if (Claimed.Count == 0) return false;
        string root;
        try { root = PathUtil.Normalize(directory); }
        catch { return true; }
        foreach (var claim in Claimed)
        {
            if (claim.Length <= root.Length) continue;
            if (!claim.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
            if (root.EndsWith('\\') || claim[root.Length] == '\\') return true;
        }
        return false;
    }

    public bool IsDriveSelected(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return !string.IsNullOrEmpty(root) && SelectedDrives.Contains(PathUtil.Normalize(root));
        }
        catch
        {
            return false;
        }
    }

    public void AddWarning(string warning)
    {
        if (Warnings.Count >= 25) return;
        if (!Warnings.Contains(warning, StringComparer.OrdinalIgnoreCase)) Warnings.Add(warning);
    }

    public CleanItem NewItem(PathRule rule, string name, string location, ItemKind kind, string? description = null)
    {
        bool selected = rule.DefaultSelected;
        return new CleanItem
        {
            RuleId = rule.Id,
            Category = rule.Category,
            Name = name,
            Location = location,
            Description = description ?? rule.Description,
            Risk = rule.Risk,
            DefaultSelected = selected,
            Selected = selected,
            Kind = kind
        };
    }
}
