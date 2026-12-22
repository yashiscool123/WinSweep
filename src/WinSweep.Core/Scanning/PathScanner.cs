using System.Collections.Concurrent;
using System.IO.Enumeration;
using WinSweep.Core.Models;
using WinSweep.Core.Rules;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

public static class PathScanner
{
    public static List<CleanItem> ScanDirectoryRule(PathRule rule, ScanContext ctx, string? targetOverride = null, string? nameOverride = null, string? labelPrefix = null)
    {
        var items = new List<CleanItem>();
        var targets = targetOverride ?? rule.Target;
        DateTime? cutoff = rule.MinAgeHours > 0 ? DateTime.UtcNow.AddHours(-rule.MinAgeHours) : null;

        foreach (var pattern in SplitTargets(targets))
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            var match = GlobExpander.Expand(pattern);

            foreach (var rawRoot in match.Directories)
            {
                ctx.CancellationToken.ThrowIfCancellationRequested();
                string root;
                try { root = PathUtil.Normalize(rawRoot); }
                catch { continue; }

                if (!ctx.IsDriveSelected(root)) continue;
                if (ctx.IsClaimed(root)) continue;
                if (PathUtil.IsProtectedRoot(root))
                {
                    ctx.AddWarning($"Rule '{rule.Id}' pointed at a protected folder and was skipped: {root}");
                    continue;
                }
                if (PathUtil.IsReparsePoint(root))
                {
                    ctx.SkippedItems++;
                    continue;
                }

                var (bytes, fileCount) = ScanDirectory(root, cutoff, rule.MaxDepth, ctx);
                if (fileCount == 0) continue;

                string label = labelPrefix == null ? rule.Name : $"{labelPrefix} · {rule.Name}";
                var item = ctx.NewItem(rule, nameOverride ?? label, PathUtil.FriendlyPath(root), ItemKind.DirectoryContents);
                item.Bytes = bytes;
                item.FileCount = fileCount;
                item.Paths.Add(root);
                item.DeleteRoot = rule.DeleteRoot;
                item.OlderThanUtc = cutoff;
                item.NeedsAdmin = PathUtil.NeedsAdminForPath(root);
                items.Add(item);
                ctx.Claim(root);
            }
        }

