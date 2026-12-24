using System.Text.Json;
using System.Text.Json.Serialization;
using WinSweep.Core.Models;
using WinSweep.Core.Rules;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Updates;

/// <summary>Rules database manifest returned by https://winsweep.vercel.app/api/rules.</summary>
public sealed class RuleDatabaseManifest
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("publishedAt")] public string? PublishedAt { get; set; }
    [JsonPropertyName("notes")] public string? Notes { get; set; }
    [JsonPropertyName("files")] public List<RuleDatabaseFile> Files { get; set; } = new();
}

public sealed class RuleDatabaseFile
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
    [JsonPropertyName("size")] public long? Size { get; set; }
    [JsonPropertyName("url")] public string? Url { get; set; }
}

public sealed class RulesCheckResult
{
    public bool Success { get; init; }
    public RuleDatabaseManifest? Manifest { get; init; }
    public string? CurrentVersion { get; init; }
    public string? LatestVersion { get; init; }
    public bool IsUpdateAvailable { get; init; }
    public string Message { get; init; } = "";
}

public sealed class RuleDatabaseVersionInfo
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("updatedAtUtc")] public string? UpdatedAtUtc { get; set; }
    [JsonPropertyName("notes")] public string? Notes { get; set; }
    [JsonPropertyName("source")] public string? Source { get; set; }
}

public sealed class RulesApplyResult
{
    public string Version { get; init; } = "";
    public string? BackupDir { get; init; }
    public List<string> Files { get; init; } = new();
}

public static class RuleDatabaseVersionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string DefaultPath => AppPaths.RulesVersionFile;

    public static RuleDatabaseVersionInfo Load(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            if (!File.Exists(file)) return new RuleDatabaseVersionInfo { Version = RulesUpdateService.BundledRulesVersion };
            var info = JsonSerializer.Deserialize<RuleDatabaseVersionInfo>(File.ReadAllText(file), JsonOptions);
            if (info == null || VersionUtil.TryParseVersion(info.Version) == null)
                return new RuleDatabaseVersionInfo { Version = RulesUpdateService.BundledRulesVersion };
            info.Version = info.Version.Trim();
            return info;
        }
        catch
        {
            return new RuleDatabaseVersionInfo { Version = RulesUpdateService.BundledRulesVersion };
        }
    }

    public static void Save(RuleDatabaseVersionInfo info, string? path = null)
    {
        var file = path ?? DefaultPath;
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(file, JsonSerializer.Serialize(info, JsonOptions));
    }
}

/// <summary>Checks downloaded rules before they replace the user's rule files.</summary>
public static class RuleDatabasePolicy
{
    private static readonly string[] BrowserForbidden =
    {
        "cookies", "login data", "history", "local storage", "session storage", "indexeddb",
        "cachestorage", "bookmarks", "passwords", "web data", "logins.json", "key4.db",
        "cert9.db", "places.sqlite", "formhistory", "logins"
    };

    private static readonly string[] DefaultForbidden =
    {
        "login data", "\\network\\cookies", "cookies", "\\microsoft\\credentials", "\\microsoft\\protect",
        "auth.json", "mcp-auth.json", "\\.ssh", "tokens.dat", "licenses", "license", "key4.db"
    };

    private static readonly string[] RequiredFiles =
    {
        RuleFiles.PathRules, RuleFiles.BrowserRules, RuleFiles.RegistryRules,
        RuleFiles.LeftoverRules, RuleFiles.Aliases, RuleFiles.AiKeywords
    };

