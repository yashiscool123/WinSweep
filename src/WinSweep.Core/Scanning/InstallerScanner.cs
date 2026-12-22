using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinSweep.Core.Models;
using WinSweep.Core.Rules;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

public sealed class InstalledApp
{
    public string DisplayName { get; set; } = "";
    public string DisplayVersion { get; set; } = "";
    public Version Version { get; set; } = new(0, 0, 0, 0);
    public string Normalized { get; set; } = "";
    public List<string> Tokens { get; set; } = new();
}

public sealed record NormalizedAlias(List<string> KeyTokens, List<string> TargetTokens);

public sealed class ParsedInstaller
{
    public bool Success { get; set; }
    public Version Version { get; set; } = new(0, 0, 0, 0);
    public string Prefix { get; set; } = "";
    public string NormalizedBase { get; set; } = "";
    public List<string> BaseTokens { get; set; } = new();
}

/// <summary>Normalizes product names and matches installer file names to installed software.</summary>
public static partial class InstallerMatcher
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "setup", "installer", "install", "installation", "web", "online", "offline", "full", "standalone",
        "stub", "latest", "final", "release", "stable", "beta", "alpha", "preview", "candidate", "portable",
        "silent", "win", "windows", "win32", "win64", "x86", "x64", "x32", "amd64", "arm64", "arm",
        "32bit", "64bit", "bit", "bits", "en", "us", "enus", "english", "multilingual", "multi", "language",
        "package", "app", "application", "client", "desktop", "edition", "community", "professional", "pro",
        "free", "trial", "version", "ver", "update", "updater", "for", "the", "by", "of", "and", "user",
        "machine", "windowsinstaller"
    };

    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:v(?:er(?:sion)?)?[\s._-]?)?(?<ver>\d+(?:\.\d+){1,3})(?![\d])", RegexOptions.IgnoreCase)]
    private static partial Regex FileVersionRegex();

    public static ParsedInstaller ParseInstallerName(string fileName)
    {
        var result = new ParsedInstaller();
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var matches = FileVersionRegex().Matches(stem);
        if (matches.Count == 0) return result;

        // Prefer the last version-like token; it is normally the product version.
        for (int i = matches.Count - 1; i >= 0; i--)
        {
            var m = matches[i];
            var version = VersionUtil.TryParseVersion(m.Groups["ver"].Value);
            if (version == null) continue;
            var prefix = stem[..m.Index];
            var tokens = NormalizeTokens(prefix);
            if (tokens.Count == 0 || string.Join("", tokens).Length < 2) continue;

            result.Success = true;
            result.Version = version;
            result.Prefix = prefix;
            result.BaseTokens = tokens;
            result.NormalizedBase = string.Join(" ", tokens);
            return result;
        }
        return result;
    }

    public static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        void FlushChunk()
        {
            if (current.Length == 0) return;
            var chunk = current.ToString();
            current.Clear();
            int start = 0;
            for (int i = 1; i < chunk.Length; i++)
            {
                bool boundary = char.IsUpper(chunk[i]) &&
                    (char.IsLower(chunk[i - 1]) ||
                     (char.IsUpper(chunk[i - 1]) && i + 1 < chunk.Length && char.IsLower(chunk[i + 1])));
                if (boundary)
                {
                    tokens.Add(chunk[start..i].ToLowerInvariant());
                    start = i;
                }
            }
            tokens.Add(chunk[start..].ToLowerInvariant());
        }

        foreach (var ch in text ?? "")
        {
            if (char.IsLetterOrDigit(ch)) current.Append(ch);
            else FlushChunk();
        }
        FlushChunk();
        return tokens;
    }

    public static List<string> NormalizeTokens(string text)
    {
        var result = new List<string>();
        foreach (var token in Tokenize(text))
        {
            if (token.Length <= 1) continue;
            if (token.All(char.IsDigit)) continue;
            if (StopWords.Contains(token)) continue;
            result.Add(token);
        }
        return result;
    }

    public static NormalizedAlias? NormalizeAlias(InstallerAlias alias)
    {
        var key = NormalizeTokens(alias.FileAlias);
        var target = NormalizeTokens(alias.InstalledName);
        if (key.Count == 0 || target.Count == 0) return null;
        return new NormalizedAlias(key, target);
    }

    public static InstalledApp? FindMatch(ParsedInstaller parsed, IReadOnlyList<InstalledApp> apps, IReadOnlyList<NormalizedAlias> aliases)
    {
        if (!parsed.Success || parsed.BaseTokens.Count == 0) return null;

        var scored = new List<(InstalledApp App, double Score, int Extra)>();
        foreach (var app in apps)
        {
            double best = -1;
            int bestExtra = 0;

            if (app.Tokens.SequenceEqual(parsed.BaseTokens))
            {
                best = 1.0;
                bestExtra = 0;
            }
            else if (IsSubsequence(app.Tokens, parsed.BaseTokens))
            {
                best = 0.90;
                bestExtra = app.Tokens.Count - parsed.BaseTokens.Count;
            }

            foreach (var alias in aliases)
            {
                if (!IsPrefix(parsed.BaseTokens, alias.KeyTokens)) continue;
                if (!IsSubsequence(app.Tokens, alias.TargetTokens)) continue;
                double score = 0.96;
                int extra = app.Tokens.Count - alias.TargetTokens.Count;
                if (score > best || (score == best && extra < bestExtra))
                {
                    best = score;
                    bestExtra = extra;
                }
            }

            if (best > 0) scored.Add((app, best, bestExtra));
        }

        if (scored.Count == 0) return null;
        var ordered = scored.OrderByDescending(s => s.Score).ThenBy(s => s.Extra).ToList();
        var top = ordered[0];
        if (ordered.Count > 1 && ordered[1].Score == top.Score && ordered[1].Extra == top.Extra &&
            !ordered[1].App.Normalized.Equals(top.App.Normalized, StringComparison.OrdinalIgnoreCase))
        {
            // Two different installed apps match equally well; do not guess.
            return null;
        }
        return top.App;
    }

    private static bool IsPrefix(List<string> tokens, List<string> prefix)
    {
        if (prefix.Count == 0 || tokens.Count < prefix.Count) return false;
        for (int i = 0; i < prefix.Count; i++)
            if (!tokens[i].Equals(prefix[i], StringComparison.Ordinal)) return false;
        return true;
    }

    private static bool IsSubsequence(List<string> haystack, List<string> needle)
    {
        if (needle.Count == 0 || needle.Count > haystack.Count) return false;
        for (int start = 0; start <= haystack.Count - needle.Count; start++)
        {
            bool ok = true;
            for (int j = 0; j < needle.Count; j++)
            {
                if (!haystack[start + j].Equals(needle[j], StringComparison.Ordinal)) { ok = false; break; }
            }
            if (ok) return true;
        }
        return false;
    }
}