        return items;
    }

    public static List<CleanItem> ScanFilesRule(PathRule rule, ScanContext ctx, string? targetOverride = null, string? nameOverride = null)
    {
        var items = new List<CleanItem>();
        foreach (var pattern in SplitTargets(targetOverride ?? rule.Target))
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            var match = GlobExpander.Expand(pattern);
            var files = new List<string>();
            long bytes = 0;
            bool needsAdmin = false;

            foreach (var raw in match.Files)
            {
                string file;
                try { file = PathUtil.Normalize(raw); }
                catch { continue; }
                if (!ctx.IsDriveSelected(file)) continue;
                if (ctx.IsClaimed(file)) continue;

                try
                {
                    var info = new FileInfo(file);
                    if (!info.Exists) continue;
                    long len = info.Length;
                    files.Add(file);
                    bytes += len;
                    if (PathUtil.NeedsAdminForPath(file)) needsAdmin = true;
                }
                catch
                {
                    ctx.SkippedItems++;
                }
            }

            if (files.Count == 0) continue;

            string location;
            var dir = Path.GetDirectoryName(files[0]) ?? "";
            bool sameDir = files.All(f => string.Equals(Path.GetDirectoryName(f), dir, StringComparison.OrdinalIgnoreCase));
            if (files.Count == 1) location = PathUtil.FriendlyPath(files[0]);
            else if (sameDir) location = $"{PathUtil.FriendlyPath(dir)} · {files.Count} files";
            else location = $"{files.Count} files in {match.Directories.Count + 1} locations";

            var item = ctx.NewItem(rule, nameOverride ?? rule.Name, location, ItemKind.Files);
            item.Bytes = bytes;
            item.FileCount = files.Count;
            item.Paths.AddRange(files);
            item.NeedsAdmin = needsAdmin;
            items.Add(item);
        }
        return items;
    }

    private static IEnumerable<string> SplitTargets(string targets) =>
        targets.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
               .Where(t => t.Length > 0 && !t.StartsWith('#'));

    private readonly record struct WalkEntry(long Length, bool IsDirectory, string? FullPath, bool Skip);

    private sealed class WalkTotals
    {
        public long Bytes;
        public int Files;
        public long Skipped;
    }

    private static readonly EnumerationOptions LevelOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint,
        MatchType = MatchType.Simple,
        BufferSize = 16 * 1024
    };

    private static readonly EnumerationOptions SubtreeOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = true,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint,
        MatchType = MatchType.Simple,
        BufferSize = 64 * 1024
    };

    // One recursive enumeration is much faster than opening each subfolder separately on caches
    // with many small folders. Big trees are first split into subtrees, then several workers
    // scan the subtrees with that fast recursive enumerator. Small folders never start workers.
    private static (long Bytes, int FileCount) ScanDirectory(string root, DateTime? cutoff, int maxDepth, ScanContext ctx)
    {
        string scanRoot = Path.TrimEndingDirectorySeparator(root);
        int rootLength = scanRoot.Length;
        bool rootIsDriveRoot = rootLength > 0 && (scanRoot[^1] == Path.DirectorySeparatorChar || scanRoot[^1] == Path.AltDirectorySeparatorChar);
        bool checkClaims = ctx.HasClaimUnder(scanRoot);
        var ct = ctx.CancellationToken;
        var totals = new WalkTotals();
        var children = new List<string>();

        bool KeepChild(string fullPath)
        {
            if (checkClaims && ctx.IsClaimed(fullPath)) return false;
            if (maxDepth > 0)
            {
                int depth = rootIsDriveRoot ? 1 : 0;
                for (int i = rootLength; i < fullPath.Length; i++)
                {
                    if (fullPath[i] == Path.DirectorySeparatorChar || fullPath[i] == Path.AltDirectorySeparatorChar) depth++;
                }
                if (depth > maxDepth) return false;
            }
            return true;
        }

        // Counts the files directly in one folder and appends its usable subfolders.
        void ReadOneLevel(string dir, WalkTotals into, List<string> childDirs)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var entries = new FileSystemEnumerable<WalkEntry>(
                    dir,
                    (ref FileSystemEntry entry) =>
                    {
                        if (entry.IsDirectory) return new WalkEntry(0, true, entry.ToFullPath(), false);
                        if (cutoff.HasValue && entry.LastWriteTimeUtc.UtcDateTime >= cutoff.Value) return new WalkEntry(0, false, null, true);
                        return new WalkEntry(entry.Length, false, null, false);
                    },
                    LevelOptions);

                foreach (var entry in entries)
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry.IsDirectory)
                    {
                        var fullPath = entry.FullPath!;
                        if (KeepChild(fullPath)) childDirs.Add(fullPath);
                        continue;
                    }
                    if (entry.Skip) continue;
                    into.Bytes += entry.Length;
                    into.Files++;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                into.Skipped++;
            }
        }

        // Counts a whole subtree with one recursive enumeration.
        void ScanSubtree(string dir, WalkTotals into)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var entries = new FileSystemEnumerable<WalkEntry>(
                    dir,
                    (ref FileSystemEntry entry) =>
                    {
                        if (entry.IsDirectory) return new WalkEntry(0, true, null, false);
                        if (cutoff.HasValue && entry.LastWriteTimeUtc.UtcDateTime >= cutoff.Value) return new WalkEntry(0, false, null, true);
                        return new WalkEntry(entry.Length, false, null, false);
                    },
                    SubtreeOptions)
                {
                    ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                        !checkClaims && maxDepth <= 0 || KeepChild(entry.ToFullPath())
                };

                foreach (var entry in entries)
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry.IsDirectory || entry.Skip) continue;
                    into.Bytes += entry.Length;
                    into.Files++;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                into.Skipped++;
            }
        }

        int workers = DiskUtil.ScanWorkers(scanRoot);
        const int seedTarget = 256;
        const int maxExpand = 256;
        var queue = new Queue<string>();
        queue.Enqueue(scanRoot);
        int expanded = 0;
        while (queue.Count > 0 && queue.Count < seedTarget && expanded < maxExpand)
        {
            var dir = queue.Dequeue();
            children.Clear();
            ReadOneLevel(dir, totals, children);
            foreach (var child in children) queue.Enqueue(child);
            expanded++;
        }

        if (queue.Count > 0)
        {
            var seeds = new ConcurrentQueue<string>(queue);
            if (seeds.Count == 1 || workers <= 1)
            {
                var local = new WalkTotals();
                while (seeds.TryDequeue(out var seed)) ScanSubtree(seed, local);
                Merge(totals, local);
            }
            else
            {
                var options = new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = ct };
                void RunWorker()
                {
                    var local = new WalkTotals();
                    try
                    {
                        while (!ct.IsCancellationRequested && seeds.TryDequeue(out var seed))
                            ScanSubtree(seed, local);
                    }
                    catch (OperationCanceledException)
                    {
                        // Reported by the cancellation check after the workers stop.
                    }
                    finally
                    {
                        lock (totals) Merge(totals, local);
                    }
                }

                try
                {
                    Parallel.For(0, workers, options, _ => RunWorker());
                }
                catch (AggregateException ex) when (ex.InnerException is OperationCanceledException)
                {
                    throw new OperationCanceledException(ct);
                }
                ct.ThrowIfCancellationRequested();
            }
        }

        if (totals.Skipped > 0) ctx.SkippedItems += totals.Skipped;
        return (totals.Bytes, (int)Math.Min(totals.Files, int.MaxValue));
    }

    private static void Merge(WalkTotals totals, WalkTotals local)
    {
        totals.Bytes += local.Bytes;
        totals.Files += local.Files;
        totals.Skipped += local.Skipped;
    }
}
