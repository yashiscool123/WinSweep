using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinSweep.Core.Models;
using WinSweep.Core.Scanning;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Cleaning;

public sealed class CleanEngine
{
    private readonly string _backupsDir;

    public CleanEngine(string backupsDir)
    {
        _backupsDir = backupsDir;
    }

    public CleanResult Clean(IReadOnlyList<CleanItem> items, IProgress<CleanProgress>? progress, CancellationToken ct, bool isAdmin)
    {
        var sw = Stopwatch.StartNew();
        var result = new CleanResult
        {
            StartedAt = DateTime.Now,
            SystemDriveFreeBefore = DriveUtil.GetFreeSpace(AppPaths.SystemDriveRoot)
        };

        int total = items.Count;
        if (total == 0)
        {
            result.Duration = sw.Elapsed;
            return result;
        }

        var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        // Step 1: back up every selected registry key before any item is changed.
        var registryItems = items.Where(i => i.Kind is ItemKind.RegistryKey or ItemKind.RegistryValues).ToList();
        RegistryBackupResult? backup = null;
        if (registryItems.Count > 0)
        {
            progress?.Report(new CleanProgress("Backing up Windows Registry keys before cleaning…", 0, total, 0));
            var backupPath = UniquePath(Path.Combine(_backupsDir, $"registry-{timestamp}.reg"));
            backup = RegistryBackup.WriteBackup(registryItems, backupPath);
            result.RegistryBackupPath = backup.FilePath;
            result.RegistryItemsBackedUp = backup.BackedUpItemIds.Count;
            foreach (var error in backup.Errors) AddError(result, error);
        }

        // File and folder items do not touch the registry, so several workers can remove them at once.
        // Registry, driver and DISM items stay on one thread.
        var itemResults = new ItemResult?[items.Count];
        var fileIndexes = new List<int>();
        var otherIndexes = new List<int>();
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Kind is ItemKind.DirectoryContents or ItemKind.Files) fileIndexes.Add(i);
            else otherIndexes.Add(i);
        }

        int completed = 0;
        bool canceled = false;

        void CleanFileItemAt(int index)
        {
            if (ct.IsCancellationRequested || Volatile.Read(ref canceled)) return;
            var item = items[index];
            int slot = Math.Min(Volatile.Read(ref completed), total - 1);
            progress?.Report(new CleanProgress($"Cleaning: {item.Name}", slot, total, 0));

            ItemResult itemResult;
            if (item.NeedsAdmin && !isAdmin)
            {
                itemResult = FailResult(item, "Needs administrator rights. Restart WinSweep as administrator to clean this item.");
            }
            else
            {
                try
                {
                    itemResult = item.Kind == ItemKind.DirectoryContents
                        ? CleanDirectoryItem(item, ct, itemIndex: slot, total: total, progress)
                        : CleanFilesItem(item, ct);
                }
                catch (OperationCanceledException)
                {
                    Volatile.Write(ref canceled, true);
                    itemResult = FailResult(item, "Canceled. Some files or entries from this item may already be removed.");
                }
                catch (Exception ex)
                {
                    itemResult = FailResult(item, ex.Message);
                }
            }

            itemResults[index] = itemResult;
            int done = Interlocked.Increment(ref completed);
            progress?.Report(new CleanProgress($"Finished: {item.Name}", done, total, 0));
        }

        if (fileIndexes.Count > 0 && !ct.IsCancellationRequested)
        {
            var fastIndexes = new List<int>();
            var hardDiskIndexes = new List<int>();
            foreach (var index in fileIndexes)
            {
                bool onHardDisk = items[index].Paths.Any(DiskUtil.IsHardDisk);
                if (onHardDisk) hardDiskIndexes.Add(index);
                else fastIndexes.Add(index);
            }

            if (fastIndexes.Count > 0)
            {
                var options = new ParallelOptions
                {
                    MaxDegreeOfParallelism = DiskUtil.WorkersForKind(DiskKind.SolidState, Environment.ProcessorCount),
                    CancellationToken = CancellationToken.None
                };
                Parallel.ForEach(fastIndexes, options, CleanFileItemAt);
            }

            // Delete items on spinning disks one at a time to avoid disk head movement.
            foreach (var index in hardDiskIndexes)
            {
                if (ct.IsCancellationRequested || Volatile.Read(ref canceled)) break;
                CleanFileItemAt(index);
            }
        }

        foreach (var i in otherIndexes)
        {
            var item = items[i];
            if (ct.IsCancellationRequested || Volatile.Read(ref canceled))
            {
                result.Canceled = true;
                break;
            }

            progress?.Report(new CleanProgress(
                item.Kind == ItemKind.Dism ? "Running Windows component cleanup (DISM)…" : $"Cleaning: {item.Name}",
                i, total, 0));

            ItemResult itemResult;
            if (item.NeedsAdmin && !isAdmin)
            {
                itemResult = FailResult(item, "Needs administrator rights. Restart WinSweep as administrator to clean this item.");
            }
            else
            {
                try
                {
                    itemResult = item.Kind switch
                    {
                        ItemKind.RegistryKey => CleanRegistryKey(item, backup, result),
                        ItemKind.RegistryValues => CleanRegistryValues(item, backup, result),
                        ItemKind.DriverPackage => CleanDriver(item, ct),
                        ItemKind.Dism => CleanDism(item, ct, i, total, progress),
                        _ => FailResult(item, "Unsupported item type.")
                    };
                }
                catch (OperationCanceledException)
                {
                    result.Canceled = true;
                    itemResult = FailResult(item, "Canceled. Some files or entries from this item may already be removed.");
                }
                catch (Exception ex)
                {
                    itemResult = FailResult(item, ex.Message);
                }
            }

            itemResults[i] = itemResult;
            progress?.Report(new CleanProgress($"Finished: {item.Name}", i + 1, total, 0));
            if (result.Canceled) break;
        }

        if (ct.IsCancellationRequested || Volatile.Read(ref canceled)) result.Canceled = true;

        for (int i = 0; i < items.Count; i++)
        {
            var itemResult = itemResults[i];
            if (itemResult == null) continue;
            var item = items[i];

            result.ItemResults.Add(itemResult);
            result.BytesFreed += itemResult.BytesFreed;
            result.FilesDeleted += itemResult.FilesDeleted;
            result.FilesSkipped += itemResult.FilesSkipped;

            switch (itemResult.Outcome)
            {
                case ItemOutcome.Cleaned: result.ItemsCleaned++; break;
                case ItemOutcome.Partial: result.ItemsPartial++; break;
                case ItemOutcome.Failed:
                case ItemOutcome.NotBackedUp: result.ItemsFailed++; break;
                default: result.ItemsSkipped++; break;
            }

            if (itemResult.Outcome is ItemOutcome.Partial or ItemOutcome.Failed or ItemOutcome.NotBackedUp)
                AddError(result, $"{item.Name}: {itemResult.Message}");
        }

        result.Duration = sw.Elapsed;
        result.SystemDriveFreeAfter = DriveUtil.GetFreeSpace(AppPaths.SystemDriveRoot);
        WriteManifest(result, timestamp);
        progress?.Report(new CleanProgress(result.Canceled ? "Cleanup canceled" : "Cleanup complete", total, total, 100));
        return result;
    }

    private ItemResult CleanDirectoryItem(CleanItem item, CancellationToken ct, int itemIndex, int total, IProgress<CleanProgress>? progress)
    {
        var tracker = new DeleteTracker();
        if (item.Paths.Count == 0)
            return FailResult(item, "No target folder was recorded for this item.");

        var throttle = Stopwatch.StartNew();
        Action onDelete = () =>
        {
            if (!throttle.IsRunning || throttle.ElapsedMilliseconds < 350) return;
            throttle.Restart();
            progress?.Report(new CleanProgress(
                $"Cleaning: {item.Name} · {tracker.Deleted.ToString("N0", CultureInfo.InvariantCulture)} files removed",
                itemIndex, total, 50));
        };

        foreach (var rawRoot in item.Paths)
        {
            ct.ThrowIfCancellationRequested();
            string root;
            try { root = PathUtil.Normalize(rawRoot); }
            catch (Exception ex)
            {
                tracker.Fail(ex.Message);
                continue;
            }

            if (!Directory.Exists(root)) continue;
            if (PathUtil.IsProtectedRoot(root))
            {
                tracker.Fail("Refused a protected folder: " + root);
                continue;
            }
            if (PathUtil.IsReparsePoint(root))
            {
                tracker.Fail("Refused a linked folder: " + root);
                continue;
            }

            DeleteDirectoryTree(root, item.OlderThanUtc, item.DeleteRoot, tracker, ct, onDelete);
        }

        return FinishFileResult(item, tracker);
    }

    private ItemResult CleanFilesItem(CleanItem item, CancellationToken ct)
    {
        var tracker = new DeleteTracker();
        foreach (var raw in item.Paths)
        {
            ct.ThrowIfCancellationRequested();
            string file;
            try { file = PathUtil.Normalize(raw); }
            catch (Exception ex) { tracker.Fail(ex.Message); continue; }
            if (!File.Exists(file)) continue;
            if (PathUtil.IsProtectedRoot(file))
            {
                tracker.Fail("Refused a protected path: " + file);
                continue;
            }

            try
            {
                var attrs = File.GetAttributes(file);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                {
                    tracker.Failed++;
                    continue;
                }
                long length = new FileInfo(file).Length;
                if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(file, attrs & ~FileAttributes.ReadOnly);
                File.Delete(file);
                if (File.Exists(file))
                {
                    tracker.Failed++;
                    continue;
                }
                tracker.Bytes += length;
                tracker.Deleted++;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                // Already gone.
            }
            catch (Exception ex)
            {
                tracker.Fail($"Could not remove {PathUtil.FriendlyPath(file)}: {ex.Message}");
            }
        }
        return FinishFileResult(item, tracker);
    }

    private static void DeleteDirectoryTree(string root, DateTime? cutoff, bool deleteRoot, DeleteTracker tracker, CancellationToken ct, Action onDelete)
    {
        var dirs = new List<string>();
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            dirs.Add(dir);

            List<string> files;
            try { files = Directory.EnumerateFiles(dir).ToList(); }
            catch (Exception ex)
            {
                tracker.Fail($"Could not read {PathUtil.FriendlyPath(dir)}: {ex.Message}");
                continue;
            }

            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var attrs = File.GetAttributes(file);
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                    {
                        tracker.Failed++;
                        continue;
                    }
                    if (cutoff.HasValue)
                    {
                        var lastWrite = File.GetLastWriteTimeUtc(file);
                        if (lastWrite >= cutoff.Value) continue; // Newer than the rule's age limit.
                    }
                    long length = new FileInfo(file).Length;
                    if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(file, attrs & ~FileAttributes.ReadOnly);
                    File.Delete(file);
                    if (File.Exists(file))
                    {
                        tracker.Failed++;
                        continue;
                    }
                    tracker.Bytes += length;
                    tracker.Deleted++;
                    onDelete();
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    // File vanished between listing and deletion.
                }
                catch (Exception ex)
                {
                    tracker.Fail($"Could not remove {PathUtil.FriendlyPath(file)}: {ex.Message}");
                }
            }

            List<string> subDirs;
            try { subDirs = Directory.EnumerateDirectories(dir).ToList(); }
            catch { continue; }

            foreach (var sub in subDirs)
            {
                try
                {
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
                    {
                        tracker.Failed++;
                        continue;
                    }
                    stack.Push(sub);
                }
                catch
                {
                    tracker.Failed++;
                }
            }
        }

        // Remove empty subfolders from the bottom up. Never delete the root unless the rule asks for it.
        for (int i = dirs.Count - 1; i >= 0; i--)
        {
            var dir = dirs[i];
            if (!deleteRoot && i == 0) continue;
            try
            {
                if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir, recursive: false);
            }
            catch (Exception ex)
            {
                if (i == 0 && deleteRoot)
                    tracker.Fail($"Could not remove folder {PathUtil.FriendlyPath(dir)}: {ex.Message}");
            }
        }

        if (deleteRoot && Directory.Exists(root))
            tracker.Fail($"Folder still has files or protected entries and was left in place: {PathUtil.FriendlyPath(root)}");
    }

    private static ItemResult FinishFileResult(CleanItem item, DeleteTracker tracker)
    {
        var ir = new ItemResult
        {
            ItemId = item.Id,
            Name = item.Name,
            Kind = item.Kind.ToString(),
            BytesFreed = tracker.Bytes,
            FilesDeleted = tracker.Deleted,
            FilesSkipped = tracker.Failed
        };

        if (tracker.Failed == 0)
        {
            if (tracker.Deleted == 0)
            {
                ir.Outcome = ItemOutcome.Skipped;
                ir.Message = "Already removed or empty.";
            }
            else
            {
                ir.Outcome = ItemOutcome.Cleaned;
            }
            return ir;
        }

        ir.Outcome = tracker.Deleted > 0 ? ItemOutcome.Partial : ItemOutcome.Failed;
        var reason = tracker.LastError.Length > 0 ? " " + tracker.LastError : "";
        ir.Message = tracker.Deleted > 0
            ? $"{tracker.Deleted.ToString("N0", CultureInfo.InvariantCulture)} removed; {tracker.Failed.ToString("N0", CultureInfo.InvariantCulture)} went wrong (in use, locked or protected).{reason}"
            : $"Nothing was removed. {tracker.Failed.ToString("N0", CultureInfo.InvariantCulture)} entries failed (in use, locked or protected).{reason}";
        return ir;
    }

    private static ItemResult CleanRegistryKey(CleanItem item, RegistryBackupResult? backup, CleanResult result)
    {
        if (!RegistryPathParser.TryParse(item.RegistryPath, out var hive, out var hiveLabel, out var subKey))
            return FailResult(item, "Unsupported registry path.");

        try
        {
            using var baseKey = RegistryPathParser.OpenBase(hive);
            bool exists;
            using (var existing = baseKey.OpenSubKey(subKey, writable: false))
                exists = existing != null;
            if (!exists)
                return new ItemResult { ItemId = item.Id, Name = item.Name, Kind = item.Kind.ToString(), Outcome = ItemOutcome.Skipped, Message = "Key was already removed." };

            if (backup == null || !backup.BackedUpItemIds.Contains(item.Id))
            {
                return new ItemResult
                {
                    ItemId = item.Id, Name = item.Name, Kind = item.Kind.ToString(), Outcome = ItemOutcome.NotBackedUp,
                    Message = "The registry backup did not include this key, so it was not changed."
                };
            }

            int lastSlash = subKey.LastIndexOf('\\');
            if (lastSlash > 0)
            {
                using var parent = baseKey.OpenSubKey(subKey[..lastSlash], writable: true);
                if (parent == null) return FailResult(item, "The parent registry key could not be opened.");
                parent.DeleteSubKeyTree(subKey[(lastSlash + 1)..], throwOnMissingSubKey: false);
            }
            else
            {
                baseKey.DeleteSubKeyTree(subKey, throwOnMissingSubKey: false);
            }

            using var check = baseKey.OpenSubKey(subKey, writable: false);
            if (check != null) return FailResult(item, "The registry key still exists after removal.");

            result.RegistryKeysRemoved++;
            return new ItemResult { ItemId = item.Id, Name = item.Name, Kind = item.Kind.ToString(), Outcome = ItemOutcome.Cleaned };
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return FailResult(item, $"Could not remove {hiveLabel}\\{subKey}: {ex.Message}");
        }
    }

    private static ItemResult CleanRegistryValues(CleanItem item, RegistryBackupResult? backup, CleanResult result)
    {
        if (!RegistryPathParser.TryParse(item.RegistryPath, out var hive, out _, out var subKey))
            return FailResult(item, "Unsupported registry path.");

        int removed = 0;
        try
        {
            using var baseKey = RegistryPathParser.OpenBase(hive);
            bool exists;
            using (var existing = baseKey.OpenSubKey(subKey, writable: false))
                exists = existing != null;
            if (!exists)
                return new ItemResult { ItemId = item.Id, Name = item.Name, Kind = item.Kind.ToString(), Outcome = ItemOutcome.Skipped, Message = "Key was already removed." };

            if (backup == null || !backup.BackedUpItemIds.Contains(item.Id))
            {
                return new ItemResult
                {
                    ItemId = item.Id, Name = item.Name, Kind = item.Kind.ToString(), Outcome = ItemOutcome.NotBackedUp,
                    Message = "The registry backup did not include this key, so its values were not changed."
                };
            }

            using var key = baseKey.OpenSubKey(subKey, writable: true);
            if (key == null) return FailResult(item, "The registry key could not be opened for writing.");

            var current = key.GetValueNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var wanted = item.ValueNames ?? current.ToList();
            foreach (var name in wanted)
            {
                if (!current.Contains(name)) continue;
                key.DeleteValue(name, throwOnMissingValue: false);
                removed++;
            }

            result.RegistryValuesRemoved += removed;
            if (removed == 0)
                return new ItemResult { ItemId = item.Id, Name = item.Name, Kind = item.Kind.ToString(), Outcome = ItemOutcome.Skipped, Message = "Values were already removed." };

            return new ItemResult { ItemId = item.Id, Name = item.Name, Kind = item.Kind.ToString(), Outcome = ItemOutcome.Cleaned };
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            result.RegistryValuesRemoved += removed;
            var ir = FailResult(item, $"Could not remove registry values: {ex.Message}");
            if (removed > 0)
            {
                ir.Outcome = ItemOutcome.Partial;
                ir.Message = $"{removed} values were removed before an error: {ex.Message}";
            }
            return ir;
        }
    }

    private static ItemResult CleanDriver(CleanItem item, CancellationToken ct)
    {
        if (!Regex.IsMatch(item.DriverPublishedName, @"^oem\d+\.inf$", RegexOptions.IgnoreCase) || string.IsNullOrWhiteSpace(item.DriverOriginalName))
            return FailResult(item, "The driver package name is not valid.");

        var pnputil = Path.Combine(AppPaths.WindowsDir, "System32", "pnputil.exe");
        // Never pass /force or /uninstall: if a device uses the package, pnputil refuses and the package stays.
        var run = ProcessRunner.Run(pnputil, $"/delete-driver {item.DriverPublishedName}", 120_000, ct);
        if (run.Canceled) throw new OperationCanceledException(ct);

        if (run.ExitCode == 0)
        {
            return new ItemResult
            {
                ItemId = item.Id,
                Name = item.Name,
                Kind = item.Kind.ToString(),
                Outcome = ItemOutcome.Cleaned,
                BytesFreed = item.SizeUnknown ? 0 : item.Bytes,
                FilesDeleted = item.SizeUnknown ? 0 : item.FileCount,
                Message = "Driver package removed from the driver store."
            };
        }

        var reason = LastMeaningfulLine(run.CombinedOutput);
        return FailResult(item, $"pnputil did not remove this package. It may still be in use, and nothing was forced. {reason}");
    }

    private static ItemResult CleanDism(CleanItem item, CancellationToken ct, int itemIndex, int total, IProgress<CleanProgress>? progress)
    {
        var dism = Path.Combine(AppPaths.WindowsDir, "System32", "dism.exe");
        if (!File.Exists(dism))
            return FailResult(item, "The DISM tool was not found.");

        string? lastLine = null;
        var run = ProcessRunner.Run(dism, item.DismArguments, 2_700_000, ct, line =>
        {
            var clean = CleanDismLine(line);
            if (clean.Length == 0) return;
            lastLine = clean;
            var shortLine = clean.Length > 100 ? clean[..100] + "…" : clean;
            progress?.Report(new CleanProgress("DISM: " + shortLine, itemIndex, total, 50));
        });
        if (run.Canceled) throw new OperationCanceledException(ct);

        if (run.ExitCode == 0)
        {
            return new ItemResult
            {
                ItemId = item.Id,
                Name = item.Name,
                Kind = item.Kind.ToString(),
                Outcome = ItemOutcome.Cleaned,
                Message = lastLine ?? "DISM component cleanup completed."
            };
        }

        if (run.TimedOut)
            return FailResult(item, "DISM did not finish within 45 minutes and was stopped.");

        var reason = lastLine ?? LastMeaningfulLine(run.CombinedOutput);
        return FailResult(item, $"DISM failed (exit code {run.ExitCode}). {reason}");
    }

    private static string CleanDismLine(string line)
    {
        var t = line.Trim();
        if (t.Length == 0) return "";
        // Skip progress bars such as [==========    25.0%    ].
        if (t.StartsWith('[') && t.EndsWith(']') && t.Contains('%')) return "";
        return t;
    }

    private static string LastMeaningfulLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "No details were returned.";
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var line = lines.LastOrDefault(l => !(l.StartsWith('[') && l.Contains('%'))) ?? lines.LastOrDefault() ?? "";
        return line.Length > 240 ? line[..240] + "…" : line;
    }

    private static ItemResult FailResult(CleanItem item, string message) => new()
    {
        ItemId = item.Id,
        Name = item.Name,
        Kind = item.Kind.ToString(),
        Outcome = ItemOutcome.Failed,
        Message = message
    };

    private void WriteManifest(CleanResult result, string timestamp)
    {
        try
        {
            Directory.CreateDirectory(_backupsDir);
            var manifest = new CleanManifest
            {
                StartedAt = result.StartedAt,
                FinishedAt = DateTime.Now,
                RegistryBackup = result.RegistryBackupPath,
                BytesFreed = result.BytesFreed,
                FilesDeleted = result.FilesDeleted,
                FilesSkipped = result.FilesSkipped,
                RegistryKeysRemoved = result.RegistryKeysRemoved,
                RegistryValuesRemoved = result.RegistryValuesRemoved,
                Canceled = result.Canceled,
                Items = result.ItemResults,
                Errors = result.Errors
            };
            var path = UniquePath(Path.Combine(_backupsDir, $"cleanup-{timestamp}.json"));
            var json = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
            var temp = path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temp, path, overwrite: true);
            result.ManifestPath = path;
        }
        catch (Exception ex)
        {
            AddError(result, "The cleanup log could not be written: " + ex.Message);
        }
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path) ?? "";
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (int i = 2; i < 1000; i++)
        {
            var candidate = Path.Combine(dir, $"{stem}-{i}{ext}");
            if (!File.Exists(candidate)) return candidate;
        }
        return Path.Combine(dir, $"{stem}-{Guid.NewGuid():N}{ext}");
    }

    private static void AddError(CleanResult result, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        if (result.Errors.Count >= 40) return;
        if (!result.Errors.Contains(message, StringComparer.OrdinalIgnoreCase)) result.Errors.Add(message);
    }

    private sealed class DeleteTracker
    {
        public long Bytes;
        public int Deleted;
        public int Failed;
        public string LastError = "";

        public void Fail(string message)
        {
            Failed++;
            if (LastError.Length == 0) LastError = message;
        }
    }
}
