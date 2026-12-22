using WinSweep.Core.Models;
using WinSweep.Core.Rules;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

/// <summary>
/// Finds cache, log and history folders inside app folders whose names match the AI keyword list.
/// This lets the app cover new AI tools without a new rule for each one.
/// </summary>
public static class AiDiscoveryScanner
{
    private static readonly Dictionary<string, string> FriendlyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chatgpt"] = "ChatGPT", ["openai"] = "OpenAI", ["anthropic"] = "Claude", ["claude"] = "Claude",
        ["cursor"] = "Cursor", ["windsurf"] = "Windsurf", ["copilot"] = "GitHub Copilot", ["ollama"] = "Ollama",
        ["lmstudio"] = "LM Studio", ["lm-studio"] = "LM Studio", ["perplexity"] = "Perplexity", ["gemini"] = "Gemini",
        ["codeium"] = "Codeium", ["tabnine"] = "Tabnine", ["continue"] = "Continue", ["aider"] = "Aider",
        ["gpt4all"] = "GPT4All", ["jan"] = "Jan", ["huggingface"] = "Hugging Face", ["comfyui"] = "ComfyUI",
        ["stablediffusion"] = "Stable Diffusion", ["stabilitymatrix"] = "Stability Matrix", ["midjourney"] = "Midjourney",
        ["characterai"] = "Character.AI", ["metaai"] = "Meta AI", ["trae"] = "Trae", ["msty"] = "MSTY",
        ["chatbox"] = "Chatbox", ["cherrystudio"] = "Cherry Studio", ["openwebui"] = "Open WebUI",
        ["anythingllm"] = "AnythingLLM", ["kilocode"] = "Kilo Code", ["cline"] = "Cline", ["roo"] = "Roo Code",
        ["codex"] = "Codex", ["deepseek"] = "DeepSeek", ["qwen"] = "Qwen", ["goose"] = "Goose",
        ["opencode"] = "OpenCode", ["poe"] = "Poe", ["llama"] = "Llama", ["antigravity"] = "Antigravity IDE", ["freebuff"] = "Freebuff"
    };

    private readonly record struct KeywordPattern(string Key, bool Short);

    private static readonly (string Key, bool Short, string Name)[] FriendlyPatterns = BuildFriendlyPatterns();

    private static (string Key, bool Short, string Name)[] BuildFriendlyPatterns()
    {
        var list = new (string Key, bool Short, string Name)[FriendlyNames.Count];
        int i = 0;
        foreach (var pair in FriendlyNames)
        {
            var key = Compact(pair.Key);
            list[i++] = (key, key.Length <= 4, pair.Value);
        }
        return list;
    }

    private static readonly HashSet<string> CacheDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cache", "code cache", "gpucache", "dawndcache", "dawncache", "dawnwebgpucache", "cacheddata", "shadercache", "grshadercache",
        "graphitedawncache", "gpupersistentcache", "compile-cache", "logs", "log", "crash reports"
    };

    private static readonly HashSet<string> HistoryDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "history", "workspacestorage", "globalstorage", "local storage", "session storage", "indexeddb",
        "databases", "backups"
    };

    private static readonly HashSet<string> NoDescendNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "local storage", "session storage", "indexeddb", "databases", "history", "workspacestorage",
        "globalstorage", "backups", "node_modules", "cache", "code cache", "gpucache", "dawndcache",
        "dawncache", "dawnwebgpucache", "cacheddata", "gpupersistentcache", "compile-cache", "blob_storage"
    };

    public static List<CleanItem> Scan(PathRule rule, ScanContext ctx)
    {
        var items = new List<CleanItem>();
        bool history = rule.Type == PathRuleType.AiHistory;
        var keywords = ctx.Rules.AiKeywords;
        if (keywords.Count == 0) return items;
        var patterns = BuildPatterns(keywords);
        var candidates = new List<(DirectoryInfo Dir, string AppName)>();

        var packagesRoot = PathUtil.Normalize(Path.Combine(AppPaths.LocalAppData, "Packages"));

        foreach (var pattern in rule.Target.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            var match = GlobExpander.Expand(pattern);
            foreach (var rawRoot in match.Directories)
            {
                string root;
                try { root = PathUtil.Normalize(rawRoot); }
                catch { continue; }
                if (!ctx.IsDriveSelected(root)) continue;

                bool isPackagesRoot = root.Equals(packagesRoot, StringComparison.OrdinalIgnoreCase);
                IEnumerable<string> appDirs;
                try { appDirs = Directory.EnumerateDirectories(root); }
                catch { continue; }

                foreach (var appDir in appDirs)
                {
                    ctx.CancellationToken.ThrowIfCancellationRequested();
                    var dirName = Path.GetFileName(appDir);
                    if (!MatchesAnyKeyword(dirName, patterns)) continue;
                    string appName = FriendlyName(dirName);

                    if (PathUtil.IsReparsePoint(appDir)) continue;

                    int maxDepth = isPackagesRoot ? 7 : 4;
                    Walk(appDir, 0, maxDepth, dir =>
                    {
                        if (history)
                        {
                            if (!IsHistoryDir(dir)) return true;
                            candidates.Add((dir, appName));
                            return false; // Do not descend into a history folder.
                        }
                        else
                        {
                            if (!IsCacheDir(dir)) return !NoDescendNames.Contains(dir.Name);
                            candidates.Add((dir, appName));
                            return false; // Do not descend into a cache folder.
                        }
                    }, ctx);
                }
            }
        }

        if (candidates.Count == 0) return items;

        var measured = new (long Bytes, int Files, long Skipped)[candidates.Count];
        var fastIndexes = new List<int>();
        var hardDiskIndexes = new List<int>();
        for (int i = 0; i < candidates.Count; i++)
        {
            string full;
            try { full = PathUtil.Normalize(candidates[i].Dir.FullName); }
            catch { continue; }
            if (DiskUtil.IsHardDisk(full)) hardDiskIndexes.Add(i);
            else fastIndexes.Add(i);
        }

        void Measure(int i)
        {
            string full;
            try { full = PathUtil.Normalize(candidates[i].Dir.FullName); }
            catch { return; }
            measured[i] = TreeMeasure.Measure(full, skipSystemDirectories: true, ctx.CancellationToken);
        }

        try
        {
            if (fastIndexes.Count > 0)
            {
                var options = new ParallelOptions
                {
                    MaxDegreeOfParallelism = DiskUtil.WorkersForKind(DiskKind.SolidState, Environment.ProcessorCount),
                    CancellationToken = ctx.CancellationToken
                };
                Parallel.ForEach(fastIndexes, options, Measure);
            }
            // Folders on a spinning disk are measured one at a time to avoid head movement.
            foreach (var i in hardDiskIndexes)
            {
                ctx.CancellationToken.ThrowIfCancellationRequested();
                Measure(i);
            }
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

        long skipped = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            var (dir, appName) = candidates[i];
            var stats = measured[i];
            skipped += stats.Skipped;
            if (stats.Files == 0) continue;

            string full;
            try { full = PathUtil.Normalize(dir.FullName); }
            catch { continue; }
            if (ctx.IsClaimed(full)) continue;

            string label = FolderLabel(dir, history);
            string name = $"{appName} · {label}";
            string description = history
                ? "Local chat history, workspace data or sign-in state for this AI app. Removing it signs you out and may clear local conversations. Off by default."
                : rule.Description;

            var item = ctx.NewItem(rule, name, PathUtil.FriendlyPath(full), ItemKind.DirectoryContents, description);
            item.Bytes = stats.Bytes;
            item.FileCount = stats.Files;
            item.Paths.Add(full);
            item.NeedsAdmin = PathUtil.NeedsAdminForPath(full);
            items.Add(item);
            ctx.Claim(full);
        }
        if (skipped > 0) ctx.SkippedItems += skipped;

        return items;
    }

    private static void Walk(string root, int depth, int maxDepth, Func<DirectoryInfo, bool> visit, ScanContext ctx)
    {
        if (depth >= maxDepth) return;
        IEnumerable<string> children;
        try { children = Directory.EnumerateDirectories(root); }
        catch { return; }

        foreach (var child in children)
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            DirectoryInfo info;
            try
            {
                info = new DirectoryInfo(child);
                if (!info.Exists) continue;
                if ((info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue;
            }
            catch { continue; }

            if (ctx.IsClaimed(child)) continue;
            bool descend;
            try { descend = visit(info); }
            catch { descend = false; }
            if (descend) Walk(child, depth + 1, maxDepth, visit, ctx);
        }
    }

    private static string FolderLabel(DirectoryInfo dir, bool history)
    {
        var name = dir.Name;
        var parent = dir.Parent?.Name ?? "";
        if (name.Equals("reports", StringComparison.OrdinalIgnoreCase) && parent.Equals("Crashpad", StringComparison.OrdinalIgnoreCase))
            return "Crashpad reports";
        if (name.Equals("CacheStorage", StringComparison.OrdinalIgnoreCase) && parent.Equals("Service Worker", StringComparison.OrdinalIgnoreCase))
            return "Service Worker cache";
        if (name.Equals("ScriptCache", StringComparison.OrdinalIgnoreCase) && parent.Equals("Service Worker", StringComparison.OrdinalIgnoreCase))
            return "Service Worker scripts";
        if (history && name.Equals("globalStorage", StringComparison.OrdinalIgnoreCase))
            return "globalStorage (app state & chats)";
        if (history && name.Equals("workspaceStorage", StringComparison.OrdinalIgnoreCase))
            return "workspaceStorage (chats)";
        if (history && name.Equals("History", StringComparison.OrdinalIgnoreCase))
            return "local file history";
        if (history && name.Equals("Local Storage", StringComparison.OrdinalIgnoreCase))
            return "Local Storage (history & sign-in)";
        if (history && name.Equals("Session Storage", StringComparison.OrdinalIgnoreCase))
            return "Session Storage";
        return name;
    }

    private static bool IsCacheDir(DirectoryInfo dir)
    {
        var lower = dir.Name.ToLowerInvariant();
        var parent = dir.Parent?.Name ?? "";
        if (CacheDirNames.Contains(lower))
        {
            // "crash reports" is specific enough; "log" and "logs" are standard junk folders.
            return true;
        }
        if ((lower == "cachestorage" || lower == "scriptcache") && parent.Equals("Service Worker", StringComparison.OrdinalIgnoreCase))
            return true;
        if (lower == "reports" && parent.Equals("Crashpad", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static bool IsHistoryDir(DirectoryInfo dir)
    {
        var lower = dir.Name.ToLowerInvariant();
        if (!HistoryDirNames.Contains(lower)) return false;
        // A folder named "databases" inside an extension folder is common in VS Code-like apps;
        // still restrict discovery to Claude/Cursor-style app roots, which the caller already did.
        return true;
    }

    private static List<KeywordPattern> BuildPatterns(IReadOnlyList<string> keywords)
    {
        var patterns = new List<KeywordPattern>(keywords.Count);
        foreach (var raw in keywords)
        {
            var key = Compact(raw);
            if (key.Length > 0) patterns.Add(new KeywordPattern(key, key.Length <= 4));
        }
        return patterns;
    }

    public static bool MatchesAnyKeyword(string directoryName, IReadOnlyList<string> keywords) =>
        MatchesAnyKeyword(directoryName, BuildPatterns(keywords));

    private static bool MatchesAnyKeyword(string directoryName, List<KeywordPattern> patterns)
    {
        var tokens = Tokenize(directoryName);
        if (tokens.Count == 0) return false;
        var compact = string.Concat(tokens);

        foreach (var pattern in patterns)
        {
            var k = pattern.Key;
            if (pattern.Short)
            {
                if (tokens.Any(t => t.Equals(k, StringComparison.Ordinal)) || compact.Equals(k, StringComparison.Ordinal))
                    return true;
            }
            else
            {
                if (compact.Equals(k, StringComparison.Ordinal)) return true;
                if (tokens.Any(t => t.StartsWith(k, StringComparison.Ordinal) || t.Contains(k, StringComparison.Ordinal)))
                    return true;
            }
        }
        return false;
    }

    private static string FriendlyName(string rawDirName)
    {
        var tokens = Tokenize(rawDirName);
        var compact = string.Concat(tokens);
        foreach (var (key, isShort, name) in FriendlyPatterns)
        {
            if (isShort)
            {
                if (tokens.Any(t => t.Equals(key, StringComparison.Ordinal))) return name;
            }
            else if (compact.Equals(key, StringComparison.Ordinal) || tokens.Any(t => t.StartsWith(key, StringComparison.Ordinal) || t.Contains(key, StringComparison.Ordinal)))
            {
                return name;
            }
        }
        return CleanDirName(rawDirName);
    }

    private static string CleanDirName(string raw)
    {
        var cut = raw.IndexOfAny(new[] { '_' });
        var name = cut > 0 ? raw[..cut] : raw;
        return name.Length > 28 ? name[..28] + "…" : name;
    }

    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(char.ToLowerInvariant(ch));
            }
            else if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        return tokens;
    }

    private static string Compact(string text) => string.Concat(Tokenize(text));
}
