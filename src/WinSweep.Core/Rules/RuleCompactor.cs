using System.Text;
using WinSweep.Core.Models;

namespace WinSweep.Core.Rules;

public sealed record CompactStats(int Files, long BytesBefore, long BytesAfter, int RowsBefore, int RowsAfter);

/// <summary>
/// Automatic compaction for the flat rule database. It removes comments, blank lines, duplicate rows and
/// repeated targets, then writes compact LF-only files. Rule order is kept because earlier rules claim folders.
/// </summary>
public static class RuleCompactor
{
    private static readonly HashSet<string> TargetFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        RuleFiles.PathRules, RuleFiles.BrowserRules
    };

    public static CompactStats CompactDirectory(string directory)
    {
        int files = 0, rowsBefore = 0, rowsAfter = 0;
        long bytesBefore = 0, bytesAfter = 0;
        foreach (var name in RuleFiles.All)
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path)) continue;
            files++;
            var original = File.ReadAllText(path);
            var isKeywords = name.Equals(RuleFiles.AiKeywords, StringComparison.OrdinalIgnoreCase);
            bytesBefore += Encoding.UTF8.GetByteCount(original);
            rowsBefore += CountDataRows(original, hasHeader: !isKeywords);
            var compact = isKeywords
                ? CompactKeywords(original, out var keptKeywords)
                : CompactTsv(original, TargetFiles.Contains(name), out keptKeywords);
            rowsAfter += keptKeywords;
            bytesAfter += Encoding.UTF8.GetByteCount(compact);
            if (!string.Equals(original, compact, StringComparison.Ordinal))
                File.WriteAllText(path, compact, new UTF8Encoding(false));
        }
        return new CompactStats(files, bytesBefore, bytesAfter, rowsBefore, rowsAfter);
    }

    public static string CompactTsv(string text, bool dedupeTargets, out int rowCount)
    {
        string? header = null;
        int targetIndex = -1;
        var rows = new List<string>();
        var seenRows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in SplitLines(text))
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.TrimStart().StartsWith('#')) continue;
            var columns = raw.Split('\t');
            if (header == null)
            {
                header = string.Join('\t', columns.Select(c => c.Trim()));
                if (dedupeTargets)
                {
                    var headerColumns = header.Split('\t');
                    targetIndex = Array.FindIndex(headerColumns, c => c.Equals("Target", StringComparison.OrdinalIgnoreCase));
                }
                continue;
            }

            for (int i = 0; i < columns.Length; i++) columns[i] = columns[i].Trim();
            if (dedupeTargets && targetIndex >= 0 && targetIndex < columns.Length)
                columns[targetIndex] = RuleLoader.DedupeTargets(columns[targetIndex]);

            var row = string.Join('\t', columns);
            if (row.Trim().Length > 0 && seenRows.Add(row)) rows.Add(row);
        }

        rowCount = rows.Count;
        var builder = new StringBuilder();
        if (header != null) builder.Append(header).Append('\n');
        foreach (var row in rows) builder.Append(row).Append('\n');
        return builder.ToString();
    }

    private static string CompactKeywords(string text, out int count)
    {
        var keywords = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in SplitLines(text))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var keyword = line.Split('\t')[0].Trim();
            if (keyword.Length > 0 && seen.Add(keyword)) keywords.Add(keyword);
        }
        count = keywords.Count;
        return keywords.Count == 0 ? "" : string.Join('\n', keywords) + "\n";
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line) yield return line;
    }

    private static int CountDataRows(string text, bool hasHeader = true)
    {
        int count = 0;
        bool headerSeen = !hasHeader;
        foreach (var raw in SplitLines(text))
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.TrimStart().StartsWith('#')) continue;
            if (!headerSeen) { headerSeen = true; continue; }
            count++;
        }
        return count;
    }
}