public static class InstallerScanner
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle"
    };

    private static readonly HashSet<string> SkipDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".git", ".svn", "AppData", "Windows", "Program Files", "Program Files (x86)",
        "$RECYCLE.BIN", "System Volume Information", "ProgramData"
    };

    private static readonly string[] UninstallRoots =
    {
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKCU\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    };

    public static List<CleanItem> Scan(PathRule rule, ScanContext ctx, IReadOnlyList<string> extraRoots)
    {
        var items = new List<CleanItem>();
        var apps = ReadInstalledApps(ctx);
        if (apps.Count == 0) return items;
        var aliases = ctx.Rules.Aliases.Select(InstallerMatcher.NormalizeAlias).Where(a => a != null).Cast<NormalizedAlias>().ToList();

        var roots = new List<string>();
        foreach (var pattern in rule.Target.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = GlobExpander.Expand(pattern);
            roots.AddRange(match.Directories);
        }
        foreach (var extra in extraRoots)
        {
            try { if (Directory.Exists(extra)) roots.Add(PathUtil.Normalize(extra)); }
            catch { }
        }

        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int maxDepth = rule.MaxDepth > 0 ? rule.MaxDepth : 3;

        foreach (var rawRoot in roots)
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            string root;
            try { root = PathUtil.Normalize(rawRoot); }
            catch { continue; }
            if (!seenRoots.Add(root)) continue;
            if (!ctx.IsDriveSelected(root) || !Directory.Exists(root)) continue;
            if (PathUtil.IsReparsePoint(root)) continue;

            var stack = new Stack<(string Dir, int Depth)>();
            stack.Push((root, 0));
            while (stack.Count > 0)
            {
                ctx.CancellationToken.ThrowIfCancellationRequested();
                var (dir, depth) = stack.Pop();

                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir); }
                catch { continue; }

                foreach (var file in files)
                {
                    ctx.CancellationToken.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(file);
                    var ext = Path.GetExtension(name);
                    if (!Extensions.Contains(ext)) continue;
                    if (name.Contains("unins", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!seenFiles.Add(file)) continue;

                    long length;
                    try
                    {
                        var info = new FileInfo(file);
                        if (!info.Exists || info.Length < 64 * 1024) continue;
                        length = info.Length;
                    }
                    catch { continue; }

                    var parsed = InstallerMatcher.ParseInstallerName(name);
                    if (!parsed.Success) continue;
                    var match = InstallerMatcher.FindMatch(parsed, apps, aliases);
                    if (match == null) continue;
                    if (VersionUtil.Compare(parsed.Version, match.Version) >= 0) continue;

                    var item = ctx.NewItem(
                        rule,
                        name,
                        $"{match.DisplayName} {match.DisplayVersion} installed · {PathUtil.FriendlyPath(file)}",
                        ItemKind.Files,
                        $"Older than the installed version of {match.DisplayName} ({match.DisplayVersion}). The latest version is already installed, so this installer is out of date.");
                    item.Bytes = length;
                    item.FileCount = 1;
                    item.Paths.Add(PathUtil.Normalize(file));
                    item.NeedsAdmin = false;
                    items.Add(item);
                }

                if (depth >= maxDepth) continue;
                IEnumerable<string> subDirs;
                try { subDirs = Directory.EnumerateDirectories(dir); }
                catch { continue; }
                foreach (var sub in subDirs)
                {
                    try
                    {
                        var attrs = File.GetAttributes(sub);
                        if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue;
                        if (SkipDirNames.Contains(Path.GetFileName(sub))) continue;
                        stack.Push((sub, depth + 1));
                    }
                    catch { }
                }
            }
        }

        return items;
    }

    public static List<InstalledApp> ReadInstalledApps(ScanContext? ctx = null)
    {
        var byName = new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);

        foreach (var rootPath in UninstallRoots)
        {
            ctx?.CancellationToken.ThrowIfCancellationRequested();
            if (!RegistryPathParser.TryParse(rootPath, out var hive, out _, out var rootSubKey)) continue;
            try
            {
                using var baseKey = RegistryPathParser.OpenBase(hive);
                using var root = baseKey.OpenSubKey(rootSubKey, writable: false);
                if (root == null) continue;
                foreach (var subName in root.GetSubKeyNames())
                {
                    ctx?.CancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        using var entry = root.OpenSubKey(subName, writable: false);
                        if (entry == null) continue;
                        if (IsTruthy(entry.GetValue("SystemComponent")) || IsTruthy(entry.GetValue("WindowsInstaller"))) continue;
                        if (!string.IsNullOrWhiteSpace(entry.GetValue("ParentKeyName") as string)) continue;
                        var releaseType = entry.GetValue("ReleaseType") as string ?? "";
                        if (releaseType.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
                            releaseType.Contains("Hotfix", StringComparison.OrdinalIgnoreCase)) continue;

                        var displayName = entry.GetValue("DisplayName") as string;
                        var displayVersion = entry.GetValue("DisplayVersion") as string;
                        if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(displayVersion)) continue;
                        var version = VersionUtil.ParseLoose(displayVersion);
                        if (version == null) continue;

                        var tokens = InstallerMatcher.NormalizeTokens(displayName);
                        if (tokens.Count == 0) continue;
                        var normalized = string.Join(" ", tokens);
                        if (normalized.Length < 2) continue;

                        var app = new InstalledApp
                        {
                            DisplayName = displayName.Trim(),
                            DisplayVersion = displayVersion.Trim(),
                            Version = version,
                            Normalized = normalized,
                            Tokens = tokens
                        };
                        if (!byName.TryGetValue(normalized, out var existing) || VersionUtil.Compare(app.Version, existing.Version) > 0)
                            byName[normalized] = app;
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                    {
                        // One unreadable uninstall entry must not stop the scan.
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                // Continue with the other registry views.
            }
        }

        return byName.Values.ToList();
    }

    private static bool IsTruthy(object? value) => value switch
    {
        int i => i != 0,
        long l => l != 0,
        string s => s.Equals("1", StringComparison.OrdinalIgnoreCase) || s.Equals("true", StringComparison.OrdinalIgnoreCase),
        _ => false
    };
}
