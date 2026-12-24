using System.Diagnostics;
using WinSweep.Core.Cleaning;
using WinSweep.Core.Scanning;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scheduling;

public sealed class ScheduledCleanResult
{
    public bool Success { get; init; }
    public DateTime StartedLocal { get; init; }
    public TimeSpan Duration { get; init; }
    public int FoundItems { get; init; }
    public int SelectedItems { get; init; }
    public int ItemsCleaned { get; init; }
    public int ItemsFailed { get; init; }
    public long BytesFreed { get; init; }
    public int FilesDeleted { get; init; }
    public bool Canceled { get; init; }
    public string Summary { get; init; } = "";
    public string? Error { get; init; }
}

/// <summary>Runs one scheduled scan and cleanup of the pre-marked items.</summary>
public static class SchedulerRunner
{
    public static ScheduledCleanResult RunOnce(
        string rulesDir,
        string backupsDir,
        IReadOnlyList<string> driveRoots,
        bool isAdmin,
        bool includeRegistry,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        DateTime started = DateTime.Now;
        try
        {
            var scanner = new ScanEngine(rulesDir);
            var report = scanner.Scan(driveRoots, null, ct);
            var selected = SchedulerPolicy.SelectItems(report.Items, isAdmin, includeRegistry);
            if (selected.Count == 0)
            {
                return new ScheduledCleanResult
                {
                    Success = true,
                    StartedLocal = started,
                    Duration = sw.Elapsed,
                    FoundItems = report.TotalItems,
                    SelectedItems = 0,
                    Summary = "Nothing to clean."
                };
            }

            var cleaner = new CleanEngine(backupsDir);
            var result = cleaner.Clean(selected, null, ct, isAdmin);
            int failed = result.ItemsFailed;
            string summary;
            if (result.Canceled)
                summary = $"Cleanup canceled · {ByteFormatter.Format(result.BytesFreed)} freed.";
            else if (failed > 0)
                summary = $"Cleaned {result.ItemsCleaned} of {selected.Count} items · {ByteFormatter.Format(result.BytesFreed)} freed.";
            else
                summary = $"Cleaned {result.ItemsCleaned} {(result.ItemsCleaned == 1 ? "item" : "items")} · {ByteFormatter.Format(result.BytesFreed)} freed.";

            return new ScheduledCleanResult
            {
                Success = true,
                StartedLocal = started,
                Duration = sw.Elapsed,
                FoundItems = report.TotalItems,
                SelectedItems = selected.Count,
                ItemsCleaned = result.ItemsCleaned,
                ItemsFailed = failed,
                BytesFreed = result.BytesFreed,
                FilesDeleted = result.FilesDeleted,
                Canceled = result.Canceled,
                Summary = summary
            };
        }
        catch (OperationCanceledException)
        {
            return new ScheduledCleanResult
            {
                Success = false,
                Canceled = true,
                StartedLocal = started,
                Duration = sw.Elapsed,
                Summary = "Scheduled clean was canceled."
            };
        }
        catch (Exception ex)
        {
            return new ScheduledCleanResult
            {
                Success = false,
                StartedLocal = started,
                Duration = sw.Elapsed,
                Error = ex.Message,
                Summary = "Scheduled clean failed: " + ex.Message
            };
        }
    }
}
