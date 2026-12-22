using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace WinSweep.App;

/// <summary>Returns unused memory to Windows on a background thread after a burst of work settles.</summary>
internal static class MemoryTrim
{
    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr process);

    private const int DelayMs = 1200;
    private static readonly System.Threading.Timer Debounce = new(_ => Trim(), null, Timeout.Infinite, Timeout.Infinite);
    private static int _running;

    /// <summary>Restarts a short delay, then collects unused memory and empties the working set off the UI thread.</summary>
    public static void ScheduleAfterIdle()
    {
        try { Debounce.Change(DelayMs, Timeout.Infinite); } catch { }
    }

    private static void Trim()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            // Aggressive mode decommits the pages that a scan or cleanup left behind; Forced mode keeps them.
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            using var process = Process.GetCurrentProcess();
            EmptyWorkingSet(process.Handle);
        }
        catch
        {
            // Memory trimming is best effort.
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }
}
