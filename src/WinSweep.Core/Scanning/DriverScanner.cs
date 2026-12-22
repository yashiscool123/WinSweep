using System.Globalization;
using System.Text.RegularExpressions;
using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

public sealed class DriverPackageInfo
{
    public string PublishedName { get; set; } = "";
    public string OriginalName { get; set; } = "";
    public string Provider { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string VersionText { get; set; } = "";
    public string DateText { get; set; } = "";
    public Version? Version { get; set; }
    public DateTime? Date { get; set; }
}

/// <summary>
/// Finds older copies of third-party driver packages. Only packages with the same original INF
/// and a strictly lower version than the newest copy are reported. Deletion uses plain
/// "pnputil /delete-driver" without /force or /uninstall, so packages in use are never forced out.
/// </summary>
public static partial class DriverScanner
{
    [GeneratedRegex(@"(?<date>\d{1,4}[/.\-]\d{1,2}[/.\-]\d{1,4})\s+(?<ver>\d+(?:\.\d+){1,3})")]
    private static partial Regex VersionLineRegex();

    [GeneratedRegex(@"\boem\d+\.inf\b", RegexOptions.IgnoreCase)]
    private static partial Regex PublishedRegex();

    [GeneratedRegex(@"(?im)^\s*DriverVer\s*=\s*(?<date>[^,\r\n]+?)\s*,\s*(?<ver>[0-9.]+)")]
    private static partial Regex InfDriverVerRegex();

    public static List<CleanItem> Scan(PathRule rule, ScanContext ctx)
    {
        var items = new List<CleanItem>();
        var pnputil = Path.Combine(AppPaths.WindowsDir, "System32", "pnputil.exe");
        var run = ProcessRunner.Run(pnputil, "/enum-drivers", 45_000, ctx.CancellationToken);
        if (run.Canceled) throw new OperationCanceledException(ctx.CancellationToken);
        if (run.ExitCode != 0 || string.IsNullOrWhiteSpace(run.StdOut))
        {
            ctx.AddWarning("Driver scan could not list driver packages: " + FirstLine(run.CombinedOutput));
            return items;
        }

        var packages = ParseEnumOutput(run.StdOut);
        var groups = packages
            .Where(p => p.OriginalName.Length > 0 && p.Version != null && p.PublishedName.Length > 0)
            .GroupBy(p => p.OriginalName, StringComparer.OrdinalIgnoreCase);

        var repo = Path.Combine(AppPaths.WindowsDir, "System32", "DriverStore", "FileRepository");

        var pending = new List<(DriverPackageInfo Old, DriverPackageInfo Newest)>();
        foreach (var group in groups)
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            var ordered = group
                .OrderByDescending(p => p.Version!, Comparer<Version>.Create(VersionUtil.Compare))
                .ThenByDescending(p => p.Date ?? DateTime.MinValue)
                .ToList();
            if (ordered.Count < 2) continue;

            var newest = ordered[0];
            for (int i = 1; i < ordered.Count; i++)
            {
                ctx.CancellationToken.ThrowIfCancellationRequested();
                var old = ordered[i];
                if (old.Version == null || newest.Version == null) continue;
                if (VersionUtil.Compare(old.Version, newest.Version) >= 0) continue;
                pending.Add((old, newest));
            }
        }

        if (pending.Count == 0) return items;

        var located = new (string? Folder, long Bytes, int Files, long Skipped)[pending.Count];
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = DiskUtil.ScanWorkers(repo),
            CancellationToken = ctx.CancellationToken
        };
        try
        {
            Parallel.For(0, pending.Count, options, i =>
            {
                var old = pending[i].Old;
                var folder = LocatePackageFolder(repo, old, ctx);
                long bytes = 0;
                int files = 0;
                long skipped = 0;
                if (folder != null) (bytes, files, skipped) = TreeMeasure.Measure(folder, skipSystemDirectories: false, ctx.CancellationToken);
                located[i] = (folder, bytes, files, skipped);
            });
        }
        catch (AggregateException ex) when (ex.InnerException is OperationCanceledException)
        {
            throw new OperationCanceledException(ctx.CancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        ctx.CancellationToken.ThrowIfCancellationRequested();

        long skippedTotal = 0;
        for (int i = 0; i < pending.Count; i++)
        {
            var (old, newest) = pending[i];
            var (folder, bytes, files, skipped) = located[i];
            skippedTotal += skipped;

            var item = ctx.NewItem(
                rule,
                $"Older driver: {old.OriginalName} ({old.VersionText})",
                $"{Fallback(old.Provider, "Unknown provider")} · {old.PublishedName} · newest kept: {newest.VersionText} ({newest.PublishedName})",
                ItemKind.DriverPackage);
            item.Bytes = bytes;
            item.FileCount = files;
            item.SizeUnknown = folder == null;
            item.NeedsAdmin = true;
            item.DriverPublishedName = old.PublishedName;
            item.DriverOriginalName = old.OriginalName;
            item.DriverVersion = old.VersionText;
            item.DriverProvider = old.Provider;
            item.Description = $"{rule.Description} Package date: {Fallback(old.DateText, "unknown")}. Removal is skipped if any device still uses it.";
            items.Add(item);
        }
        if (skippedTotal > 0) ctx.SkippedItems += skippedTotal;

        return items;
    }

    public static List<DriverPackageInfo> ParseEnumOutput(string output)
    {
        var result = new List<DriverPackageInfo>();
        var blocks = Regex.Split(output.Replace("\r\n", "\n").Trim(), @"(?:\n[ \t]*){2,}");
        foreach (var block in blocks)
        {
            if (!PublishedRegex().IsMatch(block)) continue;
            var lines = block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lines.Length < 2) continue;

            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines)
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                var key = line[..colon].Trim();
                var value = line[(colon + 1)..].Trim();
                if (key.Length > 0 && !fields.ContainsKey(key)) fields[key] = value;
            }