    public static List<string> Validate(RuleSet rules)
    {
        var errors = new List<string>();
        if (rules.Warnings.Count > 0)
            errors.AddRange(rules.Warnings.Take(5).Select(w => "Rule warning: " + w));

        if (rules.PathRules.Count == 0) errors.Add("No cleanup rules were found.");
        if (rules.BrowserRules.Count == 0) errors.Add("No browser rules were found.");
        if (rules.RegistryRules.Count == 0) errors.Add("No registry rules were found.");
        if (rules.LeftoverRules.Count == 0) errors.Add("No leftover rules were found.");
        if (rules.Aliases.Count == 0) errors.Add("No installer aliases were found.");
        if (rules.AiKeywords.Count == 0) errors.Add("No AI keywords were found.");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void CheckId(string id, string kind)
        {
            if (string.IsNullOrWhiteSpace(id)) errors.Add($"A {kind} rule has no id.");
            else if (!ids.Add(id)) errors.Add($"Duplicate {kind} rule id '{id}'.");
        }

        foreach (var rule in rules.PathRules)
        {
            CheckId(rule.Id, "path");
            CheckText(rule, errors, "path");
            if (Categories.IsSensitive(rule.Category) && (rule.Risk != RiskLevel.Caution || rule.DefaultOn))
                errors.Add($"Sign-in, license and key rule '{rule.Id}' must stay Caution and off by default.");
            if (rule.Type == PathRuleType.Leftovers && (rule.DefaultOn || rule.Risk == RiskLevel.Safe))
                errors.Add($"Leftover rule '{rule.Id}' must be off by default and must not be Safe.");
            if (rule.DefaultSelected)
            {
                var target = rule.Target.ToLowerInvariant();
                if (DefaultForbidden.Any(t => target.Contains(t, StringComparison.Ordinal)))
                    errors.Add($"Default rule '{rule.Id}' targets protected sign-in or license data.");
            }
            if (string.IsNullOrWhiteSpace(rule.Target))
                errors.Add($"Path rule '{rule.Id}' has no target.");
        }

        foreach (var rule in rules.BrowserRules)
        {
            CheckId(rule.Id, "browser");
            CheckText(rule, errors, "browser");
            if (rule.Risk != RiskLevel.Safe || !rule.DefaultOn)
                errors.Add($"Browser rule '{rule.Id}' must be Safe and on by default.");
            if (!rule.Category.Equals(Categories.BrowserCleaning, StringComparison.OrdinalIgnoreCase))
                errors.Add($"Browser rule '{rule.Id}' must be in the Browser Cleaning category.");
            if (string.IsNullOrWhiteSpace(rule.Browser))
                errors.Add($"Browser rule '{rule.Id}' has no browser name.");
            var target = rule.Target.ToLowerInvariant();
            if (BrowserForbidden.Any(t => target.Contains(t, StringComparison.Ordinal)))
                errors.Add($"Browser rule '{rule.Id}' targets cookies, history, sign-in data or site data.");
            if (string.IsNullOrWhiteSpace(rule.Target))
                errors.Add($"Browser rule '{rule.Id}' has no target.");
        }

        foreach (var rule in rules.RegistryRules)
        {
            CheckId(rule.Id, "registry");
            CheckText(rule, errors, "registry");
            if (Categories.IsSensitive(rule.Category) && (rule.Risk != RiskLevel.Caution || rule.DefaultOn))
                errors.Add($"Sign-in, license and key registry rule '{rule.Id}' must stay Caution and off by default.");
            if (rule.Type == RegistryRuleType.OrphanSoftware && (rule.Risk != RiskLevel.Caution || rule.DefaultOn))
                errors.Add($"Leftover registry rule '{rule.Id}' must stay Caution and off by default.");
            if (rule.DefaultSelected && rule.DefaultOn && rule.Risk == RiskLevel.Safe)
            {
                // Allowed: the bundled stale MuiCache rule is the only default registry clean.
                if (rule.Type != RegistryRuleType.StaleMuiCache)
                    errors.Add($"Registry rule '{rule.Id}' is new and cannot be selected by default.");
            }
        }

        foreach (var rule in rules.LeftoverRules)
        {
            CheckId(rule.Id, "leftover");
            if (string.IsNullOrWhiteSpace(rule.Name))
                errors.Add($"Leftover rule '{rule.Id}' has no name.");
            if (rule.Action == LeftoverAction.Candidate &&
                LeftoverKnowledge.IsProtected(rules.LeftoverRules, rule.Name, rule.Scope == LeftoverScope.Registry ? LeftoverScope.Registry : LeftoverScope.Folder))
                errors.Add($"Leftover candidate '{rule.Name}' is also protected.");
        }

        foreach (var name in RequiredFiles)
        {
            if (name.Equals(RuleFiles.Aliases, StringComparison.OrdinalIgnoreCase) ||
                name.Equals(RuleFiles.AiKeywords, StringComparison.OrdinalIgnoreCase)) continue;
            if (!RequiredFiles.Contains(name)) errors.Add($"Missing rule file {name}.");
        }
        return errors;
    }

