using System.Diagnostics;
using System.Globalization;
using WinSweep.Core.Models;
using WinSweep.Core.Rules;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

public sealed class ScanEngine
{
    private readonly string _rulesDir;

    public ScanEngine(string rulesDir)
    {
        _rulesDir = rulesDir;
    }

    public RuleSet LoadRules() => RuleLoader.Load(_rulesDir);

    public ScanReport Scan(IReadOnlyList<string> driveRoots, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var report = new ScanReport { StartedAt = DateTime.Now };
        var rules = LoadRules();
        report.Warnings.AddRange(rules.Warnings);

        var selected = new HashSet<string>(DriveUtil.ResolveDriveRoots(driveRoots), StringComparer.OrdinalIgnoreCase);
        if (selected.Count == 0)
        {
            report.Warnings.Add("No local disk was selected.");
            report.RulesTotal = 0;
            report.RulesScanned = 0;
            report.Duration = sw.Elapsed;
            return report;
        }

        // A selected drive that is no longer ready is reported, so a scan never silently skips it.
        foreach (var unavailable in selected.Where(r => !Directory.Exists(r)).OrderBy(r => r, StringComparer.OrdinalIgnoreCase).ToList())
        {
            report.Warnings.Add($"Selected drive '{unavailable}' is not available and was not scanned.");
            selected.Remove(unavailable);
        }
        if (selected.Count == 0)
        {
            report.Warnings.Add("No available local disk was selected.");
            report.RulesTotal = 0;
            report.RulesScanned = 0;
            report.Duration = sw.Elapsed;
            return report;
        }

        var systemRoot = PathUtil.Normalize(AppPaths.SystemDriveRoot);
        bool systemSelected = selected.Contains(systemRoot);
        var extraDrives = selected
            .Where(r => !r.Equals(systemRoot, StringComparison.OrdinalIgnoreCase) && Directory.Exists(r))
            .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var ctx = new ScanContext
        {
            Rules = rules,
            SelectedDrives = selected,
            CancellationToken = ct
        };

        var allPathRules = rules.PathRules.Concat(rules.BrowserRules).ToList();
        int total = allPathRules.Count + (systemSelected ? rules.RegistryRules.Count : 0) + extraDrives.Count;
        report.RulesTotal = total;

        int done = 0;
        int itemsFound = 0;
        long bytesFound = 0;
        var allItems = new List<CleanItem>();

        void Report(string detail)
        {
            progress?.Report(new ScanProgress("Scanning", detail, done, total, itemsFound, bytesFound));
        }

        void Add(List<CleanItem> found)
        {
            foreach (var item in found) bytesFound += item.Bytes;
            itemsFound += found.Count;
            allItems.AddRange(found);
        }

        var extraInstallerRoots = new List<string>();
        foreach (var root in extraDrives)
        {
            foreach (var sub in new[] { "Downloads", "Installers" })
            {
                var path = Path.Combine(root, sub);
                try { if (Directory.Exists(path)) extraInstallerRoots.Add(path); }
                catch { }
            }
        }

        InstalledSoftwareIndex? installedSoftware = null;
        InstalledSoftwareIndex SoftwareIndex() => installedSoftware ??= InstalledSoftwareIndex.Load(ctx);

        Report("Preparing scan…");

        foreach (var rule in allPathRules)
        {
            ct.ThrowIfCancellationRequested();
            Report($"Checking: {rule.Name}");
            var found = new List<CleanItem>();
            try
            {
                switch (rule.Type)
                {
                    case PathRuleType.Directory:
                        found = PathScanner.ScanDirectoryRule(rule, ctx);
                        break;
                    case PathRuleType.Files:
                        found = PathScanner.ScanFilesRule(rule, ctx);
                        break;
                    case PathRuleType.AiCache:
                    case PathRuleType.AiHistory:
                        found = AiDiscoveryScanner.Scan(rule, ctx);
                        break;
                    case PathRuleType.Drivers:
                        if (systemSelected) found = DriverScanner.Scan(rule, ctx);
                        break;
                    case PathRuleType.Installers:
                        found = InstallerScanner.Scan(rule, ctx, extraInstallerRoots);
                        break;
                    case PathRuleType.Leftovers:
                        found = LeftoverScanner.Scan(rule, ctx, SoftwareIndex());
                        break;
                    case PathRuleType.Dism:
                        if (systemSelected)
                        {
                            var item = ctx.NewItem(rule, rule.Name, "Windows component store (WinSxS)", ItemKind.Dism);
                            item.DismArguments = string.IsNullOrWhiteSpace(rule.Target)
                                ? "/Online /Cleanup-Image /StartComponentCleanup"
                                : rule.Target;
                            item.NeedsAdmin = true;
                            found.Add(item);
                        }
                        break;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                ctx.AddWarning($"Rule '{rule.Id}' failed: {ex.Message}");
            }

            Add(found);
            done++;
            ct.ThrowIfCancellationRequested();
        }

        if (systemSelected)
        {
            foreach (var rule in rules.RegistryRules)
            {
                ct.ThrowIfCancellationRequested();
                Report($"Checking registry: {rule.Name}");
                var found = new List<CleanItem>();
                try
                {
                    found = RegistryScanner.Scan(rule, ctx, rule.Type == RegistryRuleType.OrphanSoftware ? SoftwareIndex() : null);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    ctx.AddWarning($"Registry rule '{rule.Id}' failed: {ex.Message}");
                }
                Add(found);
                done++;
            }
        }

        foreach (var root in extraDrives)
        {
            ct.ThrowIfCancellationRequested();
            var label = root.TrimEnd('\\');
            try
            {
                var info = new DriveInfo(root);
                label = info.Name.TrimEnd('\\');
            }
            catch { }
            Report($"Checking: {label} · other drive leftovers");
            var found = new List<CleanItem>();
            try
            {
                found = DriveScanner.Scan(root, label, ctx);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                ctx.AddWarning($"Drive '{label}' could not be fully scanned: {ex.Message}");
            }
            Add(found);
            done++;
        }

        // Stable, useful ordering: category, then largest items first.
        allItems.Sort((a, b) =>
        {
            int c = Categories.OrderOf(a.Category).CompareTo(Categories.OrderOf(b.Category));
            if (c != 0) return c;
            c = b.Bytes.CompareTo(a.Bytes);
            if (c != 0) return c;
            c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            return string.Compare(a.Location, b.Location, StringComparison.OrdinalIgnoreCase);
        });

        foreach (var item in allItems)
            item.Selected = item.DefaultSelected;

        report.Items = allItems;
        report.RulesScanned = done;
        report.Warnings.AddRange(ctx.Warnings);
        if (ctx.SkippedItems > 0)
            report.Warnings.Add($"{ctx.SkippedItems.ToString("N0", CultureInfo.InvariantCulture)} unreadable or changing entries were skipped.");
        report.Duration = sw.Elapsed;
        done = Math.Max(done, total);
        total = Math.Max(total, done);
        progress?.Report(new ScanProgress("Finishing", "Scan complete", done, total, itemsFound, bytesFound));
        return report;
    }
}