            var published = GetField(fields, "Published Name") ?? "";
            if (!PublishedRegex().IsMatch(published))
            {
                var m = PublishedRegex().Match(block);
                published = m.Success ? m.Value : "";
            }
            if (published.Length == 0) continue;
            published = Path.GetFileName(published);

            var original = GetField(fields, "Original Name");
            if (string.IsNullOrWhiteSpace(original))
            {
                original = lines.Skip(1).FirstOrDefault(l => !l.Contains(':') && l.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) &&
                                                               !l.Equals(published, StringComparison.OrdinalIgnoreCase));
            }
            if (string.IsNullOrWhiteSpace(original)) continue;
            original = Path.GetFileName(original.Trim());

            var provider = GetField(fields, "Provider Name") ?? (lines.Length > 2 && !lines[2].Contains(':') ? lines[2] : "");
            var className = GetField(fields, "Class Name") ?? "";
            var versionLine = GetField(fields, "Driver Version") ?? lines.FirstOrDefault(l => VersionLineRegex().IsMatch(l)) ?? "";

            var info = new DriverPackageInfo
            {
                PublishedName = published,
                OriginalName = original,
                Provider = provider.Trim(),
                ClassName = className.Trim()
            };

            var vm = VersionLineRegex().Match(versionLine);
            if (vm.Success)
            {
                info.DateText = vm.Groups["date"].Value;
                info.VersionText = vm.Groups["ver"].Value;
                info.Version = VersionUtil.TryParseVersion(info.VersionText);
                if (VersionUtil.TryParseDriverDate(info.DateText, out var date)) info.Date = date;
            }
            else
            {
                // Some localized outputs put a version here without a date.
                info.Version = VersionUtil.ParseLoose(versionLine);
                info.VersionText = info.Version != null ? VersionUtil.Compact(info.Version) : versionLine.Trim();
            }

            result.Add(info);
        }
        return result;
    }

    private static string? GetField(Dictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var value) ? value : null;

    private static string Fallback(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private static string FirstLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "no output";
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "no output";
    }

    private static string? LocatePackageFolder(string repo, DriverPackageInfo package, ScanContext ctx)
    {
        if (!Directory.Exists(repo) || string.IsNullOrWhiteSpace(package.OriginalName)) return null;
        try
        {
            var publishedInf = Path.Combine(AppPaths.WindowsDir, "INF", package.PublishedName);
            var targetVersion = package.Version;
            DateTime? targetDate = package.Date;
            if (File.Exists(publishedInf))
            {
                try
                {
                    var text = File.ReadAllText(publishedInf);
                    var m = InfDriverVerRegex().Match(text);
                    if (m.Success)
                    {
                        targetVersion = VersionUtil.TryParseVersion(m.Groups["ver"].Value) ?? targetVersion;
                        if (VersionUtil.TryParseDriverDate(m.Groups["date"].Value, out var d)) targetDate = d;
                    }
                }
                catch { }
            }
            if (targetVersion == null) return null;

            var candidates = Directory.EnumerateDirectories(repo, package.OriginalName + "*").ToList();
            string? best = null;
            int bestRank = -1;
            foreach (var dir in candidates)
            {
                ctx.CancellationToken.ThrowIfCancellationRequested();
                var dirName = Path.GetFileName(dir);
                if (!dirName.StartsWith(package.OriginalName, StringComparison.OrdinalIgnoreCase)) continue;

                var inf = Path.Combine(dir, package.OriginalName);
                if (!File.Exists(inf))
                {
                    try { inf = Directory.EnumerateFiles(dir, "*.inf").FirstOrDefault() ?? inf; }
                    catch { }
                }
                if (!File.Exists(inf)) continue;

                string text;
                try { text = File.ReadAllText(inf); }
                catch { continue; }
                var m = InfDriverVerRegex().Match(text);
                if (!m.Success) continue;
                var v = VersionUtil.TryParseVersion(m.Groups["ver"].Value);
                if (v == null || VersionUtil.Compare(v, targetVersion) != 0) continue;

                int rank = 1;
                if (targetDate.HasValue && VersionUtil.TryParseDriverDate(m.Groups["date"].Value, out var d) && d.Date == targetDate.Value.Date)
                    rank = 2;
                if (rank > bestRank)
                {
                    bestRank = rank;
                    best = dir;
                    if (rank == 2) break;
                }
            }

            if (best == null && candidates.Count == 1) best = candidates[0];
            return best;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

}