    private static void CheckText(PathRule rule, List<string> errors, string kind)
    {
        foreach (var (label, value) in new[] { ("id", rule.Id), ("category", rule.Category), ("name", rule.Name), ("target", rule.Target) })
            if (ContainsControl(value)) errors.Add($"The {kind} rule '{rule.Id}' has an invalid {label}.");
    }

    private static void CheckText(RegistryRule rule, List<string> errors, string kind)
    {
        foreach (var (label, value) in new[] { ("id", rule.Id), ("category", rule.Category), ("name", rule.Name), ("path", rule.Path) })
            if (ContainsControl(value)) errors.Add($"The {kind} rule '{rule.Id}' has an invalid {label}.");
    }

    private static bool ContainsControl(string? value) =>
        !string.IsNullOrEmpty(value) && value.Any(c => c == '\t' || c == '\r' || c == '\n' || char.IsControl(c));
}

/// <summary>Checks the WinSweep rules feed, downloads rule files, verifies them and replaces the local database.</summary>
public static class RulesUpdateService
{
    public const string DefaultFeedUrl = AppPaths.RulesFeedUrl;
    public const string BundledRulesVersion = "1.0.0";
    public const long MaxFileBytes = 2 * 1024 * 1024;
    public const long MaxTotalBytes = 8 * 1024 * 1024;
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly Lazy<HttpClient> SharedClient = new(() => new HttpClient
    {
        Timeout = Timeout.InfiniteTimeSpan
    });

