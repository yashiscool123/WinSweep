using WinSweep.Core.Utilities;

namespace WinSweep.Core.Rules;

public sealed class GlobMatch
{
    public List<string> Directories { get; } = new();
    public List<string> Files { get; } = new();
}

/// <summary>Expands environment variables and single-star wildcards in one path.</summary>
public static class GlobExpander
{
    public static GlobMatch Expand(string pattern)
    {
        var result = new GlobMatch();
        if (string.IsNullOrWhiteSpace(pattern)) return result;

        string expanded;
        try
        {
            expanded = Environment.ExpandEnvironmentVariables(pattern.Trim());
        }
        catch
        {
            return result;
        }

        // An unresolved %VAR% means this location does not exist for the current user.
        if (expanded.Contains('%')) return result;
        expanded = expanded.Replace('/', '\\');

        string? root;
        try { root = Path.GetPathRoot(expanded); }
        catch { return result; }
        if (string.IsNullOrEmpty(root)) return result;

        var remainder = expanded[root.Length..].Trim('\\');
        if (remainder.Length == 0)
        {
            if (Directory.Exists(root)) result.Directories.Add(PathUtil.Normalize(root));
            return result;
        }

        var segments = remainder.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return result;

        var current = new List<string> { root };
        for (int i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            bool isLast = i == segments.Length - 1;
            var nextDirs = new List<string>();

            foreach (var dir in current)
            {
                if (Wildcard.IsMatch(segment))
                {
                    IEnumerable<string> entries;
                    try { entries = Directory.EnumerateFileSystemEntries(dir, segment); }
                    catch { continue; }
                    try
                    {
                        foreach (var entry in entries)
                        {
                            FileAttributes attrs;
                            try { attrs = File.GetAttributes(entry); }
                            catch { continue; }

                            if ((attrs & FileAttributes.Directory) != 0)
                            {
                                if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                                if (isLast) result.Directories.Add(PathUtil.Normalize(entry));
                                else nextDirs.Add(entry);
                            }
                            else if (isLast)
                            {
                                result.Files.Add(PathUtil.Normalize(entry));
                            }
                        }
                    }
                    catch
                    {
                        // Enumeration can fail halfway through an unreadable directory.
                    }
                }
                else
                {
                    var candidate = Path.Combine(dir, segment);
                    if (isLast)
                    {
                        if (Directory.Exists(candidate)) result.Directories.Add(PathUtil.Normalize(candidate));
                        else if (File.Exists(candidate)) result.Files.Add(PathUtil.Normalize(candidate));
                    }
                    else
                    {
                        try
                        {
                            var attrs = File.GetAttributes(candidate);
                            if ((attrs & FileAttributes.Directory) != 0 && (attrs & FileAttributes.ReparsePoint) == 0)
                                nextDirs.Add(candidate);
                        }
                        catch { }
                    }
                }
            }

            current = nextDirs;
            if (current.Count == 0) break;
        }

        result.Directories.Sort(StringComparer.OrdinalIgnoreCase);
        result.Files.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    public static bool IsUnderOrEqual(string path, string parent)
    {
        var p = PathUtil.Normalize(path);
        var parentNorm = PathUtil.Normalize(parent);
        if (p.Equals(parentNorm, StringComparison.OrdinalIgnoreCase)) return true;
        return p.Length > parentNorm.Length &&
               p.StartsWith(parentNorm, StringComparison.OrdinalIgnoreCase) &&
               p[parentNorm.Length] == '\\';
    }
}

internal static class Wildcard
{
    public static bool IsMatch(string segment) => segment.Contains('*') || segment.Contains('?');

    /// <summary>Simple DOS-style wildcard match where * matches any run of characters.</summary>
    public static bool IsMatch(string text, string pattern)
    {
        int t = 0, p = 0, star = -1, match = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length && (pattern[p] == '?' || char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(text[t])))
            {
                p++; t++;
            }
            else if (p < pattern.Length && pattern[p] == '*')
            {
                star = p++; match = t;
            }
            else if (star >= 0)
            {
                p = star + 1; t = ++match;
            }
            else return false;
        }
        while (p < pattern.Length && pattern[p] == '*') p++;
        return p == pattern.Length;
    }
}
