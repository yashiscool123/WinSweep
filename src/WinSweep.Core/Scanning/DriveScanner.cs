using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

/// <summary>Finds common Windows junk folders at the root of non-system local disks.</summary>
public static class DriveScanner
{
    private static readonly Dictionary<string, string[]> Locations = new(StringComparer.OrdinalIgnoreCase)
    {
        ["windows-old"] = new[] { "Windows.old" },
        ["upgrade-leftovers"] = new[] { "$WINDOWS.~BT", "$WINDOWS.~WS" },
        ["windows-temp"] = new[] { @"Windows\Temp" },
        ["windows-update-downloads"] = new[] { @"Windows\SoftwareDistribution\Download" },
        ["delivery-optimization-cache"] = new[] { @"Windows\SoftwareDistribution\DeliveryOptimization" },
        ["windows-update-logs"] = new[] { @"Windows\Logs\WindowsUpdate", @"Windows\Logs\waasmedic" },
        ["windows-logs"] = new[] { @"Windows\Logs\CBS", @"Windows\Logs\DISM", @"Windows\Logs\MoSetup" },
        ["minidumps"] = new[] { @"Windows\Minidump" },
        ["kernel-dump"] = new[] { @"Windows\MEMORY.DMP" },
        ["recycle-bin"] = new[] { @"$Recycle.Bin" }
    };

    public static List<CleanItem> Scan(string driveRoot, string driveLabel, ScanContext ctx)
    {
        var items = new List<CleanItem>();
        var root = driveRoot.TrimEnd('\\') + "\\";

        foreach (var rule in ctx.Rules.PathRules)
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            if (!Locations.TryGetValue(rule.Id, out var relatives)) continue;

            var targets = string.Join(";", relatives.Select(rel => Path.Combine(root, rel)));
            List<CleanItem> found = rule.Type == PathRuleType.Files
                ? PathScanner.ScanFilesRule(rule, ctx, targets, $"{driveLabel} · {rule.Name}")
                : PathScanner.ScanDirectoryRule(rule, ctx, targets, $"{driveLabel} · {rule.Name}");
            foreach (var item in found)
            {
                item.NeedsAdmin = true;
                items.Add(item);
            }
        }

        return items;
    }
}
