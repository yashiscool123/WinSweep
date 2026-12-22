using System.IO.Enumeration;

namespace WinSweep.Core.Scanning;

/// <summary>Counts bytes and files in one folder tree with a single recursive enumeration.</summary>
internal static class TreeMeasure
{
    private readonly record struct Entry(long Length, bool IsDirectory);

    private static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = true,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint,
        MatchType = MatchType.Simple,
        BufferSize = 64 * 1024
    };

    private static Entry Transform(ref FileSystemEntry entry) =>
        entry.IsDirectory ? new Entry(0, true) : new Entry(entry.Length, false);

    private static bool RecurseNonSystem(ref FileSystemEntry entry) =>
        (entry.Attributes & FileAttributes.System) == 0;

    public static (long Bytes, int Files, long Skipped) Measure(string root, bool skipSystemDirectories, CancellationToken ct)
    {
        long bytes = 0;
        int files = 0;
        try
        {
            var searchRoot = Path.TrimEndingDirectorySeparator(root);
            if (searchRoot.Length == 0) return (0, 0, 0);
            var entries = new FileSystemEnumerable<Entry>(searchRoot, Transform, Options);
            if (skipSystemDirectories) entries.ShouldRecursePredicate = RecurseNonSystem;

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();
                if (entry.IsDirectory) continue;
                bytes += entry.Length;
                files++;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return (bytes, (int)Math.Min(files, int.MaxValue), 1);
        }
        return (bytes, (int)Math.Min(files, int.MaxValue), 0);
    }
}