    public static RuleDatabaseManifest? ParseManifest(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var manifest = JsonSerializer.Deserialize<RuleDatabaseManifest>(json, JsonOptions);
            if (manifest == null || string.IsNullOrWhiteSpace(manifest.Version)) return null;
            manifest.Version = manifest.Version.Trim();
            if (manifest.Version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                manifest.Version = manifest.Version[1..].Trim();
            if (VersionUtil.TryParseVersion(manifest.Version) == null) return null;
            manifest.Files ??= new List<RuleDatabaseFile>();
            return ValidateManifestFiles(manifest, out _) ? manifest : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Accepts a manifest only when it lists each rule file once with a valid SHA-256.</summary>
    public static bool ValidateManifestFiles(RuleDatabaseManifest manifest, out string error)
    {
        error = "";
        var known = new HashSet<string>(RuleFiles.All, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var file in manifest.Files)
        {
            if (string.IsNullOrWhiteSpace(file.Name) || !known.Contains(file.Name))
            {
                error = $"The rules feed lists an unknown file '{file.Name}'.";
                return false;
            }
            if (!seen.Add(file.Name))
            {
                error = $"The rules feed lists '{file.Name}' more than once.";
                return false;
            }
            if (!UpdateService.IsSha256Hex(file.Sha256))
            {
                error = $"The rules feed has no valid SHA-256 for '{file.Name}'.";
                return false;
            }
            if (file.Size is < 0 or > MaxFileBytes)
            {
                error = $"The rules file '{file.Name}' has an invalid size.";
                return false;
            }
            total += file.Size ?? 0;
            if (total > MaxTotalBytes)
            {
                error = "The rules update is too large.";
                return false;
            }
        }
        foreach (var required in RuleFiles.All)
        {
            if (!seen.Contains(required))
            {
                error = $"The rules feed is missing '{required}'.";
                return false;
            }
        }
        return true;
    }

    public static bool IsNewer(string? currentVersion, string? latestVersion) => UpdateService.IsNewer(currentVersion, latestVersion);

    public static string ResolveFileUrl(string feedUrl, RuleDatabaseFile file)
    {
        var relative = string.IsNullOrWhiteSpace(file.Url) ? "/rules-db/files/" + Uri.EscapeDataString(file.Name) : file.Url!;
        if (Uri.TryCreate(relative, UriKind.Absolute, out var absolute)) return absolute.AbsoluteUri;
        if (Uri.TryCreate(new Uri(feedUrl), relative, out var resolved)) return resolved.AbsoluteUri;
        throw new InvalidOperationException($"The rules file link for '{file.Name}' is not valid.");
    }

    public static async Task<RulesCheckResult> CheckForUpdatesAsync(
        string currentVersion,
        string feedUrl = DefaultFeedUrl,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        if (!UpdateService.IsHttpsUrl(feedUrl))
        {
            return new RulesCheckResult
            {
                Success = false,
                CurrentVersion = currentVersion,
                Message = "The rules update address is not a valid HTTPS URL."
            };
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeout ?? DefaultTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, feedUrl);
            request.Headers.UserAgent.ParseAdd("WinSweep/" + AppPaths.VersionLabel);
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await SharedClient.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new RulesCheckResult
                {
                    Success = false,
                    CurrentVersion = currentVersion,
                    Message = $"The rules server returned error {(int)response.StatusCode}."
                };
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            var manifest = ParseManifest(json);
            if (manifest == null)
            {
                return new RulesCheckResult
                {
                    Success = false,
                    CurrentVersion = currentVersion,
                    Message = "The rules server sent a response that could not be read."
                };
            }

            bool available = IsNewer(currentVersion, manifest.Version);
            return new RulesCheckResult
            {
                Success = true,
                Manifest = manifest,
                CurrentVersion = currentVersion,
                LatestVersion = manifest.Version,
                IsUpdateAvailable = available,
                Message = available ? $"Rules database {manifest.Version} is available." : "The rules database is up to date."
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new RulesCheckResult
            {
                Success = false,
                CurrentVersion = currentVersion,
                Message = "The rules update check timed out."
            };
        }
        catch (OperationCanceledException)
        {
            return new RulesCheckResult
            {
                Success = false,
                CurrentVersion = currentVersion,
                Message = "The rules update check was cancelled."
            };
        }
        catch (Exception ex)
        {
            return new RulesCheckResult
            {
                Success = false,
                CurrentVersion = currentVersion,
                Message = "Could not check for rules updates. " + ex.Message
            };
        }
    }

    /// <summary>Downloads each rule file, verifies the SHA-256, validates the database, backs up the old rules and applies the update.</summary>
    public static async Task<RulesApplyResult> DownloadAndApplyAsync(
        RuleDatabaseManifest manifest,
        string feedUrl,
        string rulesDir,
        string backupsDir,
        string versionFile,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (VersionUtil.TryParseVersion(manifest.Version) == null)
            throw new InvalidOperationException("The rules update has no valid version.");
        if (!ValidateManifestFiles(manifest, out var manifestError))
            throw new InvalidOperationException(manifestError);

        var feedHost = new Uri(feedUrl).Host;
        var tempDir = Path.Combine(Path.GetTempPath(), "WinSweepRules_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            int doneFiles = 0;
            foreach (var file in manifest.Files)
            {
                var url = ResolveFileUrl(feedUrl, file);
                if (!UpdateService.IsHttpsUrl(url))
                    throw new InvalidOperationException($"The rules file link for '{file.Name}' is not HTTPS.");
                var uri = new Uri(url);
                if (!uri.Host.Equals(feedHost, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"The rules file link for '{file.Name}' points to another site.");

                var target = Path.Combine(tempDir, file.Name);
                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    request.Headers.UserAgent.ParseAdd("WinSweep/" + AppPaths.VersionLabel);
                    using var response = await SharedClient.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                        throw new InvalidOperationException($"The download of '{file.Name}' failed with error {(int)response.StatusCode}.");
                    if (response.Content.Headers.ContentLength is > MaxFileBytes)
                        throw new InvalidDataException($"The rules file '{file.Name}' is too large.");

                    await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    await using var destination = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                    var buffer = new byte[81920];
                    long total = 0;
                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        total += read;
                        if (total > MaxFileBytes)
                            throw new InvalidDataException($"The rules file '{file.Name}' is too large.");
                        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    }
                }

                if (!UpdateService.VerifySha256(target, file.Sha256))
                    throw new InvalidDataException($"The downloaded file '{file.Name}' did not match its SHA-256 checksum. The rules database was not changed.");
                doneFiles++;
                if (progress != null) progress.Report((double)doneFiles / manifest.Files.Count);
            }

            return ApplyFromDirectory(manifest, tempDir, rulesDir, backupsDir, versionFile, feedUrl);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    /// <summary>Validates a full rule folder, backs up the current rules and copies the new files in place.</summary>
    public static RulesApplyResult ApplyFromDirectory(
        RuleDatabaseManifest manifest,
        string sourceDir,
        string rulesDir,
        string backupsDir,
        string versionFile,
        string? sourceUrl = null,
        bool writeVersionFile = true)
    {
        if (VersionUtil.TryParseVersion(manifest.Version) == null)
            throw new InvalidOperationException("The rules update has no valid version.");
        if (!ValidateManifestFiles(manifest, out var manifestError))
            throw new InvalidOperationException(manifestError);

        foreach (var file in manifest.Files)
        {
            var src = Path.Combine(sourceDir, file.Name);
            if (!File.Exists(src))
                throw new FileNotFoundException($"The rules file '{file.Name}' is missing from the update.", src);
            if (new FileInfo(src).Length > MaxFileBytes)
                throw new InvalidDataException($"The rules file '{file.Name}' is too large.");
            if (!UpdateService.VerifySha256(src, file.Sha256))
                throw new InvalidDataException($"The rules file '{file.Name}' did not match its SHA-256 checksum. The rules database was not changed.");
        }

        var loaded = RuleLoader.Load(sourceDir);
        var errors = RuleDatabasePolicy.Validate(loaded);
        if (errors.Count > 0)
            throw new InvalidDataException("The rules update failed the safety check: " + errors[0]);

        Directory.CreateDirectory(rulesDir);
        var backupDir = BackupRules(rulesDir, backupsDir);
        try
        {
            foreach (var file in manifest.Files)
            {
                var src = Path.Combine(sourceDir, file.Name);
                var dest = Path.Combine(rulesDir, file.Name);
                var temp = dest + ".new";
                File.Copy(src, temp, overwrite: true);
                File.Move(temp, dest, overwrite: true);
            }

            if (writeVersionFile)
            {
                RuleDatabaseVersionStore.Save(new RuleDatabaseVersionInfo
                {
                    Version = manifest.Version,
                    UpdatedAtUtc = DateTime.UtcNow.ToString("o"),
                    Notes = manifest.Notes,
                    Source = sourceUrl ?? string.Empty
                }, versionFile);
            }
        }
        catch
        {
            // Put the backup back when a file copy fails halfway.
            try
            {
                foreach (var name in RuleFiles.All)
                {
                    var saved = Path.Combine(backupDir, name);
                    if (File.Exists(saved)) File.Copy(saved, Path.Combine(rulesDir, name), overwrite: true);
                }
            }
            catch { }
            throw;
        }

        return new RulesApplyResult
        {
            Version = manifest.Version,
            BackupDir = backupDir,
            Files = manifest.Files.Select(f => f.Name).ToList()
        };
    }

    private static string BackupRules(string rulesDir, string backupsDir)
    {
        Directory.CreateDirectory(backupsDir);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var dir = Path.Combine(backupsDir, "rules-" + stamp);
        int n = 2;
        while (Directory.Exists(dir)) dir = Path.Combine(backupsDir, $"rules-{stamp}-{n++}");
        Directory.CreateDirectory(dir);
        foreach (var name in RuleFiles.All)
        {
            var src = Path.Combine(rulesDir, name);
            if (File.Exists(src)) File.Copy(src, Path.Combine(dir, name));
        }
        return dir;
    }

    /// <summary>Builds the manifest JSON used by the website rules feed.</summary>
    public static string BuildManifestJson(string version, string? notes, DateTime publishedAtUtc, IReadOnlyDictionary<string, (long Size, string Sha256)> files)
    {
        var manifest = new RuleDatabaseManifest
        {
            Version = version,
            PublishedAt = publishedAtUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"),
            Notes = notes ?? string.Empty,
            Files = RuleFiles.All.Select(name => new RuleDatabaseFile
            {
                Name = name,
                Size = files.TryGetValue(name, out var f) ? f.Size : 0,
                Sha256 = files.TryGetValue(name, out var f2) ? f2.Sha256 : null,
                Url = "/rules-db/files/" + name
            }).ToList()
        };
        return JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
    }
}
