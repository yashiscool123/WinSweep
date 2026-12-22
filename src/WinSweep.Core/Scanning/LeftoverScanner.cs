using WinSweep.Core.Models;
using WinSweep.Core.Rules;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

/// <summary>
/// Finds direct child folders under the rule target roots that clearly belong to an uninstalled app.
/// Only names in leftover-rules.tsv with Action=Candidate are reported; Protect names, installed apps,
/// generic names and unknown names are skipped. This keeps false positives low. Rules are opt-in.
/// </summary>
public static class LeftoverScanner
{
    public static List<CleanItem> Scan(PathRule rule, ScanContext ctx, InstalledSoftwareIndex? index = null)
    {
        var items = new List<CleanItem>();
        if (rule.DefaultSelected) return items; // Leftover rules are always opt-in.
        var knowledge = ctx.Rules.LeftoverRules;
        if (knowledge.Count == 0) return items; // Without the safe knowledge base, do not guess.
        index ??= InstalledSoftwareIndex.Load(ctx);
        var sensitive = CollectSensitivePaths(ctx);

        foreach (var pattern in rule.Target.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            var match = GlobExpander.Expand(pattern);
            foreach (var rawRoot in match.Directories)
            {
                ctx.CancellationToken.ThrowIfCancellationRequested();
                string root;
                try { root = PathUtil.Normalize(rawRoot); }
                catch { continue; }
                if (!ctx.IsDriveSelected(root) || !Directory.Exists(root) || PathUtil.IsReparsePoint(root)) continue;

                IEnumerable<string> children;
                try { children = Directory.EnumerateDirectories(root); }
                catch { continue; }

                foreach (var rawChild in children)
                {
                    ctx.CancellationToken.ThrowIfCancellationRequested();
                    string child;
                    try { child = PathUtil.Normalize(rawChild); }
                    catch { continue; }
                    if (!ctx.IsDriveSelected(child)) continue;
                    if (PathUtil.IsReparsePoint(child)) continue;
                    if (PathUtil.IsProtectedRoot(child)) continue;
                    try
                    {
                        if ((File.GetAttributes(child) & FileAttributes.System) != 0) continue;
                    }
                    catch { continue; }

                    var name = Path.GetFileName(child);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var candidate = LeftoverKnowledge.FindReportableCandidate(knowledge, index.IsLikelyInstalled, name, LeftoverScope.Folder);
                    if (candidate == null) continue; // Unknown, generic, protected or installed name: leave it alone.
                    if (OverlapsSensitive(child, sensitive)) continue;

                    var found = PathScanner.ScanDirectoryRule(rule, ctx, child, $"{name} (uninstalled app leftover)");
                    foreach (var item in found)
                    {
                        var owner = string.IsNullOrWhiteSpace(candidate.Owner) ? "its app" : candidate.Owner;
                        item.Description = $"{rule.Description} Folder named for {owner}, which is not in Installed apps. {candidate.Description}".Trim();
                        items.Add(item);
                    }
                }
            }
        }
        return items;
    }

    private static List<string> CollectSensitivePaths(ScanContext ctx)
    {
        var paths = new List<string>();
        foreach (var rule in ctx.Rules.PathRules)
        {
            if (!Categories.IsSensitive(rule.Category)) continue;
            if (rule.Type is not (PathRuleType.Directory or PathRuleType.Files)) continue;
            foreach (var pattern in rule.Target.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    var match = GlobExpander.Expand(pattern);
                    foreach (var dir in match.Directories) paths.Add(PathUtil.Normalize(dir));
                    foreach (var file in match.Files) paths.Add(PathUtil.Normalize(file));
                }
                catch { }
            }
        }
        return paths;
    }

    private static bool OverlapsSensitive(string candidate, List<string> sensitive)
    {
        foreach (var path in sensitive)
        {
            if (PathUtil.IsUnderOrEqual(path, candidate) || PathUtil.IsUnderOrEqual(candidate, path)) return true;
        }
        return false;
    }
}
