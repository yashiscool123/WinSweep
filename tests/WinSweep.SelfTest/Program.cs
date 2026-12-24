using Microsoft.Win32;
using WinSweep.Core.Cleaning;
using WinSweep.Core.Models;
using WinSweep.Core.Rules;
using WinSweep.Core.Scanning;
using WinSweep.Core.Scheduling;
using WinSweep.Core.Updates;
using WinSweep.Core.Utilities;

namespace WinSweep.SelfTest;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static int Main(string[] args)
    {
        if (args.Contains("--scan")) return ScanProbe();
        if (args.Length >= 2 && args[0] == "--compact-rules") return CompactRulesProbe(args[1]);

        Console.WriteLine("WinSweep core self-test");
        Console.WriteLine("-----------------------");

        Run("Rules load", TestRules);
        Run("Rule compaction", TestCompaction);
        Run("Disk worker limits", TestDiskWorkers);
        Run("Drive selection and coverage", TestDriveSelection);
        Run("Byte formatting", TestByteFormat);
        Run("Glob expansion", TestGlob);
        Run("AI keyword matching", TestAiKeywords);
        Run("Uninstalled app leftovers", TestLeftovers);
        Run("Driver output parser", TestDriverParser);
        Run("Installer matching", TestInstallerMatching);
        Run("Path scan and cleanup", TestPathScanAndCleanup);
        Run("Registry scanner", TestRegistryScanner);
        Run("Registry backup, clean and restore", TestRegistryBackupCleanRestore);
        Run("Registry value cleanup", TestRegistryValueCleanup);
        Run("Registry backup failure gate", TestRegistryBackupGate);
        Run("Update manifest, version compare and checksum", TestUpdates);
        Run("Scheduler settings and policy", TestSchedulerPolicy);
        Run("Scheduler selection and run", TestSchedulerRun);
        Run("Cleaning selection and drive preferences", TestCleaningSelection);
        Run("Service pointer and service tick", TestServiceScheduler);
        Run("Rules database updates and safety policy", TestRulesUpdate);

        Console.WriteLine();
        Console.WriteLine($"Passed: {_passed}  Failed: {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    private static int CompactRulesProbe(string directory)
    {
        var stats = RuleCompactor.CompactDirectory(directory);
        Console.WriteLine($"Compacted {stats.Files} rule files: {stats.RowsBefore} -> {stats.RowsAfter} rows, {stats.BytesBefore} -> {stats.BytesAfter} bytes.");
        return stats.Files > 0 ? 0 : 1;
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;
        public InlineProgress(Action<T> handler) => _handler = handler;
        public void Report(T value) => _handler(value);
    }

    /// <summary>Read-only diagnostic: scan the fixed disks and print each step with its time.</summary>
    private static int ScanProbe()
    {
        var fixedDrives = DriveUtil.GetFixedDrives();
        var drives = fixedDrives.Select(d => d.RootPath).ToList();
        Console.WriteLine("Drives: " + string.Join(", ", fixedDrives.Select(d => $"{d.RootPath} ({DiskUtil.GetDiskKind(d.RootPath)})")));
        var engine = new ScanEngine(RulesDir);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        double last = 0;
        var progress = new InlineProgress<ScanProgress>(p =>
        {
            double now = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"[{now,6:0.0}s +{now - last,5:0.0}s] {p.RulesDone,2}/{p.RulesTotal} {p.Detail} · {p.ItemsFound} items · {ByteFormatter.Format(p.BytesFound)}");
            last = now;
        });
        var report = engine.Scan(drives, progress, CancellationToken.None);
        Console.WriteLine($"Done in {report.Duration.TotalSeconds:0.0}s: {report.Items.Count} items, {ByteFormatter.Format(report.TotalBytes)} reclaimable");
        foreach (var group in report.Items.GroupBy(i => i.Category).OrderBy(g => g.Key))
            Console.WriteLine($"  {group.Key}: {group.Count()} items, {ByteFormatter.Format(group.Sum(i => i.Bytes))}, selected {group.Count(i => i.Selected)}");
        foreach (var warning in report.Warnings.Take(12)) Console.WriteLine("  warning: " + warning);
        if (Environment.GetEnvironmentVariable("WINSWEEP_PROBE_DETAIL") == "1")
        {
            foreach (var item in report.Items.Where(i => i.Category is Categories.Leftovers or Categories.Registry or Categories.WindowsTemp))
                Console.WriteLine($"    {item.Category} | {item.Name} | {item.Location} | {ByteFormatter.Format(item.Bytes)} | {item.RiskLabel} | selected={item.Selected}");
        }
        return 0;
    }

    private static void Run(string name, Action test)
    {
        int before = _failed;
        try
        {
            test();
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"  FAIL  {name}: unexpected {ex.GetType().Name}: {ex.Message}");
        }
        Console.WriteLine($"{(_failed == before ? "PASS" : "FAIL")}  {name}");
    }

    private static void Check(bool condition, string message)
    {
        if (condition)
        {
            _passed++;
        }
        else
        {
            _failed++;
            Console.WriteLine($"  FAIL  {message}");
        }
    }

    private static string RulesDir => Path.Combine(AppContext.BaseDirectory, "rules");

    private static void TestRules()
    {
        var rules = RuleLoader.Load(RulesDir);
        Check(rules.Warnings.Count == 0, "bundled rules load without warnings: " + string.Join(" | ", rules.Warnings.Take(3)));
        Check(rules.PathRules.Count >= 40, $"path rule count is {rules.PathRules.Count}");
        Check(rules.BrowserRules.Count >= 20, $"browser rule count is {rules.BrowserRules.Count}");
        Check(rules.RegistryRules.Count >= 40, $"registry rule count is {rules.RegistryRules.Count}");
        Check(rules.LeftoverRules.Count >= 300, $"leftover rule count is {rules.LeftoverRules.Count}");
        Check(rules.Aliases.Count >= 25, $"alias count is {rules.Aliases.Count}");
        Check(rules.AiKeywords.Count >= 35, $"AI keyword count is {rules.AiKeywords.Count}");
        var allPathRules = rules.PathRules.Concat(rules.BrowserRules).ToList();
        Check(rules.BrowserRules.All(r => r.Category == Categories.BrowserCleaning && r.DefaultSelected && r.Risk == RiskLevel.Safe), "every browser database rule is a safe default cache rule");
        Check(rules.BrowserRules.All(r => !r.Target.Contains("Login Data", StringComparison.OrdinalIgnoreCase) && !r.Target.Contains("Cookies", StringComparison.OrdinalIgnoreCase) && !r.Target.Contains("History", StringComparison.OrdinalIgnoreCase) && !r.Target.Contains("Local Storage", StringComparison.OrdinalIgnoreCase)), "browser database never targets passwords, cookies, history or site data");
        Check(rules.BrowserRules.All(r => !r.Target.Contains("CacheStorage", StringComparison.OrdinalIgnoreCase)), "browser database never targets CacheStorage (offline site data)");
        Check(rules.BrowserRules.All(r => !r.Target.Contains(@"\\", StringComparison.Ordinal)), "browser database targets use single backslashes");
        Check(new[] { "chrome-caches", "chrome-beta-caches", "edge-caches", "brave-caches", "vivaldi-caches", "opera-caches", "firefox-caches", "chromium-caches", "yandex-caches", "arc-caches", "waterfox-caches", "librewolf-caches", "floorp-caches", "zen-caches", "palemoon-caches", "seamonkey-caches" }.All(id => rules.BrowserRules.Any(r => r.Id == id && r.Browser.Length > 0)), "browser database covers major Chromium and Gecko browsers");
        Check(rules.LeftoverRules.Any(r => r.Name.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Protect), "leftover database protects Microsoft");
        Check(new[] { "WinSparkle", "Caphyon", "Jedi", "JetBrains", "Adobe", "Google" }.All(n => rules.LeftoverRules.Any(r => r.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Protect)), "leftover database protects shared vendor and updater folders");
        Check(new[] { "7-Zip", "Tixati", "WinDirStat", "Spotify", "HandBrake", "WinRAR" }.All(n => rules.LeftoverRules.Any(r => r.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Candidate && r.Owner.Length > 0)), "leftover database has known app candidates with owners");
        Check(new[] { "Thunderbird", "Waterfox", "Signal", "WhatsApp", "Discord", "Notion", "obs-studio", "LastPass", "Bitwarden", "1Password", "KeePass", "Steam" }.All(n => rules.LeftoverRules.Any(r => r.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Protect) && !rules.LeftoverRules.Any(r => r.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Candidate)), "user-data folders are protected, not leftover candidates");
        Check(rules.LeftoverRules.Any(r => r.Name.Equals("Apowersoft", StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Protect) && !rules.LeftoverRules.Any(r => r.Name.Equals("Apowersoft", StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Candidate), "Apowersoft vendor folder is protected because installed ApowerPDF uses it");
        Check(rules.LeftoverRules.Any(r => r.Name.Equals("Icaros", StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Protect) && !rules.LeftoverRules.Any(r => r.Name.Equals("Icaros", StringComparison.OrdinalIgnoreCase) && r.Action == LeftoverAction.Candidate) && LeftoverKnowledge.FindReportableCandidate(rules.LeftoverRules, _ => false, "Icaros", LeftoverScope.Registry) == null, "Icaros registry keys are protected because installed K-Lite Codec Pack bundles Icaros");
        Check(!rules.LeftoverRules.Any(r => r.Action == LeftoverAction.Candidate && LeftoverKnowledge.IsProtected(rules.LeftoverRules, r.Name, r.Scope == LeftoverScope.Registry ? LeftoverScope.Registry : LeftoverScope.Folder)), "no leftover candidate is also protected");

        var userTemp = rules.PathRules.FirstOrDefault(r => r.Id == "user-temp");
        Check(userTemp != null && userTemp.DefaultSelected && userTemp.MinAgeHours == 24, "user-temp is safe and 24h gated");
        var aiHistory = rules.PathRules.FirstOrDefault(r => r.Id == "ai-history-discovery");
        Check(aiHistory != null && aiHistory.Risk == RiskLevel.Caution && !aiHistory.DefaultSelected, "AI history discovery is opt-in");
        var drivers = rules.PathRules.FirstOrDefault(r => r.Id == "old-driver-packages");
        Check(drivers != null && drivers.Type == PathRuleType.Drivers && !drivers.DefaultSelected, "driver rule is opt-in");
        var dism = rules.PathRules.FirstOrDefault(r => r.Id == "dism-component-cleanup");
        Check(dism != null && dism.Type == PathRuleType.Dism && dism.Target.Contains("StartComponentCleanup"), "DISM rule exists");
        Check(rules.RegistryRules.All(r => r.Type != RegistryRuleType.Key || r.Id.Contains("uninstall") || r.DefaultOn == false), "no registry key rule is on by default except safe value rules");
        var mui = rules.RegistryRules.FirstOrDefault(r => r.Id == "muicache-stale");
        Check(mui != null && mui.DefaultSelected, "stale MuiCache rule is the only default registry clean");
        Check(rules.RegistryRules.Count(r => r.DefaultSelected) == 1, "only one registry rule is selected by default");
        Check(new[] { "stale-featureusage-appswitched", "stale-featureusage-appbadge", "stale-compat-assistant-store", "stale-notify-icon-settings", "stale-gameconfig-children", "stale-run-hkcu", "stale-runonce-hkcu", "stale-run-hklm", "stale-runonce-hklm", "stale-run-hklm32", "stale-runonce-hklm32", "ie-typed-urls", "ie-typed-urls-time", "stream-mru", "paint-recent", "wordpad-recent", "office-word-mru", "office-excel-mru", "office-powerpoint-mru", "muicache-shell" }.All(id => rules.RegistryRules.Any(r => r.Id == id && !r.DefaultSelected && r.Risk == RiskLevel.Review)), "expanded safe registry rules are opt-in with backup");
        Check(rules.RegistryRules.Any(r => r.Id == "stale-run-hkcu" && r.Type == RegistryRuleType.StaleRun), "stale startup rule uses the StaleRun scanner");
        Check(rules.RegistryRules.Any(r => r.Id == "stale-featureusage-appswitched" && r.Type == RegistryRuleType.StalePathValues), "stale path value rule uses the StalePathValues scanner");

        var sensitive = rules.PathRules.Where(r => Categories.IsSensitive(r.Category)).ToList();
        Check(sensitive.Count >= 15, $"sign-in, license and key rules exist ({sensitive.Count})");
        Check(sensitive.All(r => r.Risk == RiskLevel.Caution && !r.DefaultOn && !r.DefaultSelected), "all sign-in/license/key rules are Caution, off by default and never recommended");
        var forcedSensitive = new PathRule { Id = "forced", Category = Categories.Sensitive, Risk = RiskLevel.Safe, DefaultOn = true };
        Check(!forcedSensitive.DefaultSelected, "sensitive category is never default-selected even if risk and DefaultOn are edited");
        var forcedRegistry = new RegistryRule { Id = "forced", Category = Categories.Sensitive, Risk = RiskLevel.Safe, DefaultOn = true };
        Check(!forcedRegistry.DefaultSelected, "sensitive registry category is never default-selected");
        Check(rules.PathRules.All(r => !r.DefaultSelected || !Categories.IsSensitive(r.Category)), "no sensitive rule is selected by default");
        var defaultTargets = allPathRules.Where(r => r.DefaultSelected).SelectMany(r => r.Target.Split(';', StringSplitOptions.RemoveEmptyEntries)).ToList();
        Check(!defaultTargets.Any(t => t.Contains("Login Data", StringComparison.OrdinalIgnoreCase) || t.Contains("\\Network\\Cookies", StringComparison.OrdinalIgnoreCase) || t.EndsWith("\\Cookies", StringComparison.OrdinalIgnoreCase) || t.Contains("\\Microsoft\\Credentials", StringComparison.OrdinalIgnoreCase) || t.Contains("\\Microsoft\\Protect", StringComparison.OrdinalIgnoreCase) || t.EndsWith("auth.json", StringComparison.OrdinalIgnoreCase) || t.Contains("\\JetBrains", StringComparison.OrdinalIgnoreCase) || t.Contains("tokens.dat", StringComparison.OrdinalIgnoreCase)), "default-selected rules do not target login, credential or license files");
        Check(new[] { "chrome-caches", "chrome-beta-caches", "edge-caches", "brave-caches", "vivaldi-caches", "opera-caches", "firefox-caches", "chromium-caches", "yandex-caches", "arc-caches", "waterfox-caches", "librewolf-caches", "floorp-caches", "zen-caches", "palemoon-caches", "seamonkey-caches", "webview2-caches", "webview2-app-caches", "electron-partition-caches", "copilot-cache", "office-caches", "spotify-store-cache", "steam-html-cache", "zoom-emoji-cache", "jdownloader-temp", "notepadpp-log", "anydesk-cache", "ai-cli-cache" }.All(id => allPathRules.Any(r => r.Id == id && r.DefaultSelected)), "browser, webview, partition and app cache rules are on by default");
        Check(new[] { "app-updater-pending", "app-updater-installers", "app-log-files", "jdownloader-temp" }.All(id => rules.PathRules.Any(r => r.Id == id && r.DefaultSelected && r.MinAgeHours == 24)), "updater, installer and log rules have a 24h age gate");
        Check(new[] { "copilot-history", "opencode-cli-history-data", "opencode-cli-history-db", "puppeteer-browsers", "node-gyp-cache", "bun-cache", "android-build-cache" }.All(id => rules.PathRules.Any(r => r.Id == id && !r.DefaultSelected && (r.Risk == RiskLevel.Caution || r.Risk == RiskLevel.Review))), "chat history and developer cache rules are off by default");
        Check(rules.PathRules.Any(r => r.Id == "codex-cli-cache" && r.Target.Contains("\\.codex\\.tmp", StringComparison.OrdinalIgnoreCase)), "Codex temp cache is covered");
        Check(rules.PathRules.Any(r => r.Id == "codex-cli-history" && r.Target.Contains("archived_sessions", StringComparison.OrdinalIgnoreCase)), "Codex archived sessions are covered");
        Check(rules.PathRules.Any(r => r.Id == "ai-updater-caches" && r.Target.Contains("updates_v2", StringComparison.OrdinalIgnoreCase)), "Ollama upstream updater folder is covered");
        var teams = rules.PathRules.FirstOrDefault(r => r.Id == "teams-caches");
        Check(teams != null && teams.DefaultSelected && teams.Target.Contains("\\MSTeams\\EBWebView\\Default\\Cache", StringComparison.OrdinalIgnoreCase), "new Microsoft Teams EBWebView cache is covered");

        Check(Categories.Find(Categories.Leftovers) != null, "uninstalled app leftovers category exists");
        Check(new[] { "inetcache", "elevated-diagnostics", "onedrive-logs" }.All(id => rules.PathRules.Any(r => r.Id == id && r.DefaultSelected)), "new safe deep-clean rules are on by default");
        Check(new[] { "downloaded-program-files", "prefetch", "font-cache", "defender-scan-history", "setupapi-logs", "recent-files", "jump-lists" }.All(id => rules.PathRules.Any(r => r.Id == id && !r.DefaultSelected && (r.Risk == RiskLevel.Review || r.Risk == RiskLevel.Caution))), "risky deep-clean rules are opt-in");
        Check(new[] { "windows-legacy-update-leftovers", "recycle-bin" }.All(id => rules.PathRules.Any(r => r.Id == id && r.Risk == RiskLevel.Caution && !r.DefaultSelected)), "Recycle Bin and update-uninstaller rules are Caution and opt-in");
        var prefetch = rules.PathRules.FirstOrDefault(r => r.Id == "prefetch");
        Check(prefetch != null && prefetch.MinAgeHours == 168 && prefetch.Target.EndsWith("*.pf", StringComparison.OrdinalIgnoreCase), "Prefetch rule only targets .pf files older than 7 days");
        var shader = rules.PathRules.FirstOrDefault(r => r.Id == "shader-caches");
        Check(shader != null && shader.Target.Contains("NV_Cache", StringComparison.OrdinalIgnoreCase), "NVIDIA driver cache is covered");
        Check(rules.PathRules.FirstOrDefault(r => r.Id == "windows-update-logs")?.Target.Contains("DataStore\\Logs", StringComparison.OrdinalIgnoreCase) == true, "update DataStore logs are covered");
        Check(new[] { "explorer-icon-cache", "cryptnet-url-cache" }.All(id => rules.PathRules.Any(r => r.Id == id && r.DefaultSelected && r.Risk == RiskLevel.Safe)), "PrivaZer-style safe cache rules are on by default");
        Check(new[] { "live-kernel-reports", "timeline-activity" }.All(id => rules.PathRules.Any(r => r.Id == id && !r.DefaultSelected && r.Risk == RiskLevel.Review)), "kernel report and Timeline history rules are opt-in");
        Check(new[] { "open-save-window-position", "open-save-first-folder", "shellbags", "shellbags-no-roam" }.All(id => rules.RegistryRules.Any(r => r.Id == id && !r.DefaultSelected && !r.DefaultOn && r.Risk == RiskLevel.Review)), "new registry privacy rules are opt-in with backup");

        Check(new[] { "legacy-muicache", "user-assist", "last-visited-legacy", "map-network-drive-mru", "rdp-default-mru", "rdp-servers" }.All(id => rules.RegistryRules.Any(r => r.Id == id && !r.DefaultSelected && (r.Risk == RiskLevel.Review || r.Risk == RiskLevel.Caution))), "new registry history rules are opt-in");
        var leftoverPathRules = rules.PathRules.Where(r => r.Category == Categories.Leftovers).ToList();
        Check(leftoverPathRules.Count >= 3 && leftoverPathRules.All(r => r.Type == PathRuleType.Leftovers && !r.DefaultSelected && !r.DefaultOn && r.Risk != RiskLevel.Safe), "leftover folder rules are opt-in and not Safe");
        Check(leftoverPathRules.Any(r => r.Id == "uninstalled-app-data" && r.Target.Contains("%APPDATA%", StringComparison.OrdinalIgnoreCase) && r.Target.Contains("%LOCALAPPDATA%", StringComparison.OrdinalIgnoreCase)), "AppData leftover rule scans both AppData roots");
        var leftoverRegRules = rules.RegistryRules.Where(r => r.Category == Categories.Leftovers).ToList();
        Check(leftoverRegRules.Count >= 3 && leftoverRegRules.All(r => r.Type == RegistryRuleType.OrphanSoftware && r.Risk == RiskLevel.Caution && !r.DefaultSelected && !r.DefaultOn), "leftover registry key rules are Caution and opt-in");
        var forcedLeftover = new PathRule { Id = "forced-leftover", Category = Categories.Leftovers, Type = PathRuleType.Leftovers, Risk = RiskLevel.Safe, DefaultOn = true, Target = "%TEMP%" };
        Check(forcedLeftover.DefaultSelected, "leftover rule guard is enforced by the scanner, not by hiding a Safe rule");
    }

    private static void TestCompaction()
    {
        var root = NewTempDir("compact");
        try
        {
            foreach (var name in RuleFiles.All)
                File.Copy(Path.Combine(RulesDir, name), Path.Combine(root, name));

            // Add noise: comments, blank lines, a duplicate row and a repeated target.
            var cleanupPath = Path.Combine(root, RuleFiles.PathRules);
            var original = File.ReadAllText(cleanupPath);
            var firstRow = original.Split('\n').First(l => l.StartsWith("user-temp\t", StringComparison.Ordinal));
            var cols = firstRow.Split('\t');
            cols[4] = cols[4] + ";" + cols[4] + ";" + cols[4].ToUpperInvariant();
            File.WriteAllText(cleanupPath, original + "\n# extra comment\n\n" + string.Join('\t', cols) + "\n" + firstRow + "\n");

            long before = RuleFiles.All.Sum(n => new FileInfo(Path.Combine(root, n)).Length);
            var stats = RuleCompactor.CompactDirectory(root);
            long after = RuleFiles.All.Sum(n => new FileInfo(Path.Combine(root, n)).Length);
            Check(stats.Files == RuleFiles.All.Length && stats.RowsAfter <= stats.RowsBefore, "compaction reports all rule files and removes duplicate rows");
            Check(after <= before && stats.BytesAfter == after, $"compaction does not grow the database ({before} -> {after} bytes)");
            Check(!File.ReadAllText(cleanupPath).Contains('\r') && !File.ReadAllText(cleanupPath).Contains('#'), "compacted file uses compact LF text without comments");

            var loaded = RuleLoader.Load(root);
            Check(loaded.Warnings.Count == 0, "compacted rules load without warnings: " + string.Join(" | ", loaded.Warnings.Take(2)));
            Check(loaded.PathRules.All(r => r.Target.Split(';', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).Count() == r.Target.Split(';', StringSplitOptions.RemoveEmptyEntries).Length), "no rule has a repeated target after compaction");
            var raw = File.ReadAllText(cleanupPath);
            Check(raw.Split('\n').Count(l => l.StartsWith("user-temp\t", StringComparison.Ordinal)) == 1, "duplicate rule rows are compacted to one");

            var tiny = RuleCompactor.CompactTsv("Id\tTarget\n# c\na\tX;Y;x\na\tX;Y\n", dedupeTargets: true, out var rows);
            Check(rows == 1 && tiny == "Id\tTarget\na\tX;Y\n", "target list and duplicate rows collapse: " + tiny.Replace("\n", "|"));
        }
        finally { SafeDelete(root); }
    }

    private static void TestDiskWorkers()
    {
        Check(DiskUtil.WorkersForKind(DiskKind.HardDisk, 12) == 1, "hard disk uses one worker even on 12 logical cores");
        Check(DiskUtil.WorkersForKind(DiskKind.HardDisk, 2) == 1, "hard disk uses one worker on 2 logical cores");
        Check(DiskUtil.WorkersForKind(DiskKind.SolidState, 12) == 8, "SSD uses up to 8 workers on 12 logical cores");
        Check(DiskUtil.WorkersForKind(DiskKind.SolidState, 4) == 3, "SSD uses logical cores minus one");
        Check(DiskUtil.WorkersForKind(DiskKind.SolidState, 1) == 2, "SSD keeps the existing lower bound of 2 workers");
        Check(DiskUtil.WorkersForKind(DiskKind.Unknown, 12) == 8, "unknown disk type keeps the parallel path");
        var temp = Path.GetTempPath();
        var kind = DiskUtil.GetDiskKind(temp);
        Check(Enum.IsDefined(kind), "disk type detection returns a known kind without throwing");
        Check(DiskUtil.ScanWorkers(temp) >= 1, "scan worker count is at least one");
        Check(DiskUtil.ScanWorkers("not a path") >= 1, "invalid path falls back to a safe worker count");
        Check(DiskUtil.GetDiskKind(@"\\server\share") == DiskKind.Unknown, "UNC path is unknown and does not probe a device");
    }

    private static void TestDriveSelection()
    {
        var tempRoot = NewTempDir("drives");
        try
        {
            var tempDrive = Path.GetPathRoot(tempRoot)!;
            var resolved = DriveUtil.ResolveDriveRoots(new[] { tempRoot, tempDrive, tempDrive.TrimEnd('\\') });
            Check(resolved.Count == 1 && resolved[0].Equals(PathUtil.Normalize(tempDrive), StringComparison.OrdinalIgnoreCase), "folder paths and drive roots resolve to one selected drive");

            var fixedDrives = DriveUtil.GetFixedDrives();
            var expected = DriveInfo.GetDrives()
                .Where(d => { try { return d.DriveType == DriveType.Fixed && d.IsReady; } catch { return false; } })
                .Select(d => PathUtil.Normalize(d.RootDirectory.FullName))
                .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Check(fixedDrives.Count > 0, "at least one fixed local drive is listed");
            Check(fixedDrives.Select(d => PathUtil.Normalize(d.RootPath)).SequenceEqual(expected, StringComparer.OrdinalIgnoreCase), "every ready fixed local drive is listed");
            Check(fixedDrives.Select(d => d.RootPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() == fixedDrives.Count, "fixed drive list has no duplicates");

            // Use a tiny synthetic rule set so the selection check does not scan real junk.
            var fixture = Path.Combine(tempRoot, "fixture");
            Directory.CreateDirectory(fixture);
            File.WriteAllBytes(Path.Combine(fixture, "junk.bin"), new byte[128]);
            var rulesDir = Path.Combine(tempRoot, "rules");
            Directory.CreateDirectory(rulesDir);
            File.WriteAllText(Path.Combine(rulesDir, RuleFiles.PathRules),
                "Id\tCategory\tName\tType\tTarget\tRisk\tDefaultOn\tMinAgeHours\tDeleteRoot\tMaxDepth\tDescription\n" +
                $"test-drive-rule\t{Categories.WindowsTemp}\tDrive test\tDirectory\t{fixture}\tSafe\ttrue\t0\tfalse\t0\tTest rule.\n");
            File.WriteAllText(Path.Combine(rulesDir, RuleFiles.RegistryRules), "Id\tCategory\tName\tType\tPath\tRisk\tDefaultOn\tProtectedValues\tDescription\n");
            File.WriteAllText(Path.Combine(rulesDir, RuleFiles.BrowserRules), "Id\tBrowser\tCategory\tName\tType\tTarget\tRisk\tDefaultOn\tMinAgeHours\tDeleteRoot\tMaxDepth\tDescription\n");
            File.WriteAllText(Path.Combine(rulesDir, RuleFiles.LeftoverRules), "Id\tName\tScope\tAction\tOwner\tDescription\n");
            File.WriteAllText(Path.Combine(rulesDir, RuleFiles.Aliases), "FileAlias\tInstalledName\n");
            File.WriteAllText(Path.Combine(rulesDir, RuleFiles.AiKeywords), "# none\n");

            var engine = new ScanEngine(rulesDir);
            var systemRoot = PathUtil.Normalize(AppPaths.SystemDriveRoot);
            var systemReport = engine.Scan(new[] { systemRoot }, null, CancellationToken.None);
            Check(systemReport.Warnings.Count == 0, "system-drive test scan has no warnings: " + string.Join(" | ", systemReport.Warnings.Take(2)));
            Check(systemReport.Items.Count(i => i.RuleId == "test-drive-rule") == 1, "selected system drive is scanned");

            var otherRoot = fixedDrives.Select(d => PathUtil.Normalize(d.RootPath)).FirstOrDefault(r => !r.Equals(systemRoot, StringComparison.OrdinalIgnoreCase));
            if (otherRoot != null)
            {
                var otherReport = engine.Scan(new[] { otherRoot }, null, CancellationToken.None);
                Check(!otherReport.Items.Any(i => i.RuleId == "test-drive-rule"), "unselected system-drive target is not scanned when only another drive is selected");

                var details = new List<string>();
                var bothReport = engine.Scan(new[] { otherRoot, systemRoot, systemRoot }, new InlineProgress<ScanProgress>(p => details.Add(p.Detail)), CancellationToken.None);
                Check(bothReport.Items.Count(i => i.RuleId == "test-drive-rule") == 1, "selected drives are scanned once each without duplicates");
                Check(details.Any(d => d.Contains("other drive leftovers", StringComparison.OrdinalIgnoreCase) && d.Contains(otherRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)), "every selected non-system drive is scanned");
            }

            var unused = Enumerable.Range('Q', 10).Reverse().Select(c => $"{(char)c}:\\").FirstOrDefault(r => !Directory.Exists(r));
            if (unused != null)
            {
                var missingReport = engine.Scan(new[] { unused }, null, CancellationToken.None);
                Check(missingReport.Warnings.Any(w => w.Contains("not available", StringComparison.OrdinalIgnoreCase)), $"unavailable selected drive {unused} gives a warning; got: {string.Join(" | ", missingReport.Warnings)}");
                Check(missingReport.Items.Count == 0, "unavailable selected drive finds no items");
            }
        }
        finally { SafeDelete(tempRoot); }
    }

    private static void TestByteFormat()
    {
        Check(ByteFormatter.Format(0) == "0 B", "0 B");
        Check(ByteFormatter.Format(1023) == "1023 B", "bytes");
        Check(ByteFormatter.Format(1024) == "1 KB", "1 KB");
        Check(ByteFormatter.Format(5L * 1024 * 1024) == "5.0 MB", "5 MB");
        Check(ByteFormatter.Format(3L * 1024 * 1024 * 1024) == "3.0 GB", "3 GB");
    }

    private static void TestGlob()
    {
        var root = NewTempDir("glob");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Cursor", "Cache"));
            Directory.CreateDirectory(Path.Combine(root, "Cursor", "Code Cache"));
            Directory.CreateDirectory(Path.Combine(root, "Slack", "Cache"));
            File.WriteAllText(Path.Combine(root, "Cursor", "x.tmp"), "x");
            File.WriteAllText(Path.Combine(root, "Slack", "y.tmp"), "y");

            var caches = GlobExpander.Expand(Path.Combine(root, "*", "Cache"));
            Check(caches.Directories.Count == 2, $"two Cache folders found, got {caches.Directories.Count}");
            var codeCache = GlobExpander.Expand(Path.Combine(root, "*", "Code Cache"));
            Check(codeCache.Directories.Count == 1 && codeCache.Directories[0].EndsWith("Code Cache", StringComparison.OrdinalIgnoreCase), "Code Cache wildcard");
            var tmp = GlobExpander.Expand(Path.Combine(root, "*", "*.tmp"));
            Check(tmp.Files.Count == 2, "leaf file wildcard");
            var missing = GlobExpander.Expand("%WINSWEEP_MISSING_VAR_XYZ%\\folder");
            Check(missing.Directories.Count == 0 && missing.Files.Count == 0, "unresolved env var is ignored");
        }
        finally { SafeDelete(root); }
    }

    private static void TestAiKeywords()
    {
        var keywords = RuleLoader.Load(RulesDir).AiKeywords;
        Check(AiDiscoveryScanner.MatchesAnyKeyword("OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0", keywords), "ChatGPT package matches");
        Check(AiDiscoveryScanner.MatchesAnyKeyword("Claude_pzs8sxrjxfjjc", keywords), "Claude package matches");
        Check(AiDiscoveryScanner.MatchesAnyKeyword("Cursor", keywords), "Cursor matches");
        Check(AiDiscoveryScanner.MatchesAnyKeyword("Windsurf", keywords), "Windsurf matches");
        Check(AiDiscoveryScanner.MatchesAnyKeyword("LM-Studio", keywords), "LM-Studio matches");
        Check(AiDiscoveryScanner.MatchesAnyKeyword("Ollama", keywords), "Ollama matches");
        Check(AiDiscoveryScanner.MatchesAnyKeyword("Antigravity IDE", keywords), "Antigravity IDE matches");
        Check(AiDiscoveryScanner.MatchesAnyKeyword("Freebuff", keywords), "Freebuff matches");
        Check(!AiDiscoveryScanner.MatchesAnyKeyword("Microsoft", keywords), "Microsoft does not match");
        Check(!AiDiscoveryScanner.MatchesAnyKeyword("JanuaryReports", keywords), "JanuaryReports does not match the short keyword 'jan'");
        Check(!AiDiscoveryScanner.MatchesAnyKeyword("Google", keywords), "Google does not match");
    }

    private static void TestLeftovers()
    {
        var root = NewTempDir("leftovers");
        try
        {
            var gone = Path.Combine(root, "GoneApp");
            var keep = Path.Combine(root, "KeepMe");
            var system = Path.Combine(root, "Microsoft");
            var sensitiveApp = Path.Combine(root, "GoneSensitive");
            var unknown = Path.Combine(root, "RandomUnknownFolder");
            var protectedFolder = Path.Combine(root, "WinSparkle");
            var ownedApp = Path.Combine(root, "Jedi");
            Directory.CreateDirectory(gone);
            Directory.CreateDirectory(keep);
            Directory.CreateDirectory(system);
            Directory.CreateDirectory(unknown);
            Directory.CreateDirectory(protectedFolder);
            Directory.CreateDirectory(ownedApp);
            Directory.CreateDirectory(Path.Combine(sensitiveApp, "Profile"));
            File.WriteAllBytes(Path.Combine(gone, "data.bin"), new byte[123]);
            File.WriteAllBytes(Path.Combine(keep, "data.bin"), new byte[50]);
            File.WriteAllBytes(Path.Combine(system, "data.bin"), new byte[50]);
            File.WriteAllBytes(Path.Combine(unknown, "data.bin"), new byte[10]);
            File.WriteAllBytes(Path.Combine(protectedFolder, "data.bin"), new byte[10]);
            File.WriteAllBytes(Path.Combine(ownedApp, "data.bin"), new byte[10]);
            var sensitiveFile = Path.Combine(sensitiveApp, "Profile", "Login Data.db");
            File.WriteAllBytes(sensitiveFile, new byte[60]);

            var index = InstalledSoftwareIndex.FromApps(
                ("KeepMe App", "KeepMe Corp", (string?)null),
                ("Node.js", "OpenJS Foundation", (string?)null),
                ("OpenCode", "Anomaly", (string?)null),
                ("Installed Jedi", "Some Publisher", (string?)null));
            Check(index.IsLikelyInstalled("KeepMe"), "installed app name matches its folder");
            Check(index.IsLikelyInstalled("nodejs"), "installed app compact name matches folder without punctuation");
            Check(index.IsLikelyInstalled("@opencodedesktop-updater"), "installed app name matches compound folder name");
            var portableIndex = InstalledSoftwareIndex.FromApps(("SFVipPlayer", (string?)null, (string?)null));
            Check(portableIndex.IsLikelyInstalled("SFVIP"), "installed shortcut name matches the short SFVIP portable key name");
            Check(index.IsLikelyInstalled("Microsoft"), "protected system name is never a leftover");
            Check(index.IsLikelyInstalled("Common Files"), "shared system component folder is never a leftover");
            Check(index.IsLikelyInstalled("WinSweep"), "WinSweep app data is never flagged as a leftover");
            Check(index.IsLikelyInstalled("A1B2C3D4-1111-2222-3333-444455556666"), "GUID-like name is never a leftover");
            Check(!index.IsLikelyInstalled("GoneApp"), "unknown app name is a leftover candidate");

            var drive = PathUtil.Normalize(Path.GetPathRoot(root)!);
            var rule = new PathRule
            {
                Id = "test-leftovers", Category = Categories.Leftovers, Name = "Test leftovers", Type = PathRuleType.Leftovers,
                Target = root, Risk = RiskLevel.Review, DefaultOn = false, DeleteRoot = true
            };
            var sensitiveRule = new PathRule
            {
                Id = "test-sensitive", Category = Categories.Sensitive, Name = "Test sign-in data", Type = PathRuleType.Files,
                Target = sensitiveFile, Risk = RiskLevel.Caution, DefaultOn = false
            };
            var knowledge = new List<LeftoverRule>
            {
                new() { Id = "p-ms", Name = "Microsoft", Scope = LeftoverScope.Any, Action = LeftoverAction.Protect },
                new() { Id = "p-ws", Name = "WinSparkle", Scope = LeftoverScope.Any, Action = LeftoverAction.Protect },
                new() { Id = "c-gone", Name = "GoneApp", Scope = LeftoverScope.Any, Action = LeftoverAction.Candidate, Owner = "GoneApp" },
                new() { Id = "c-keep", Name = "KeepMe", Scope = LeftoverScope.Any, Action = LeftoverAction.Candidate, Owner = "KeepMe App" },
                new() { Id = "c-sens", Name = "GoneSensitive", Scope = LeftoverScope.Any, Action = LeftoverAction.Candidate, Owner = "GoneSensitive" },
                new() { Id = "c-jedi", Name = "Jedi", Scope = LeftoverScope.Any, Action = LeftoverAction.Candidate, Owner = "Installed Jedi" }
            };
            var ctx = new ScanContext
            {
                Rules = new RuleSet { PathRules = new List<PathRule> { rule, sensitiveRule }, LeftoverRules = knowledge },
                SelectedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { drive },
                CancellationToken = CancellationToken.None
            };
            var items = LeftoverScanner.Scan(rule, ctx, index);
            Check(items.Count == 1, $"one leftover folder found, got {items.Count}: {string.Join(", ", items.Select(i => i.Name))}");
            if (items.Count == 0) return;
            var item = items[0];
            Check(item.Name == "GoneApp (uninstalled app leftover)", $"leftover item name is clear: {item.Name}");
            Check(item.Category == Categories.Leftovers && item.Kind == ItemKind.DirectoryContents, "leftover item uses the leftovers category");
            Check(item.Bytes == 123 && item.FileCount == 1, $"leftover bytes are measured, got {item.Bytes}");
            Check(item.DeleteRoot, "leftover item removes the leftover folder");
            Check(!item.Selected && !item.DefaultSelected, "leftover item is off by default");
            Check(!items.Any(i => i.Name.StartsWith("KeepMe", StringComparison.OrdinalIgnoreCase)), "installed app folder is not flagged");
            Check(!items.Any(i => i.Name.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)), "system folder is not flagged");
            Check(!items.Any(i => i.Name.StartsWith("GoneSensitive", StringComparison.OrdinalIgnoreCase)), "folder that contains sign-in data is not flagged");
            Check(!items.Any(i => i.Name.StartsWith("RandomUnknownFolder", StringComparison.OrdinalIgnoreCase)), "unknown folder is not flagged without a knowledge-base rule");
            Check(!items.Any(i => i.Name.StartsWith("WinSparkle", StringComparison.OrdinalIgnoreCase)), "protected updater folder is not flagged");
            Check(!items.Any(i => i.Name.StartsWith("Jedi", StringComparison.OrdinalIgnoreCase)), "folder owned by an installed app is not flagged");

            var forcedRule = new PathRule
            {
                Id = "forced-leftovers", Category = Categories.Leftovers, Name = "Forced", Type = PathRuleType.Leftovers,
                Target = root, Risk = RiskLevel.Safe, DefaultOn = true, DeleteRoot = true
            };
            var forcedCtx = new ScanContext
            {
                Rules = new RuleSet(),
                SelectedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { drive },
                CancellationToken = CancellationToken.None
            };
            Check(LeftoverScanner.Scan(forcedRule, forcedCtx, index).Count == 0, "leftover scan refuses a rule that is selected by default");

            var res = new CleanEngine(Path.Combine(root, "backups")).Clean(new[] { item }, null, CancellationToken.None, isAdmin: false);
            Check(res.ItemsCleaned == 1 && !Directory.Exists(gone), "optional leftover cleanup removes the leftover folder");
            Check(Directory.Exists(keep) && Directory.Exists(system) && Directory.Exists(unknown) && Directory.Exists(protectedFolder) && Directory.Exists(ownedApp) && File.Exists(sensitiveFile), "other folders stay in place");
        }
        finally
        {
            SafeDelete(root);
        }
    }

    private static void TestDriverParser()
    {
        var sample = "Microsoft PnP Utility\r\n\r\n" +
            "Published Name:     oem20.inf\r\nOriginal Name:      acme_audio.inf\r\nProvider Name:      Acme Audio Inc.\r\nClass Name:         MEDIA\r\nClass GUID:         {4d36e96c-e325-11ce-bfc1-08002be10318}\r\nDriver Version:     05/14/2024 3.2.0.10\r\nSigner Name:        Microsoft Windows Hardware Compatibility Publisher\r\n\r\n" +
            "Published Name:     oem11.inf\r\nOriginal Name:      acme_audio.inf\r\nProvider Name:      Acme Audio Inc.\r\nClass Name:         MEDIA\r\nClass GUID:         {4d36e96c-e325-11ce-bfc1-08002be10318}\r\nDriver Version:     06/02/2022 3.1.9.2\r\nSigner Name:        Microsoft Windows Hardware Compatibility Publisher\r\n\r\n" +
            "Published Name:     oem05.inf\r\nOriginal Name:      other_cam.inf\r\nProvider Name:      Other Cam\r\nClass Name:         Camera\r\nClass GUID:         {ca3e7ab9-b4c3-4ae6-8251-579ef933890f}\r\nDriver Version:     01/20/2023 1.0.0.5\r\nSigner Name:        Microsoft Windows Hardware Compatibility Publisher\r\n";
        var packages = DriverScanner.ParseEnumOutput(sample);
        Check(packages.Count == 3, $"3 driver blocks parsed, got {packages.Count}");
        var old = packages.FirstOrDefault(p => p.PublishedName == "oem11.inf");
        Check(old != null && old.OriginalName == "acme_audio.inf" && old.VersionText == "3.1.9.2" && old.Provider == "Acme Audio Inc.", "old driver fields parsed");
        Check(old?.Version != null && VersionUtil.Compare(old.Version, new Version(3, 2, 0, 10)) < 0, "driver version compare");
        Check(old?.Date != null && old.Date.Value.Month == 6 && old.Date.Value.Year == 2022, "driver date parsed");
    }

    private static InstalledApp MakeApp(string name, string version)
    {
        var tokens = InstallerMatcher.NormalizeTokens(name);
        return new InstalledApp
        {
            DisplayName = name,
            DisplayVersion = version,
            Version = VersionUtil.ParseLoose(version) ?? new Version(0, 0, 0, 0),
            Tokens = tokens,
            Normalized = string.Join(" ", tokens)
        };
    }

    private static void TestInstallerMatching()
    {
        var aliases = RuleLoader.Load(RulesDir).Aliases.Select(InstallerMatcher.NormalizeAlias).Where(a => a != null).Cast<NormalizedAlias>().ToList();
        var apps = new List<InstalledApp>
        {
            MakeApp("Mozilla Firefox", "132.0"), MakeApp("VLC media player", "3.0.21"), MakeApp("Node.js", "22.12.0"),
            MakeApp("Microsoft Visual Studio Code", "1.96.0"), MakeApp("PowerToys (Preview) x64", "0.86.0"),
            MakeApp("GitHub Desktop", "3.4.5"), MakeApp("Python 3.13.1 (64-bit)", "3.13.1"), MakeApp("Git", "2.47.1"),
            MakeApp("7-Zip 24.09 (x64)", "24.09"), MakeApp("Docker Desktop", "4.37.0"), MakeApp("Microsoft Teams", "24295.1.0"),
            MakeApp("Google Chrome", "131.0.6778.86"), MakeApp("IntelliJ IDEA Community Edition 2024.3", "2024.3"),
            MakeApp("Notion", "4.2.0"), MakeApp("MyApp", "2.0"), MakeApp("Microsoft Edge", "131.0.2903.86")
        };

        void Older(string file, string expectedApp, bool expectOlder = true)
        {
            var parsed = InstallerMatcher.ParseInstallerName(file);
            Check(parsed.Success, $"parse installer name: {file}");
            if (!parsed.Success) return;
            var match = InstallerMatcher.FindMatch(parsed, apps, aliases);
            Check(match != null && match.DisplayName == expectedApp, $"match {file} -> {expectedApp} (got {match?.DisplayName ?? "none"}, base '{parsed.NormalizedBase}')");
            if (match != null)
            {
                bool older = VersionUtil.Compare(parsed.Version, match.Version) < 0;
                Check(older == expectOlder, $"older check for {file}: expected {expectOlder}, got {older}");
            }
        }

        Older("Firefox Setup 131.0.exe", "Mozilla Firefox");
        Older("Firefox Setup 132.0.exe", "Mozilla Firefox", expectOlder: false);
        Older("vlc-3.0.20-win64.msi", "VLC media player");
        Older("node-v22.11.0-x64.msi", "Node.js");
        Older("VSCodeUserSetup-x64-1.95.3.exe", "Microsoft Visual Studio Code");
        Older("PowerToysUserSetup-0.85.1-x64.exe", "PowerToys (Preview) x64");
        Older("GitHubDesktopSetup-x64-3.4.3.exe", "GitHub Desktop");
        Older("python-3.12.5-amd64.exe", "Python 3.13.1 (64-bit)");
        Older("Git-2.47.0-64-bit.exe", "Git");
        Older("ideaIC-2024.2.1.exe", "IntelliJ IDEA Community Edition 2024.3");
        Older("Notion-4.1.0.exe", "Notion");
        Older("msedge_131.0.2800.10.exe", "Microsoft Edge");
        Older("MyApp-1.5.0-setup.exe", "MyApp");
        Older("MyApp-2.0.0-setup.exe", "MyApp", expectOlder: false);

        var noVersion = InstallerMatcher.ParseInstallerName("Docker Desktop Installer.exe");
        Check(!noVersion.Success, "installer without version is skipped");
        var unknown = InstallerMatcher.ParseInstallerName("UnknownWidget-1.0.0.exe");
        Check(unknown.Success && InstallerMatcher.FindMatch(unknown, apps, aliases) == null, "unknown installer does not match");
    }

    private static void TestPathScanAndCleanup()
    {
        var root = NewTempDir("files");
        try
        {
            var cache = Path.Combine(root, "cache");
            var sub = Path.Combine(cache, "sub");
            Directory.CreateDirectory(sub);
            var oldFile = Path.Combine(cache, "old.bin");
            var oldFile2 = Path.Combine(sub, "old2.bin");
            var lockedFile = Path.Combine(cache, "locked.bin");
            var newFile = Path.Combine(cache, "new.bin");
            File.WriteAllBytes(oldFile, new byte[4096]);
            File.WriteAllBytes(oldFile2, new byte[2048]);
            File.WriteAllBytes(lockedFile, new byte[1024]);
            File.WriteAllBytes(newFile, new byte[512]);
            var oldTime = DateTime.UtcNow.AddHours(-48);
            File.SetLastWriteTimeUtc(oldFile, oldTime);
            File.SetLastWriteTimeUtc(oldFile2, oldTime);
            File.SetLastWriteTimeUtc(lockedFile, oldTime);

            var drive = PathUtil.Normalize(Path.GetPathRoot(root)!);
            var rule = new PathRule
            {
                Id = "test-cache", Category = Categories.AiCache, Name = "Test cache", Type = PathRuleType.Directory,
                Target = cache, Risk = RiskLevel.Safe, DefaultOn = true, MinAgeHours = 24
            };
            var ctx = new ScanContext
            {
                Rules = new RuleSet(),
                SelectedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { drive },
                CancellationToken = CancellationToken.None
            };
            var items = PathScanner.ScanDirectoryRule(rule, ctx);
            Check(items.Count == 1, $"one cache item found, got {items.Count}");
            if (items.Count == 0) return;
            var item = items[0];
            Check(item.FileCount == 3, $"age filter selected 3 of 4 files, got {item.FileCount}");
            Check(item.Bytes == 4096 + 2048 + 1024, $"bytes correct, got {item.Bytes}");
            Check(item.Selected, "safe item is selected by default");
            Check(File.Exists(oldFile) && File.Exists(newFile), "pre-clean sanity");

            // A second rule targeting the same folder must not double count.
            var again = PathScanner.ScanDirectoryRule(rule, ctx);
            Check(again.Count == 0, "claimed folder is skipped by later rules");

            using (var lockStream = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var backupDir = Path.Combine(root, "backups");
                var result = new CleanEngine(backupDir).Clean(new[] { item }, null, CancellationToken.None, isAdmin: false);
                Check(result.BytesFreed == 4096 + 2048, $"freed bytes exclude locked file, got {result.BytesFreed}");
                Check(result.FilesDeleted == 2, $"deleted 2 files, got {result.FilesDeleted}");
                Check(result.FilesSkipped == 1, $"skipped locked file, got {result.FilesSkipped}");
                Check(result.ItemsPartial == 1, "locked file makes the item partial");
                Check(!File.Exists(oldFile) && !File.Exists(oldFile2), "old files were deleted");
                Check(File.Exists(newFile), "newer file was preserved by the age rule");
                Check(File.Exists(lockedFile), "locked file was preserved");
                Check(result.ItemResults[0].Outcome == ItemOutcome.Partial, "partial outcome");
                Check(result.ManifestPath != null && File.Exists(result.ManifestPath), "cleanup manifest written");
            }

            // DeleteRoot removes the root folder when everything inside is removable.
            var deleteRoot = Path.Combine(root, "old-windows");
            Directory.CreateDirectory(Path.Combine(deleteRoot, "inner"));
            File.WriteAllBytes(Path.Combine(deleteRoot, "a.bin"), new byte[100]);
            File.WriteAllBytes(Path.Combine(deleteRoot, "inner", "b.bin"), new byte[200]);
            var rule2 = new PathRule { Id = "test-root", Category = Categories.WindowsUpdate, Name = "Test root", Type = PathRuleType.Directory, Target = deleteRoot, Risk = RiskLevel.Caution, DefaultOn = false, DeleteRoot = true };
            var ctx2 = new ScanContext { Rules = new RuleSet(), SelectedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { drive }, CancellationToken = CancellationToken.None };
            var rootItems = PathScanner.ScanDirectoryRule(rule2, ctx2);
            Check(rootItems.Count == 1 && !rootItems[0].Selected, "caution delete-root item is not selected by default");
            if (rootItems.Count == 1)
            {
                var res = new CleanEngine(Path.Combine(root, "backups")).Clean(rootItems, null, CancellationToken.None, isAdmin: false);
                Check(res.ItemsCleaned == 1 && res.BytesFreed == 300, "delete-root item cleaned");
                Check(!Directory.Exists(deleteRoot), "root folder removed");
            }

            Check(PathUtil.IsProtectedRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "user profile is protected");
            Check(PathUtil.IsProtectedRoot(@"C:\"), "drive root is protected");
            Check(!PathUtil.IsProtectedRoot(root), "temp test folder is not protected");
        }
        finally
        {
            SafeDelete(root);
        }
    }

    private static string TestRegistryRoot(out RegistryKey baseKey)
    {
        baseKey = RegistryPathParser.OpenBase(RegistryHive.CurrentUser);
        return "Software\\WinSweepSelfTest_" + Guid.NewGuid().ToString("N");
    }

    private static void TestRegistryScanner()
    {
        var subRoot = TestRegistryRoot(out var baseKey);
        var tempRoot = NewTempDir("regscan");
        try
        {
            using (baseKey)
            {
                var existingExe = Path.Combine(tempRoot, "present.exe");
                File.WriteAllBytes(existingExe, new byte[16]);

                // Stale App Paths.
                var appPaths = subRoot + "\\AppPaths";
                using (var k = baseKey.CreateSubKey(appPaths + "\\Missing.exe")) k.SetValue("", @"C:\WinSweep_NoSuchFolder\missing.exe");
                using (var k = baseKey.CreateSubKey(appPaths + "\\Present.exe")) k.SetValue("", existingExe);
                var ctx = NewRegistryContext();
                var stale = RegistryScanner.Scan(new RegistryRule { Id = "t", Category = Categories.Registry, Name = "Stale App Paths", Type = RegistryRuleType.StaleAppPaths, Path = "HKCU\\" + appPaths, Risk = RiskLevel.Review, DefaultOn = false }, ctx);
                Check(stale.Count == 1 && stale[0].Name.StartsWith("Missing.exe"), $"one stale App Path found, got {stale.Count}");
                Check(stale.Count == 1 && stale[0].RegistrySubKey == appPaths + "\\Missing.exe", "stale App Path subkey recorded");

                // Orphaned uninstall entries.
                var uninstall = subRoot + "\\Uninstall";
                using (var k = baseKey.CreateSubKey(uninstall + "\\GoneApp"))
                {
                    k.SetValue("DisplayName", "Gone App");
                    k.SetValue("DisplayVersion", "1.0");
                    k.SetValue("UninstallString", "\"C:\\WinSweep_NoSuchFolder\\unins000.exe\" /SILENT");
                }
                using (var k = baseKey.CreateSubKey(uninstall + "\\StillHere"))
                {
                    k.SetValue("DisplayName", "Still Here");
                    k.SetValue("UninstallString", $"\"{existingExe}\" /SILENT");
                }
                using (var k = baseKey.CreateSubKey(uninstall + "\\MsiApp"))
                {
                    k.SetValue("DisplayName", "MSI App");
                    k.SetValue("UninstallString", "MsiExec.exe /X{12345678-1234-1234-1234-123456789012}");
                }
                using (var k = baseKey.CreateSubKey(uninstall + "\\SystemThing"))
                {
                    k.SetValue("DisplayName", "System Thing");
                    k.SetValue("SystemComponent", 1, RegistryValueKind.DWord);
                    k.SetValue("UninstallString", "\"C:\\WinSweep_NoSuchFolder\\unins000.exe\"");
                }
                using (var k = baseKey.CreateSubKey(uninstall + "\\{12345678-1234-1234-1234-123456789012}"))
                {
                    k.SetValue("DisplayName", "Paint.NET");
                    k.SetValue("Publisher", "dotPDN LLC");
                    k.SetValue("WindowsInstaller", 1, RegistryValueKind.DWord);
                    k.SetValue("UninstallString", "MsiExec.exe /X{12345678-1234-1234-1234-123456789012}");
                }
                var installedIndex = InstalledSoftwareIndex.Load(null, new[] { "HKCU\\" + uninstall });
                Check(installedIndex.IsLikelyInstalled("paint.net"), "app installed by an MSI package is seen as installed");
                Check(installedIndex.IsLikelyInstalled("MSI App"), "MSI entry display names are indexed");
                var orphans = RegistryScanner.Scan(new RegistryRule { Id = "o", Category = Categories.Registry, Name = "Orphan uninstall", Type = RegistryRuleType.OrphanUninstall, Path = "HKCU\\" + uninstall, Risk = RiskLevel.Review, DefaultOn = false }, NewRegistryContext());
                Check(orphans.Count == 1 && orphans[0].Name.StartsWith("Gone App"), $"one orphan uninstall entry found, got {orphans.Count}: {string.Join(", ", orphans.Select(i => i.Name))}");

                // Stale MuiCache names.
                var mui = subRoot + "\\MuiCache";
                using (var k = baseKey.CreateSubKey(mui))
                {
                    k.SetValue(@"C:\WinSweep_NoSuchFolder\ghost.exe.FriendlyAppName", "Ghost");
                    k.SetValue(existingExe + ".FriendlyAppName", "Present");
                }
                var muiItems = RegistryScanner.Scan(new RegistryRule { Id = "m", Category = Categories.Registry, Name = "MuiCache", Type = RegistryRuleType.StaleMuiCache, Path = "HKCU\\" + mui, Risk = RiskLevel.Safe, DefaultOn = true }, NewRegistryContext());
                Check(muiItems.Count == 1 && muiItems[0].ValueNames != null && muiItems[0].ValueNames!.Count == 1 && muiItems[0].ValueNames![0].Contains("ghost.exe"), "only the stale MuiCache value is found");

                // Values rule.
                var valuesKey = subRoot + "\\ValuesDemo";
                using (var k = baseKey.CreateSubKey(valuesKey))
                {
                    k.SetValue("Alpha", "a");
                    k.SetValue("Beta", "b");
                    k.SetValue("Keep", "k");
                }
                var valueItems = RegistryScanner.Scan(new RegistryRule { Id = "v", Category = Categories.Registry, Name = "Values", Type = RegistryRuleType.Values, Path = "HKCU\\" + valuesKey, Risk = RiskLevel.Review, DefaultOn = false, ProtectedValues = "Keep" }, NewRegistryContext());
                Check(valueItems.Count == 1 && valueItems[0].ValueNames!.Count == 2 && !valueItems[0].ValueNames!.Contains("Keep"), "protected registry value is excluded");

                // Legacy MuiCache (value name is the executable path).
                var legacyMui = subRoot + "\\LegacyMui";
                using (var k = baseKey.CreateSubKey(legacyMui))
                {
                    k.SetValue(existingExe, "Present app");
                    k.SetValue(@"C:\WinSweep_NoSuchFolder\legacy_ghost.exe", "Ghost app");
                    k.SetValue("NotAPath", "Other");
                }
                var legacyItems = RegistryScanner.Scan(new RegistryRule { Id = "lm", Category = Categories.Registry, Name = "Legacy MuiCache", Type = RegistryRuleType.StaleMuiCache, Path = "HKCU\\" + legacyMui, Risk = RiskLevel.Review, DefaultOn = false }, new ScanContext { Rules = new RuleSet(), SelectedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { PathUtil.Normalize(AppPaths.SystemDriveRoot) }, CancellationToken = CancellationToken.None });
                Check(legacyItems.Count == 1 && legacyItems[0].ValueNames!.Count == 1 && legacyItems[0].ValueNames![0].Contains("legacy_ghost.exe"), "legacy MuiCache stale value found");

                // Orphan software keys for uninstalled apps (knowledge-base driven).
                var orphanRoot = subRoot + "\\OrphanScan";
                using (var k = baseKey.CreateSubKey(orphanRoot + "\\KeepMe")) k.SetValue("x", "1");
                using (var k = baseKey.CreateSubKey(orphanRoot + "\\GoneApp")) k.SetValue("x", "1");
                using (var k = baseKey.CreateSubKey(orphanRoot + "\\Microsoft")) k.SetValue("x", "1");
                using (var k = baseKey.CreateSubKey(orphanRoot + "\\MysteryKey")) k.SetValue("x", "1");
                var software = InstalledSoftwareIndex.FromApps(("KeepMe App", "KeepMe Corp", (string?)null));
                var orphanCtx = new ScanContext
                {
                    Rules = new RuleSet
                    {
                        LeftoverRules = new List<LeftoverRule>
                        {
                            new() { Id = "p-ms", Name = "Microsoft", Scope = LeftoverScope.Any, Action = LeftoverAction.Protect },
                            new() { Id = "c-gone", Name = "GoneApp", Scope = LeftoverScope.Registry, Action = LeftoverAction.Candidate, Owner = "GoneApp" },
                            new() { Id = "c-keep", Name = "KeepMe", Scope = LeftoverScope.Registry, Action = LeftoverAction.Candidate, Owner = "KeepMe App" }
                        }
                    },
                    SelectedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { PathUtil.Normalize(AppPaths.SystemDriveRoot) },
                    CancellationToken = CancellationToken.None
                };
                var orphanItems = RegistryScanner.Scan(new RegistryRule { Id = "os", Category = Categories.Leftovers, Name = "Orphan software", Type = RegistryRuleType.OrphanSoftware, Path = "HKCU\\" + orphanRoot, Risk = RiskLevel.Caution, DefaultOn = false }, orphanCtx, software);
                Check(orphanItems.Count == 1 && orphanItems[0].Name == "GoneApp (uninstalled app key)", $"one orphan software key found, got {orphanItems.Count}: {string.Join(", ", orphanItems.Select(i => i.Name))}");
                Check(orphanItems.Count == 1 && !orphanItems[0].Selected && orphanItems[0].Kind == ItemKind.RegistryKey && orphanItems[0].RegistrySubKey.EndsWith("\\GoneApp", StringComparison.OrdinalIgnoreCase), "orphan software item is a Caution registry key item");

                // Stale path values (value name is a program path).
                var pathValuesKey = subRoot + "\\PathValuesDemo";
                using (var k = baseKey.CreateSubKey(pathValuesKey))
                {
                    k.SetValue(existingExe, "present");
                    k.SetValue(@"C:\WinSweep_NoSuchFolder\ghostpath.exe", "ghost");
                    k.SetValue("NotAPath", "other");
                }
                var pathValueItems = RegistryScanner.Scan(new RegistryRule { Id = "spv", Category = Categories.Registry, Name = "Stale paths", Type = RegistryRuleType.StalePathValues, Path = "HKCU\\" + pathValuesKey, Risk = RiskLevel.Review, DefaultOn = false }, NewRegistryContext());
                Check(pathValueItems.Count == 1 && pathValueItems[0].ValueNames!.Count == 1 && pathValueItems[0].ValueNames![0].Contains("ghostpath.exe"), "only the stale path value is found");

                // Stale executable child keys.
                var exeKeysRoot = subRoot + "\\ExeKeysDemo";
                using (var k = baseKey.CreateSubKey(exeKeysRoot + "\\GoneChild")) k.SetValue("ExecutablePath", @"C:\WinSweep_NoSuchFolder\child.exe");
                using (var k = baseKey.CreateSubKey(exeKeysRoot + "\\LiveChild")) k.SetValue("ExecutablePath", existingExe);
                var exeKeyItems = RegistryScanner.Scan(new RegistryRule { Id = "sek", Category = Categories.Registry, Name = "Stale program keys", Type = RegistryRuleType.StaleExeKeys, Path = "HKCU\\" + exeKeysRoot, Risk = RiskLevel.Review, DefaultOn = false }, NewRegistryContext());
                Check(exeKeyItems.Count == 1 && exeKeyItems[0].Name.StartsWith("GoneChild"), $"one stale executable key found, got {exeKeyItems.Count}");

                // Stale startup (Run) values.
                var runKey = subRoot + "\\RunDemo";
                using (var k = baseKey.CreateSubKey(runKey))
                {
                    k.SetValue("GoneRun", "\"C:\\WinSweep_NoSuchFolder\\gone.exe\" --minimized");
                    k.SetValue("LiveRun", $"\"{existingExe}\"");
                    k.SetValue("RelativeRun", "rundll32.exe app.dll");
                    k.SetValue("UncRun", "\"\\\\server\\share\\app.exe\"");
                }
                var runItems = RegistryScanner.Scan(new RegistryRule { Id = "sr", Category = Categories.Registry, Name = "Stale startup", Type = RegistryRuleType.StaleRun, Path = "HKCU\\" + runKey, Risk = RiskLevel.Review, DefaultOn = false }, NewRegistryContext());
                Check(runItems.Count == 1 && runItems[0].ValueNames!.Count == 1 && runItems[0].ValueNames![0] == "GoneRun", "only the stale local startup value is found");
                Check(!RegistryScanner.IsMissingLocalPath(@"Q:\WinSweep_NoSuchFolder\ghost.exe"), "missing path on an unavailable drive is not flagged");
                Check(!RegistryScanner.IsMissingLocalPath(@"\\server\share\ghost.exe"), "UNC path is not treated as missing");
            }
        }
        finally
        {
            try { using var b = RegistryPathParser.OpenBase(RegistryHive.CurrentUser); b.DeleteSubKeyTree(subRoot, false); } catch { }
            SafeDelete(tempRoot);
        }
    }

    private static ScanContext NewRegistryContext() => new()
    {
        Rules = new RuleSet(),
        SelectedDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { PathUtil.Normalize(AppPaths.SystemDriveRoot) },
        CancellationToken = CancellationToken.None
    };

    private static void TestRegistryBackupCleanRestore()
    {
        var subRoot = TestRegistryRoot(out var baseKey);
        var tempRoot = NewTempDir("regclean");
        try
        {
            using (baseKey)
            {
                var demo = subRoot + "\\BackupDemo";
                using (var k = baseKey.CreateSubKey(demo))
                {
                    k.SetValue("", "default text");
                    k.SetValue("StringVal", "hello \"quoted\" \\ path");
                    k.SetValue("DwordVal", unchecked((int)0xDEADBEEF), RegistryValueKind.DWord);
                    k.SetValue("QwordVal", unchecked((long)0x1122334455667788), RegistryValueKind.QWord);
                    k.SetValue("ExpandVal", @"%TEMP%\demo", RegistryValueKind.ExpandString);
                    k.SetValue("MultiVal", new[] { "one", "two" }, RegistryValueKind.MultiString);
                    k.SetValue("BinaryVal", new byte[] { 0, 1, 2, 255 }, RegistryValueKind.Binary);
                }
                using (var child = baseKey.CreateSubKey(demo + "\\Child")) child.SetValue("ChildVal", "inside child");

                var item = new CleanItem
                {
                    Id = "reg1", RuleId = "test", Category = Categories.Registry, Name = "BackupDemo", Kind = ItemKind.RegistryKey,
                    RegistryHive = "HKCU", RegistrySubKey = demo, Risk = RiskLevel.Review, Selected = true
                };
                var backupDir = Path.Combine(tempRoot, "backups");
                var result = new CleanEngine(backupDir).Clean(new[] { item }, null, CancellationToken.None, isAdmin: false);

                Check(result.RegistryBackupPath != null && File.Exists(result.RegistryBackupPath), "registry backup file exists");
                Check(result.RegistryKeysRemoved == 1 && result.ItemsCleaned == 1, "registry key removed after backup");
                Check(result.ManifestPath != null && File.Exists(result.ManifestPath), "manifest exists for registry cleanup");
                using (var gone = baseKey.OpenSubKey(demo)) Check(gone == null, "key is gone after clean");

                if (result.RegistryBackupPath != null)
                {
                    var bytes = File.ReadAllBytes(result.RegistryBackupPath);
                    Check(bytes.Length > 4 && bytes[0] == 0xFF && bytes[1] == 0xFE, "backup is UTF-16LE with BOM");
                    var regExe = Path.Combine(AppPaths.WindowsDir, "System32", "reg.exe");
                    var import = ProcessRunner.Run(regExe, $"import \"{result.RegistryBackupPath}\"", 30_000, CancellationToken.None);
                    Check(import.ExitCode == 0, "reg import restored the backup: " + import.CombinedOutput);

                    using var restored = baseKey.OpenSubKey(demo);
                    Check(restored != null, "restored key exists");
                    if (restored != null)
                    {
                        Check((restored.GetValue("") as string) == "default text", "default value restored");
                        Check((restored.GetValue("StringVal") as string) == "hello \"quoted\" \\ path", "string value restored");
                        Check(restored.GetValue("DwordVal") is int d && d == unchecked((int)0xDEADBEEF), "dword restored");
                        Check(restored.GetValue("QwordVal") is long q && q == unchecked((long)0x1122334455667788), "qword restored");
                        Check((restored.GetValue("ExpandVal", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string) == @"%TEMP%\demo", "expand string restored");
                        Check(restored.GetValue("MultiVal") is string[] m && m.SequenceEqual(new[] { "one", "two" }), "multi string restored");
                        Check(restored.GetValue("BinaryVal") is byte[] b && b.SequenceEqual(new byte[] { 0, 1, 2, 255 }), "binary restored");
                        using var child = restored.OpenSubKey("Child");
                        Check((child?.GetValue("ChildVal") as string) == "inside child", "subkey restored");
                    }
                }
            }
        }
        finally
        {
            try { using var b = RegistryPathParser.OpenBase(RegistryHive.CurrentUser); b.DeleteSubKeyTree(subRoot, false); } catch { }
            SafeDelete(tempRoot);
        }
    }

    private static void TestRegistryValueCleanup()
    {
        var subRoot = TestRegistryRoot(out var baseKey);
        var tempRoot = NewTempDir("regvalues");
        try
        {
            using (baseKey)
            {
                var keyPath = subRoot + "\\ValuesDemo";
                using (var k = baseKey.CreateSubKey(keyPath))
                {
                    k.SetValue("Keep", "keep me");
                    k.SetValue("Stale1", "one");
                    k.SetValue("Stale2", "two");
                }
                var item = new CleanItem
                {
                    Id = "vals1", RuleId = "test", Category = Categories.Registry, Name = "ValuesDemo values", Kind = ItemKind.RegistryValues,
                    RegistryHive = "HKCU", RegistrySubKey = keyPath, ValueNames = new List<string> { "Stale1", "Stale2" }, EntryCount = 2,
                    Risk = RiskLevel.Review, Selected = true
                };
                var result = new CleanEngine(Path.Combine(tempRoot, "backups")).Clean(new[] { item }, null, CancellationToken.None, isAdmin: false);
                Check(result.RegistryValuesRemoved == 2 && result.ItemsCleaned == 1, "two registry values removed");
                Check(result.RegistryBackupPath != null && File.Exists(result.RegistryBackupPath), "value cleanup wrote a backup");
                using var k2 = baseKey.OpenSubKey(keyPath);
                Check(k2 != null, "key still exists after value cleanup");
                Check(k2?.GetValue("Keep") as string == "keep me", "unselected value preserved");
                Check(k2?.GetValue("Stale1") == null && k2?.GetValue("Stale2") == null, "selected values removed");

                if (result.RegistryBackupPath != null)
                {
                    var regExe = Path.Combine(AppPaths.WindowsDir, "System32", "reg.exe");
                    var import = ProcessRunner.Run(regExe, $"import \"{result.RegistryBackupPath}\"", 30_000, CancellationToken.None);
                    Check(import.ExitCode == 0, "value backup re-imported");
                    using var restored = baseKey.OpenSubKey(keyPath);
                    Check(restored?.GetValue("Stale1") as string == "one" && restored?.GetValue("Stale2") as string == "two", "removed values restored from backup");
                }
            }
        }
        finally
        {
            try { using var b = RegistryPathParser.OpenBase(RegistryHive.CurrentUser); b.DeleteSubKeyTree(subRoot, false); } catch { }
            SafeDelete(tempRoot);
        }
    }

    private static void TestRegistryBackupGate()
    {
        var subRoot = TestRegistryRoot(out var baseKey);
        var tempRoot = NewTempDir("reggate");
        try
        {
            using (baseKey)
            {
                var keyPath = subRoot + "\\GateDemo";
                using (var k = baseKey.CreateSubKey(keyPath)) k.SetValue("Value", "must survive");
                var item = new CleanItem
                {
                    Id = "gate1", RuleId = "test", Category = Categories.Registry, Name = "GateDemo", Kind = ItemKind.RegistryKey,
                    RegistryHive = "HKCU", RegistrySubKey = keyPath, Risk = RiskLevel.Review, Selected = true
                };
                // Point the backup folder at an existing file, so the backup cannot be created.
                var notAFolder = Path.Combine(tempRoot, "blocked");
                File.WriteAllText(notAFolder, "x");
                var result = new CleanEngine(notAFolder).Clean(new[] { item }, null, CancellationToken.None, isAdmin: false);
                Check(result.RegistryBackupPath == null, "backup failed as intended");
                Check(result.ItemResults.Count == 1 && result.ItemResults[0].Outcome == ItemOutcome.NotBackedUp, $"outcome is NotBackedUp, got {result.ItemResults.FirstOrDefault()?.Outcome}");
                Check(result.RegistryKeysRemoved == 0, "no key removed without a backup");
                using var still = baseKey.OpenSubKey(keyPath);
                Check(still?.GetValue("Value") as string == "must survive", "registry key and value are unchanged when backup fails");
            }
        }
        finally
        {
            try { using var b = RegistryPathParser.OpenBase(RegistryHive.CurrentUser); b.DeleteSubKeyTree(subRoot, false); } catch { }
            SafeDelete(tempRoot);
        }
    }

    private static void TestUpdates()
    {
        var hex = new string('a', 64);
        var manifest = UpdateService.ParseManifest(
            "{\"version\":\"v1.2.0\",\"installerUrl\":\"https://example.com/WinSweep-Setup-1.2.0.exe\",\"installerSha256\":\"" + hex + "\",\"portableUrl\":\"https://example.com/WinSweep-Portable-1.2.0.zip\"}");
        Check(manifest != null && manifest.Version == "1.2.0", "manifest version parses and drops the leading v");
        Check(manifest?.InstallerUrl == "https://example.com/WinSweep-Setup-1.2.0.exe" && manifest?.PortableUrl == "https://example.com/WinSweep-Portable-1.2.0.zip", "manifest download links parse");
        Check(manifest != null && UpdateService.IsSha256Hex(manifest.InstallerSha256), "manifest checksum is accepted");
        Check(UpdateService.ParseManifest("{not json") == null, "broken manifest JSON is rejected");
        Check(UpdateService.ParseManifest("{\"version\":\"abc\"}") == null, "non-version manifest is rejected");
        Check(UpdateService.ParseManifest("") == null, "empty manifest is rejected");
        Check(UpdateService.ParseManifest("{\"version\":\"1.2.0\",\"installerUrl\":\"http://example.com/setup.exe\"}")?.Version == "1.2.0", "plain HTTP URL parses but is blocked by IsHttpsUrl");
        Check(UpdateService.IsHttpsUrl("https://winsweep.vercel.app/api/update"), "HTTPS feed URL is allowed");
        Check(!UpdateService.IsHttpsUrl("http://winsweep.vercel.app/api/update"), "HTTP feed URL is rejected");
        Check(!UpdateService.IsHttpsUrl("file:///C:/setup.exe"), "file URL is rejected");
        Check(!UpdateService.IsHttpsUrl(null), "empty URL is rejected");

        Check(UpdateService.IsNewer("1.1.0", "1.2.0"), "1.2.0 is newer than 1.1.0");
        Check(UpdateService.IsNewer("1.1.0", "1.1.0.1"), "1.1.0.1 is newer than 1.1.0");
        Check(!UpdateService.IsNewer("1.1.0", "1.1.0"), "same version is not newer");
        Check(!UpdateService.IsNewer("1.2.0", "1.1.9"), "older version is not newer");
        Check(!UpdateService.IsNewer("1.1.0", "bad"), "invalid latest version is not newer");
        Check(!UpdateService.IsNewer("", "1.2.0"), "empty current version is not newer");

        Check(UpdateService.IsSha256Hex(hex), "64 hex characters are a valid SHA-256");
        Check(UpdateService.IsSha256Hex("sha256:" + hex.ToUpperInvariant()), "sha256: prefix and upper case are accepted");
        Check(!UpdateService.IsSha256Hex("abc"), "short checksum is rejected");
        Check(!UpdateService.IsSha256Hex(new string('z', 64)), "non-hex checksum is rejected");
        Check(!UpdateService.IsSha256Hex(null), "missing checksum is rejected");

        var root = NewTempDir("updates");
        try
        {
            var file = Path.Combine(root, "fixture.bin");
            File.WriteAllBytes(file, new byte[] { 1, 2, 3, 4 });
            var actual = UpdateService.ComputeSha256(file);
            Check(actual != null && actual.Length == 64 && actual == actual.ToLowerInvariant(), "SHA-256 is 64 lower-case hex characters");
            Check(UpdateService.VerifySha256(file, actual), "matching checksum verifies");
            Check(UpdateService.VerifySha256(file, "sha256:" + actual!.ToUpperInvariant()), "prefixed upper-case checksum verifies");
            Check(!UpdateService.VerifySha256(file, new string('0', 64)), "wrong checksum fails");
            Check(!UpdateService.VerifySha256(file, ""), "empty checksum fails");
            Check(UpdateService.ComputeSha256(Path.Combine(root, "missing.bin")) == null, "missing file has no checksum");
            Check(!UpdateService.VerifySha256(Path.Combine(root, "missing.bin"), actual), "missing file does not verify");

            Check(UpdateService.IsInstalledCopy(Path.Combine(AppPaths.LocalAppData, "Programs", "WinSweep", "WinSweep.exe")), "per-user install folder is detected");
            Check(!UpdateService.IsInstalledCopy(Path.Combine(root, "WinSweep.exe")), "portable folder is not an installed copy");

            var helperInstaller = Path.Combine(root, "WinSweep-Setup-9.9.9.exe");
            var helperApp = Path.Combine(root, "WinSweep.exe");
            var helperCommand = UpdateService.BuildInstallerHelperCommand(helperInstaller, helperApp);
            Check(helperCommand.Contains($"del /f /q \"{helperInstaller}\""), "update helper deletes the downloaded installer");
            Check(helperCommand.Contains(UpdateService.InstallerSilentArgs), "update helper runs the silent installer");
            Check(helperCommand.Contains($"start \"\" \"{helperApp}\""), "update helper restarts the app");
            Check(!helperCommand.Contains("rd "), "update helper does not remove a folder outside Updates");

            var updatesDir = NewTempDir("update-cleanup");
            try
            {
                File.WriteAllBytes(Path.Combine(updatesDir, "WinSweep-Setup-1.2.2.exe"), new byte[] { 1, 2, 3 });
                File.WriteAllBytes(Path.Combine(updatesDir, "WinSweep-Setup-1.2.2.exe.partial"), new byte[] { 4, 5 });
                File.WriteAllText(Path.Combine(updatesDir, "keep.txt"), "stay");
                Check(UpdateService.CleanupDownloadedInstallers(updatesDir) == 2, "cleanup removes the installer and partial download");
                Check(!File.Exists(Path.Combine(updatesDir, "WinSweep-Setup-1.2.2.exe")), "downloaded installer is gone from Updates");
                Check(!File.Exists(Path.Combine(updatesDir, "WinSweep-Setup-1.2.2.exe.partial")), "partial download is gone from Updates");
                Check(File.Exists(Path.Combine(updatesDir, "keep.txt")), "cleanup keeps unrelated files");
                Check(Directory.Exists(updatesDir), "Updates folder stays when it is not empty");
                File.Delete(Path.Combine(updatesDir, "keep.txt"));
                Check(UpdateService.CleanupDownloadedInstallers(updatesDir) == 0, "cleanup on an empty Updates folder deletes nothing");
                Check(!Directory.Exists(updatesDir), "empty Updates folder is removed");
                Check(UpdateService.CleanupDownloadedInstallers(updatesDir) == 0, "cleanup with a missing Updates folder is safe");
            }
            finally { SafeDelete(updatesDir); }

            var settingsPath = Path.Combine(root, "settings.json");
            var defaults = UpdateSettingsStore.Load(settingsPath);
            Check(defaults.AutoUpdate, "auto-update is on by default");
            UpdateSettingsStore.Save(new UpdateSettings { AutoUpdate = false, LastNotifiedVersion = "1.2.0" }, settingsPath);
            var loaded = UpdateSettingsStore.Load(settingsPath);
            Check(!loaded.AutoUpdate && loaded.LastNotifiedVersion == "1.2.0", "update settings round-trip");
            File.WriteAllText(settingsPath, "{not json");
            Check(UpdateSettingsStore.Load(settingsPath).AutoUpdate, "broken settings file falls back to auto-update on");
        }
        finally { SafeDelete(root); }
    }

    private static SchedulerSettings NewSchedulerSettings() => new()
    {
        Enabled = true,
        Trigger = SchedulerTrigger.Interval,
        IntervalMinutes = 60,
        IdleMinutes = 15,
        EnabledAtUtc = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc)
    };

    private static void TestSchedulerPolicy()
    {
        var root = NewTempDir("schedsettings");
        try
        {
            var file = Path.Combine(root, "scheduler.json");
            var defaults = SchedulerSettingsStore.Load(file);
            Check(!defaults.Enabled, "scheduler is off by default");
            Check(defaults.IntervalMinutes == 60 && defaults.IdleMinutes == 15, "default interval and idle values");
            Check(!defaults.RunOnBattery && !defaults.RunInBackground && !defaults.StartWithWindows && !defaults.UseWindowsService, "scheduler extras are off by default");

            var saved = new SchedulerSettings
            {
                Enabled = true, Trigger = SchedulerTrigger.Both, IntervalMinutes = 120, IdleMinutes = 30,
                RunOnBattery = true, RunInBackground = true, StartWithWindows = true, UseWindowsService = true,
                EnabledAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), LastResult = "Cleaned 2 items"
            };
            SchedulerSettingsStore.Save(saved, file);
            var loaded = SchedulerSettingsStore.Load(file);
            Check(loaded.Enabled && loaded.Trigger == SchedulerTrigger.Both, "scheduler trigger round-trip");
            Check(loaded.IntervalMinutes == 120 && loaded.IdleMinutes == 30, "scheduler interval round-trip");
            Check(loaded.RunOnBattery && loaded.RunInBackground && loaded.StartWithWindows && loaded.UseWindowsService, "scheduler options round-trip");
            Check(loaded.LastResult == "Cleaned 2 items", "scheduler last result round-trip");

            var clamped = new SchedulerSettings { IntervalMinutes = 1, IdleMinutes = 0 }.Normalize();
            Check(clamped.IntervalMinutes == SchedulerSettings.MinIntervalMinutes, "short interval is clamped up");
            Check(clamped.IdleMinutes == SchedulerSettings.MinIdleMinutes, "short idle time is clamped up");
            Check(new SchedulerSettings { IntervalMinutes = 99999, IdleMinutes = 99999 }.Normalize() is { IntervalMinutes: SchedulerSettings.MaxIntervalMinutes, IdleMinutes: SchedulerSettings.MaxIdleMinutes }, "long values are clamped down");

            File.WriteAllText(file, "{not json");
            var broken = SchedulerSettingsStore.Load(file);
            Check(!broken.Enabled, "broken scheduler file falls back to off");

            var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
            var interval = NewSchedulerSettings();
            Check(!SchedulerPolicy.IsDue(interval, t0.AddMinutes(59), TimeSpan.Zero, false, null), "interval is not due before the repeat time");
            Check(SchedulerPolicy.IsDue(interval, t0.AddMinutes(60), TimeSpan.Zero, false, null), "interval is due after the repeat time");
            Check(!SchedulerPolicy.IsDue(interval, t0.AddMinutes(120), TimeSpan.Zero, true, null), "battery blocks a run by default");
            interval.RunOnBattery = true;
            Check(SchedulerPolicy.IsDue(interval, t0.AddMinutes(120), TimeSpan.Zero, true, null), "battery allows a run when opted in");
            interval.Enabled = false;
            Check(!SchedulerPolicy.IsDue(interval, t0.AddDays(1), TimeSpan.FromDays(1), false, null), "disabled scheduler is never due");

            var idle = NewSchedulerSettings();
            idle.Trigger = SchedulerTrigger.Idle;
            Check(SchedulerPolicy.IsDue(idle, t0.AddMinutes(5), TimeSpan.FromMinutes(15), false, null), "idle run is due after the idle time");
            Check(!SchedulerPolicy.IsDue(idle, t0.AddMinutes(5), TimeSpan.FromMinutes(10), false, null), "idle run waits for the idle time");
            Check(!SchedulerPolicy.IsDue(idle, t0.AddMinutes(30), TimeSpan.FromMinutes(20), false, t0), "idle run waits the repeat interval after a run");
            Check(SchedulerPolicy.IsDue(idle, t0.AddMinutes(60), TimeSpan.FromMinutes(20), false, t0), "idle run is due again after the repeat interval");
            idle.Trigger = SchedulerTrigger.Both;
            Check(SchedulerPolicy.IsDue(idle, t0.AddMinutes(60), TimeSpan.Zero, false, null), "either trigger runs on the interval even when active");
            idle.Trigger = SchedulerTrigger.Idle;
            idle.LastRunUtc = t0.AddMinutes(55);
            Check(!SchedulerPolicy.IsDue(idle, t0.AddMinutes(60), TimeSpan.FromMinutes(30), false, null), "saved last run is used when no run time is passed");

            Check(StartupRegistration.BuildCommand(@"C:\Apps\WinSweep.exe") == "\"C:\\Apps\\WinSweep.exe\" --background", "sign-in command runs the app in the background");
        }
        finally { SafeDelete(root); }
    }

    private static CleanItem SchedItem(string name, string category, RiskLevel risk, bool defaultSelected, bool needsAdmin = false,
        ItemKind kind = ItemKind.DirectoryContents, bool selected = false) => new()
    {
        Id = name, RuleId = "r-" + name, Name = name, Category = category, Risk = risk, DefaultSelected = defaultSelected,
        Selected = selected, NeedsAdmin = needsAdmin, Kind = kind, Bytes = 100
    };

    private static void TestSchedulerRun()
    {
        var items = new List<CleanItem>
        {
            SchedItem("safe-file", Categories.AiCache, RiskLevel.Safe, true),
            SchedItem("safe-reg", Categories.Registry, RiskLevel.Safe, true, kind: ItemKind.RegistryKey),
            SchedItem("sensitive", Categories.Sensitive, RiskLevel.Safe, true),
            SchedItem("leftover", Categories.Leftovers, RiskLevel.Safe, true),
            SchedItem("history", Categories.AiHistory, RiskLevel.Safe, true),
            SchedItem("caution", Categories.WindowsUpdate, RiskLevel.Caution, true),
            SchedItem("opt-in", Categories.WindowsTemp, RiskLevel.Safe, false),
            SchedItem("admin-item", Categories.WindowsTemp, RiskLevel.Safe, true, needsAdmin: true),
            SchedItem("dism", Categories.WindowsUpdate, RiskLevel.Safe, true, kind: ItemKind.Dism)
        };
        var standard = SchedulerPolicy.SelectItems(items, isAdmin: false, includeRegistry: true);
        Check(standard.Count == 2 && standard.Any(i => i.Name == "safe-file") && standard.Any(i => i.Name == "safe-reg"), $"standard scheduler selects only pre-marked safe items, got {standard.Count}");
        Check(standard.All(i => i.Name != "admin-item" && i.Name != "sensitive" && i.Name != "leftover" && i.Name != "history" && i.Name != "opt-in" && i.Name != "caution" && i.Name != "dism"), "standard scheduler skips admin, sensitive, leftover, history, opt-in, caution and DISM items");
        var fileCopy = standard.First(i => i.Name == "safe-file");
        Check(fileCopy.Selected && !items[0].Selected, "scheduler marks its copy selected and keeps the scan item unchanged");
        var admin = SchedulerPolicy.SelectItems(items, isAdmin: true, includeRegistry: true);
        Check(admin.Count == 3 && admin.Any(i => i.Name == "safe-reg") && admin.Any(i => i.Name == "admin-item"), $"admin scheduler adds pre-marked registry and admin items, got {admin.Count}");
        var service = SchedulerPolicy.SelectItems(items, isAdmin: true, includeRegistry: false);
        Check(service.Count == 2 && service.All(i => i.Kind is not (ItemKind.RegistryKey or ItemKind.RegistryValues)), "service scheduler skips registry items");
        Check(service.All(i => !Categories.IsSensitive(i.Category) && i.Category != Categories.Leftovers && i.Kind != ItemKind.Dism), "scheduler never selects sensitive, leftover or DISM items");

        var root = NewTempDir("schedrun");
        try
        {
            var rulesDir = Path.Combine(root, "rules");
            Directory.CreateDirectory(rulesDir);
            var cache = Path.Combine(root, "cache");
            var keep = Path.Combine(root, "keep");
            var secret = Path.Combine(root, "secret");
            Directory.CreateDirectory(cache);
            Directory.CreateDirectory(keep);
            Directory.CreateDirectory(secret);
            File.WriteAllBytes(Path.Combine(cache, "a.bin"), new byte[2048]);
            File.WriteAllBytes(Path.Combine(keep, "b.bin"), new byte[1024]);
            File.WriteAllBytes(Path.Combine(secret, "c.bin"), new byte[512]);
            var tsv =
                "Id\tCategory\tName\tType\tTarget\tRisk\tDefaultOn\tMinAgeHours\tDeleteRoot\tMaxDepth\tDescription\n" +
                $"sched-safe\t{Categories.AiCache}\tScheduler safe cache\tDirectory\t{cache}\tSafe\ttrue\t0\tfalse\t0\tFixture\n" +
                $"sched-optin\t{Categories.WindowsTemp}\tScheduler opt-in\tDirectory\t{keep}\tSafe\tfalse\t0\tfalse\t0\tFixture\n" +
                $"sched-sensitive\t{Categories.Sensitive}\tScheduler sensitive\tDirectory\t{secret}\tSafe\ttrue\t0\tfalse\t0\tFixture\n";
            File.WriteAllText(Path.Combine(rulesDir, "cleanup-rules.tsv"), tsv);
            var drive = PathUtil.Normalize(Path.GetPathRoot(root)!);
            var backups = Path.Combine(root, "backups");

            var result = SchedulerRunner.RunOnce(rulesDir, backups, new[] { drive }, isAdmin: false, includeRegistry: false, CancellationToken.None);
            Check(result.Success, "scheduled run succeeds: " + result.Summary);
            Check(result.SelectedItems == 1 && result.ItemsCleaned == 1, $"scheduled run cleans one pre-marked item, got selected {result.SelectedItems}, cleaned {result.ItemsCleaned}");
            Check(!File.Exists(Path.Combine(cache, "a.bin")), "pre-marked cache file was cleaned");
            Check(File.Exists(Path.Combine(keep, "b.bin")), "off-by-default item was not cleaned");
            Check(File.Exists(Path.Combine(secret, "c.bin")), "sign-in, license and key item was not cleaned");
            Check(result.Summary.StartsWith("Cleaned 1 item", StringComparison.Ordinal), "scheduler summary is clear: " + result.Summary);
            Check(result.BytesFreed == 2048, $"scheduler reports freed bytes, got {result.BytesFreed}");
        }
        finally { SafeDelete(root); }
    }

    private static void TestServiceScheduler()
    {
        var root = NewTempDir("svcsched");
        try
        {
            Check(!new ServicePointer().IsValid(), "empty service pointer is not valid");
            var pointerFile = Path.Combine(root, "service.json");
            var dataDir = Path.Combine(root, "data");
            var local = Path.Combine(root, "local");
            var roaming = Path.Combine(root, "roaming");
            var profile = Path.Combine(root, "profile");
            Directory.CreateDirectory(dataDir);
            Directory.CreateDirectory(local);
            Directory.CreateDirectory(roaming);
            Directory.CreateDirectory(profile);
            var exeDir = Path.Combine(root, "app");
            Directory.CreateDirectory(exeDir);

            var pointer = new ServicePointer { AppExePath = @"C:\Apps\WinSweep.exe", TargetDataDir = dataDir, TargetLocalAppData = local, TargetRoamingAppData = roaming, TargetUserProfile = profile };
            Check(pointer.IsValid(), "full service pointer is valid");
            ServicePointerStore.Save(pointer, pointerFile);
            var loaded = ServicePointerStore.Load(pointerFile);
            Check(loaded != null && loaded.IsValid() && loaded.TargetDataDir == dataDir, "service pointer round-trip");
            Check(ServicePointerStore.Load(Path.Combine(root, "missing.json")) == null, "missing service pointer loads as null");
            File.WriteAllText(Path.Combine(root, "bad.json"), "{broken");
            Check(ServicePointerStore.Load(Path.Combine(root, "bad.json")) == null, "broken service pointer loads as null");
            Check(!new ServicePointer { TargetDataDir = "relative\\dir", TargetLocalAppData = local, TargetRoamingAppData = roaming, TargetUserProfile = profile }.IsValid(), "relative service pointer paths are rejected");

            var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
            var settings = NewSchedulerSettings();
            settings.UseWindowsService = true;
            SchedulerSettingsStore.Save(settings, Path.Combine(dataDir, "scheduler.json"));
            Check(SchedulerService.Tick(t0.AddMinutes(30), exeDir, pointerFile, onBatteryOverride: false) == null, "service waits for the repeat interval");

            settings.UseWindowsService = false;
            SchedulerSettingsStore.Save(settings, Path.Combine(dataDir, "scheduler.json"));
            Check(SchedulerService.Tick(t0.AddMinutes(60), exeDir, pointerFile, onBatteryOverride: false) == null, "service does nothing when the service option is off");
            settings.UseWindowsService = true;
            settings.Enabled = false;
            SchedulerSettingsStore.Save(settings, Path.Combine(dataDir, "scheduler.json"));
            Check(SchedulerService.Tick(t0.AddMinutes(60), exeDir, pointerFile, onBatteryOverride: false) == null, "service does nothing when the scheduler is off");

            // Due run: synthetic rule in the service target folder, fixture inside this test folder.
            var rulesDir = Path.Combine(dataDir, "Rules");
            Directory.CreateDirectory(rulesDir);
            var fixture = Path.Combine(root, "svc-cache");
            Directory.CreateDirectory(fixture);
            File.WriteAllBytes(Path.Combine(fixture, "d.bin"), new byte[4096]);
            var tsv =
                "Id\tCategory\tName\tType\tTarget\tRisk\tDefaultOn\tMinAgeHours\tDeleteRoot\tMaxDepth\tDescription\n" +
                $"svc-safe\t{Categories.AiCache}\tService safe cache\tDirectory\t{fixture}\tSafe\ttrue\t0\tfalse\t0\tFixture\n";
            File.WriteAllText(Path.Combine(rulesDir, "cleanup-rules.tsv"), tsv);
            settings.Enabled = true;
            settings.LastRunUtc = null;
            SchedulerSettingsStore.Save(settings, Path.Combine(dataDir, "scheduler.json"));

            var drive = PathUtil.Normalize(Path.GetPathRoot(root)!);
            var run = SchedulerService.Tick(t0.AddMinutes(60), exeDir, pointerFile, onBatteryOverride: false, driveRoots: new[] { drive }, isAdminOverride: false, writeServiceLog: false);
            Check(run != null && run.Success, "service runs when due: " + (run?.Summary ?? "null"));
            Check(run != null && run.SelectedItems == 1 && run.ItemsCleaned == 1, $"service cleans the pre-marked item, got {run?.ItemsCleaned}");
            Check(!File.Exists(Path.Combine(fixture, "d.bin")), "service cleaned the pre-marked fixture");
            var state = ServiceStateStore.Load(dataDir);
            Check(state.LastRunUtc == t0.AddMinutes(60) && !string.IsNullOrWhiteSpace(state.LastResult), "service saves its last run state");
            Check(run != null && File.Exists(Path.Combine(dataDir, "Logs", "app.log")), "service writes to the user's app log");
            Check(SchedulerService.Tick(t0.AddMinutes(70), exeDir, pointerFile, onBatteryOverride: false, driveRoots: new[] { drive }, isAdminOverride: false, writeServiceLog: false) == null, "service does not run twice in one interval");
            Check(AppPaths.LocalAppData == Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "user folder override is restored after the service run");
            Check(AppPaths.UserProfile == Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "user profile override is restored after the service run");

            // Protected roots must follow the service target profile, not the LocalSystem profile.
            var realDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var realDocuments = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var targetProfile = Path.Combine(root, "target-profile");
            var targetLocal = Path.Combine(targetProfile, "AppData", "Local");
            var targetRoaming = Path.Combine(targetProfile, "AppData", "Roaming");
            Directory.CreateDirectory(targetLocal);
            Directory.CreateDirectory(targetRoaming);
            Directory.CreateDirectory(Path.Combine(targetProfile, "Desktop"));
            Directory.CreateDirectory(Path.Combine(targetProfile, "Documents"));
            if (!string.IsNullOrEmpty(realDesktop)) Check(PathUtil.IsProtectedRoot(realDesktop), "current user's Desktop is protected outside a service run");
            if (!string.IsNullOrEmpty(realDocuments)) Check(PathUtil.IsProtectedRoot(realDocuments), "current user's Documents is protected outside a service run");
            using (AppPaths.UseUserEnvironment(targetLocal, targetRoaming, targetProfile))
            {
                Check(AppPaths.DesktopDir == Path.Combine(targetProfile, "Desktop"), "desktop folder follows the target profile");
                Check(PathUtil.IsProtectedRoot(Path.Combine(targetProfile, "Desktop")), "target user's Desktop is a protected root in service mode");
                Check(PathUtil.IsProtectedRoot(Path.Combine(targetProfile, "Documents")), "target user's Documents is a protected root in service mode");
                Check(PathUtil.IsProtectedRoot(Path.Combine(targetProfile, "Downloads")), "target user's Downloads is a protected root in service mode");
                Check(PathUtil.IsProtectedRoot(Path.Combine(targetProfile, "OneDrive")), "target user's OneDrive is a protected root in service mode");
                Check(PathUtil.IsProtectedRoot(targetProfile), "target user's profile is a protected root in service mode");
                Check(PathUtil.IsProtectedRoot(targetLocal), "target user's LocalAppData is a protected root in service mode");
                Check(PathUtil.IsProtectedRoot(targetRoaming), "target user's RoamingAppData is a protected root in service mode");
                Check(!PathUtil.IsProtectedRoot(Path.Combine(targetProfile, "Desktop", "Junk")), "a folder inside the target Desktop is not a protected root");
                if (!string.IsNullOrEmpty(realDesktop) && !PathUtil.Normalize(realDesktop).Equals(PathUtil.Normalize(Path.Combine(targetProfile, "Desktop")), StringComparison.OrdinalIgnoreCase))
                    Check(!PathUtil.IsProtectedRoot(realDesktop), "the service process profile Desktop is not treated as the target user's Desktop");
            }
            if (!string.IsNullOrEmpty(realDesktop)) Check(PathUtil.IsProtectedRoot(realDesktop), "current user's Desktop is protected again after the service run");
            if (!string.IsNullOrEmpty(realDocuments)) Check(PathUtil.IsProtectedRoot(realDocuments), "current user's Documents is protected again after the service run");
        }
        finally { SafeDelete(root); }
    }

    private static RuleDatabaseManifest MakeRulesManifest(string sourceDir, string version, bool useSha = true)
    {
        var manifest = new RuleDatabaseManifest { Version = version, Notes = "Fixture", Files = new List<RuleDatabaseFile>() };
        foreach (var name in RuleFiles.All)
        {
            var file = Path.Combine(sourceDir, name);
            var hash = UpdateService.ComputeSha256(file) ?? "";
            manifest.Files.Add(new RuleDatabaseFile
            {
                Name = name,
                Sha256 = useSha ? hash : "not-a-hash",
                Size = File.Exists(file) ? new FileInfo(file).Length : 0,
                Url = "/rules-db/files/" + name
            });
        }
        return manifest;
    }

    private static CleanItem PrefItem(string ruleId, string category, string name, string location,
        ItemKind kind, RiskLevel risk, bool defaultSelected, bool selected, bool needsAdmin = false) => new()
    {
        Id = Guid.NewGuid().ToString("N"), RuleId = ruleId, Category = category, Name = name, Location = location,
        Kind = kind, Risk = risk, DefaultSelected = defaultSelected, Selected = selected, NeedsAdmin = needsAdmin
    };

    private static void TestCleaningSelection()
    {
        var root = NewTempDir("cleaningprefs");
        try
        {
            var file = Path.Combine(root, "cleaning-selection.json");
            var defaults = CleaningSelectionStore.Load(file);
            Check(defaults.Items.Count == 0 && defaults.Drives.Count == 0, "cleaning preferences start empty");

            var a = PrefItem("rule-a", Categories.AiCache, "Cache", "%LOCALAPPDATA%\\A\\cache", ItemKind.DirectoryContents, RiskLevel.Safe, true, true);
            var b = PrefItem("rule-b", Categories.Registry, "Stale key", "HKCU\\Software\\B", ItemKind.RegistryKey, RiskLevel.Review, false, false);
            var admin = PrefItem("rule-admin", Categories.WindowsTemp, "Windows temp", "C:\\Windows\\Temp", ItemKind.DirectoryContents, RiskLevel.Safe, true, true, needsAdmin: true);
            var report = new ScanReport { Items = { a, b, admin } };
            CleaningSelectionStore.Apply(defaults, report, isAdmin: false);
            Check(a.Selected && !b.Selected && !admin.Selected, "rule defaults apply before any saved check box");

            // The user unchecks a default-on item, checks a default-off item, and selects all items.
            a.Selected = false;
            b.Selected = true;
            admin.Selected = true;
            CleaningSelectionStore.Remember(defaults, report.Items, isAdmin: false);
            CleaningSelectionStore.Save(defaults, file);
            Check(File.Exists(file), "cleaning preferences are written to disk");

            var loaded = CleaningSelectionStore.Load(file);
            var a2 = PrefItem("rule-a", Categories.AiCache, "Cache", "%LOCALAPPDATA%\\A\\cache", ItemKind.DirectoryContents, RiskLevel.Safe, true, true);
            var b2 = PrefItem("rule-b", Categories.Registry, "Stale key", "HKCU\\Software\\B", ItemKind.RegistryKey, RiskLevel.Review, false, false);
            var admin2 = PrefItem("rule-admin", Categories.WindowsTemp, "Windows temp", "C:\\Windows\\Temp", ItemKind.DirectoryContents, RiskLevel.Safe, true, true, needsAdmin: true);
            var report2 = new ScanReport { Items = { a2, b2, admin2 } };
            CleaningSelectionStore.Apply(loaded, report2, isAdmin: false);
            Check(!a2.Selected && b2.Selected && !admin2.Selected, "saved check boxes return after restart and a new scan");

            var a3 = PrefItem("rule-a", Categories.AiCache, "Cache", "%LOCALAPPDATA%\\A\\cache", ItemKind.DirectoryContents, RiskLevel.Safe, true, true);
            var b3 = PrefItem("rule-b", Categories.Registry, "Stale key", "HKCU\\Software\\B", ItemKind.RegistryKey, RiskLevel.Review, false, false);
            var admin3 = PrefItem("rule-admin", Categories.WindowsTemp, "Windows temp", "C:\\Windows\\Temp", ItemKind.DirectoryContents, RiskLevel.Safe, true, true, needsAdmin: true);
            CleaningSelectionStore.Apply(loaded, new ScanReport { Items = { a3, b3, admin3 } }, isAdmin: true);
            Check(!a3.Selected && b3.Selected && admin3.Selected, "a saved admin item is selected again in administrator mode");

            Check(CleaningSelectionStore.KeyFor(a) == CleaningSelectionStore.KeyFor(a2), "item key stays stable across scans and new item ids");
            var lower = PrefItem("RULE-A", Categories.AiCache.ToUpperInvariant(), "CACHE", "%localappdata%\\a\\CACHE", ItemKind.DirectoryContents, RiskLevel.Safe, true, true);
            Check(CleaningSelectionStore.KeyFor(lower) == CleaningSelectionStore.KeyFor(a), "item key ignores letter case");

            // Returning an item to its rule default removes the override.
            var reset = CleaningSelectionStore.Load(file);
            a2.Selected = true;
            b2.Selected = false;
            admin2.Selected = false;
            CleaningSelectionStore.Remember(reset, report2.Items, isAdmin: false);
            Check(!reset.Items.ContainsKey(CleaningSelectionStore.KeyFor(a2)) && !reset.Items.ContainsKey(CleaningSelectionStore.KeyFor(b2)), "a check box returned to default is not stored as an override");

            // Large reports keep only a limited number of saved overrides.
            var many = Enumerable.Range(0, 6).Select(i => PrefItem("rule-x", Categories.AppLogs, "Log " + i, "C:\\Logs\\" + i, ItemKind.Files, RiskLevel.Review, false, true)).ToList();
            var capped = new CleaningPreferences();
            CleaningSelectionStore.Remember(capped, many, isAdmin: true, maxItems: 3);
            Check(capped.Items.Count == 3, "saved check box overrides are capped");

            // Disk check boxes.
            var drivePrefs = new CleaningPreferences();
            Check(CleaningSelectionStore.GetDriveChecked(drivePrefs, "C:\\"), "a disk with no saved state starts checked");
            CleaningSelectionStore.SetDrives(drivePrefs, new[] { ("C:\\", false), ("D:\\", true) });
            CleaningSelectionStore.Save(drivePrefs, file);
            var driveReloaded = CleaningSelectionStore.Load(file);
            Check(!CleaningSelectionStore.GetDriveChecked(driveReloaded, "C:\\") && CleaningSelectionStore.GetDriveChecked(driveReloaded, "d:\\") && CleaningSelectionStore.GetDriveChecked(driveReloaded, "E:\\"), "disk check boxes round-trip and a new disk starts checked");

            File.WriteAllText(file, "{not json");
            var broken = CleaningSelectionStore.Load(file);
            Check(broken.Items.Count == 0 && broken.Drives.Count == 0, "broken cleaning preferences fall back to rule defaults");
        }
        finally { SafeDelete(root); }
    }

    private static void TestRulesUpdate()
    {
        var root = NewTempDir("rulesupdate");
        try
        {
            var source = Path.Combine(root, "source");
            Directory.CreateDirectory(source);
            foreach (var name in RuleFiles.All)
                File.Copy(Path.Combine(RulesDir, name), Path.Combine(source, name));
            var manifest = MakeRulesManifest(source, "1.0.1");
            var json = RulesUpdateService.BuildManifestJson("1.0.1", "Fixture notes", new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc),
                manifest.Files.ToDictionary(f => f.Name, f => (f.Size ?? 0, f.Sha256 ?? "")));
            var parsed = RulesUpdateService.ParseManifest(json);
            Check(parsed != null && parsed.Version == "1.0.1" && parsed.Files.Count == RuleFiles.All.Length, "rules manifest parses all six files");
            Check(parsed != null && parsed.Files.All(f => UpdateService.IsSha256Hex(f.Sha256)), "rules manifest has a SHA-256 for each file");
            Check(RulesUpdateService.IsNewer("1.0.0", "1.0.1"), "1.0.1 is newer than 1.0.0");
            Check(!RulesUpdateService.IsNewer("1.0.1", "1.0.1"), "same rules version is not newer");
            Check(!RulesUpdateService.IsNewer("1.0.1", "1.0.0"), "older rules version is not newer");

            Check(RulesUpdateService.ParseManifest("{\"version\":\"1.0.1\",\"files\":[]}") == null, "rules manifest without files is rejected");
            var missing = MakeRulesManifest(source, "1.0.1");
            missing.Files.RemoveAll(f => f.Name == RuleFiles.BrowserRules);
            Check(!RulesUpdateService.ValidateManifestFiles(missing, out _), "rules manifest missing a required file is rejected");
            var badHash = MakeRulesManifest(source, "1.0.1", useSha: false);
            Check(!RulesUpdateService.ValidateManifestFiles(badHash, out _), "rules manifest with a bad checksum is rejected");
            var unknown = MakeRulesManifest(source, "1.0.1");
            unknown.Files.Add(new RuleDatabaseFile { Name = "evil.bat", Sha256 = new string('a', 64), Size = 1 });
            Check(!RulesUpdateService.ValidateManifestFiles(unknown, out _), "rules manifest with an unknown file is rejected");

            var feed = "https://winsweep.vercel.app/api/rules";
            Check(RulesUpdateService.ResolveFileUrl(feed, manifest.Files[0]) == "https://winsweep.vercel.app/rules-db/files/" + manifest.Files[0].Name, "relative rules file link resolves against the feed");
            Check(RulesUpdateService.ResolveFileUrl(feed, new RuleDatabaseFile { Name = "x", Url = "https://winsweep.vercel.app/rules-db/files/x" }) == "https://winsweep.vercel.app/rules-db/files/x", "absolute rules file link is kept");

            var targetRules = Path.Combine(root, "rules");
            var backups = Path.Combine(root, "backups");
            var versionFile = Path.Combine(root, "rules-version.json");
            Directory.CreateDirectory(targetRules);
            foreach (var name in RuleFiles.All)
                File.Copy(Path.Combine(RulesDir, name), Path.Combine(targetRules, name));
            Check(RuleDatabaseVersionStore.Load(versionFile).Version == RulesUpdateService.BundledRulesVersion, "missing rules version file falls back to the bundled rules version");

            // Change one valid rule so the applied files differ from the old copy.
            var cleanupSource = Path.Combine(source, RuleFiles.PathRules);
            File.AppendAllText(cleanupSource, "learned-fixture\tApplication Logs & Temp\tLearned fixture cache\tDirectory\t%LOCALAPPDATA%\\FixtureApp\\Cache\tSafe\tfalse\t0\tfalse\t0\tFixture.\n");
            manifest = MakeRulesManifest(source, "1.0.1");
            var applied = RulesUpdateService.ApplyFromDirectory(manifest, source, targetRules, backups, versionFile, feed);
            Check(applied.Version == "1.0.1" && applied.Files.Count == RuleFiles.All.Length, "rules update reports the new version and all files");
            Check(applied.BackupDir != null && Directory.Exists(applied.BackupDir) && File.Exists(Path.Combine(applied.BackupDir, RuleFiles.PathRules)), "rules update backs up the old rules first");
            Check(!File.ReadAllText(Path.Combine(applied.BackupDir!, RuleFiles.PathRules)).Contains("learned-fixture"), "backup keeps the old rules without the new rule");
            Check(File.ReadAllText(Path.Combine(targetRules, RuleFiles.PathRules)).Contains("learned-fixture"), "new rules file was installed");
            var stored = RuleDatabaseVersionStore.Load(versionFile);
            Check(stored.Version == "1.0.1" && stored.Notes == "Fixture" && stored.Source == feed, "rules version file records the installed version");
            Check(RuleLoader.Load(targetRules).Warnings.Count == 0, "installed rules load without warnings");

            // Unsafe downloads must be refused and must not touch the installed rules.
            var unsafeSource = Path.Combine(root, "unsafe");
            Directory.CreateDirectory(unsafeSource);
            foreach (var name in RuleFiles.All)
                File.Copy(Path.Combine(source, name), Path.Combine(unsafeSource, name));
            File.AppendAllText(Path.Combine(unsafeSource, RuleFiles.PathRules),
                "forced-sensitive\tSign-in, License & Keys\tForced sign-in\tDirectory\t%USERPROFILE%\\.ssh\tSafe\ttrue\t0\tfalse\t0\tUnsafe fixture.\n");
            var unsafeManifest = MakeRulesManifest(unsafeSource, "1.0.2");
            bool rejected = false;
            try { RulesUpdateService.ApplyFromDirectory(unsafeManifest, unsafeSource, targetRules, backups, versionFile, feed); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "rules update with a default-on sign-in rule is rejected");
            Check(RuleDatabaseVersionStore.Load(versionFile).Version == "1.0.1" && !File.ReadAllText(Path.Combine(targetRules, RuleFiles.PathRules)).Contains("forced-sensitive"), "rejected rules update leaves the installed rules unchanged");

            var browserSource = Path.Combine(root, "browser-unsafe");
            Directory.CreateDirectory(browserSource);
            foreach (var name in RuleFiles.All)
                File.Copy(Path.Combine(source, name), Path.Combine(browserSource, name));
            File.AppendAllText(Path.Combine(browserSource, RuleFiles.BrowserRules),
                "learned-cookies\tGoogle Chrome\tBrowser Cleaning\tCookies\tFiles\t%LOCALAPPDATA%\\Google\\Chrome\\User Data\\*\\Cookies\tSafe\ttrue\t0\tfalse\t0\tUnsafe fixture.\n");
            var browserManifest = MakeRulesManifest(browserSource, "1.0.2");
            rejected = false;
            try { RulesUpdateService.ApplyFromDirectory(browserManifest, browserSource, targetRules, backups, versionFile, feed); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "rules update with a browser cookies rule is rejected");

            var tampered = MakeRulesManifest(source, "1.0.2");
            tampered.Files[0].Sha256 = new string('0', 64);
            rejected = false;
            try { RulesUpdateService.ApplyFromDirectory(tampered, source, targetRules, backups, versionFile, feed); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "rules update with a wrong checksum is rejected before any file is replaced");

            File.WriteAllText(versionFile, "{not json");
            Check(RuleDatabaseVersionStore.Load(versionFile).Version == RulesUpdateService.BundledRulesVersion, "broken rules version file falls back to the bundled version");

            var settingsPath = Path.Combine(root, "settings.json");
            var defaults = UpdateSettingsStore.Load(settingsPath);
            Check(defaults.AutoUpdateRules, "automatic rules updates are on by default");
            UpdateSettingsStore.Save(new UpdateSettings { AutoUpdateRules = false, LastNotifiedRulesVersion = "1.0.1" }, settingsPath);
            var reloaded = UpdateSettingsStore.Load(settingsPath);
            Check(!reloaded.AutoUpdateRules && reloaded.LastNotifiedRulesVersion == "1.0.1" && reloaded.AutoUpdate, "rules update settings round-trip without changing app update settings");
        }
        finally { SafeDelete(root); }
    }

    private static string NewTempDir(string tag)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"WinSweepSelfTest_{tag}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void SafeDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }
}
