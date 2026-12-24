using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Updates;

/// <summary>Update manifest returned by https://winsweep.vercel.app/api/update.</summary>
public sealed class UpdateManifest
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("publishedAt")] public string? PublishedAt { get; set; }
    [JsonPropertyName("notes")] public string? Notes { get; set; }
    [JsonPropertyName("releasePageUrl")] public string? ReleasePageUrl { get; set; }
    [JsonPropertyName("installerUrl")] public string? InstallerUrl { get; set; }
    [JsonPropertyName("portableUrl")] public string? PortableUrl { get; set; }
    [JsonPropertyName("checksumsUrl")] public string? ChecksumsUrl { get; set; }
    [JsonPropertyName("installerSha256")] public string? InstallerSha256 { get; set; }
    [JsonPropertyName("portableSha256")] public string? PortableSha256 { get; set; }
    [JsonPropertyName("websiteUrl")] public string? WebsiteUrl { get; set; }
}

public sealed class UpdateCheckResult
{
    public bool Success { get; init; }
    public UpdateManifest? Manifest { get; init; }
    public string? CurrentVersion { get; init; }
    public string? LatestVersion { get; init; }
    public bool IsUpdateAvailable { get; init; }
    public string Message { get; init; } = "";
}

public sealed class UpdateSettings
{
    public bool AutoUpdate { get; set; } = true;
    public string? LastNotifiedVersion { get; set; }
    public bool AutoUpdateRules { get; set; } = true;
    public string? LastNotifiedRulesVersion { get; set; }
}

public static class UpdateSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string DefaultPath => Path.Combine(AppPaths.DataDir, "settings.json");

    public static UpdateSettings Load(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            if (!File.Exists(file)) return new UpdateSettings();
            return JsonSerializer.Deserialize<UpdateSettings>(File.ReadAllText(file), JsonOptions) ?? new UpdateSettings();
        }
        catch
        {
            return new UpdateSettings();
        }
    }

    public static void Save(UpdateSettings settings, string? path = null)
    {
        var file = path ?? DefaultPath;
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(file, JsonSerializer.Serialize(settings, JsonOptions));
    }
}

/// <summary>Checks the WinSweep website update feed, downloads the installer and verifies its checksum.</summary>
public static class UpdateService
{
    public const string DefaultFeedUrl = AppPaths.UpdateFeedUrl;
    public const string InstallerSilentArgs = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS";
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

    public static UpdateManifest? ParseManifest(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var manifest = JsonSerializer.Deserialize<UpdateManifest>(json, JsonOptions);
            if (manifest == null || string.IsNullOrWhiteSpace(manifest.Version)) return null;
            manifest.Version = manifest.Version.Trim();
            if (manifest.Version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                manifest.Version = manifest.Version[1..].Trim();
            if (VersionUtil.TryParseVersion(manifest.Version) == null) return null;
            return manifest;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool IsNewer(string? currentVersion, string? latestVersion)
    {
        var current = VersionUtil.TryParseVersion(currentVersion ?? "");
        var latest = VersionUtil.TryParseVersion(latestVersion ?? "");
        if (current == null || latest == null) return false;
        return VersionUtil.Compare(latest, current) > 0;
    }

    public static bool IsHttpsUrl(string? value)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               uri.Scheme == Uri.UriSchemeHttps &&
               !string.IsNullOrWhiteSpace(uri.Host);
    }

    public static bool IsSha256Hex(string? value)
    {
        var hex = NormalizeHex(value);
        return hex != null && hex.Length == 64;
    }

    private static string? NormalizeHex(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var hex = value.Trim();
        if (hex.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) hex = hex[7..];
        foreach (var c in hex)
        {
            if (!Uri.IsHexDigit(c)) return null;
        }
        return hex.ToLowerInvariant();
    }

    public static bool VerifySha256(string filePath, string? expectedHex)
    {
        var expected = NormalizeHex(expectedHex);
        if (expected == null || expected.Length != 64) return false;
        var actual = ComputeSha256(filePath);
        return actual != null && string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    public static string? ComputeSha256(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return null;
            using var stream = File.OpenRead(filePath);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
        }
        catch
        {
            return null;
        }
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(
        string currentVersion,
        string feedUrl = DefaultFeedUrl,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsHttpsUrl(feedUrl))
        {
            return new UpdateCheckResult
            {
                Success = false,
                CurrentVersion = currentVersion,
                Message = "The update address is not a valid HTTPS URL."
            };
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeout ?? DefaultTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, feedUrl);
            request.Headers.UserAgent.ParseAdd("WinSweep/" + currentVersion);
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await SharedClient.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    CurrentVersion = currentVersion,
                    Message = $"The update server returned error {(int)response.StatusCode}."
                };
            }

            var json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            var manifest = ParseManifest(json);
            if (manifest == null)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    CurrentVersion = currentVersion,
                    Message = "The update server sent a response that could not be read."
                };
            }

            bool available = IsNewer(currentVersion, manifest.Version);
            return new UpdateCheckResult
            {
                Success = true,
                Manifest = manifest,
                CurrentVersion = currentVersion,
                LatestVersion = manifest.Version,
                IsUpdateAvailable = available,
                Message = available ? $"WinSweep {manifest.Version} is available." : "WinSweep is up to date."
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new UpdateCheckResult
            {
                Success = false,
                CurrentVersion = currentVersion,
                Message = "The update check timed out."
            };
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult
            {
                Success = false,
                CurrentVersion = currentVersion,
                Message = "The update check was cancelled."
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                Success = false,
                CurrentVersion = currentVersion,
                Message = "Could not check for updates. " + ex.Message
            };
        }
    }

    /// <summary>Downloads the signed installer to %LOCALAPPDATA%\WinSweep\Updates and verifies its SHA-256.</summary>
    public static async Task<string> DownloadInstallerAsync(
        UpdateManifest manifest,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsHttpsUrl(manifest.InstallerUrl))
            throw new InvalidOperationException("The update has no valid installer link.");
        if (!IsSha256Hex(manifest.InstallerSha256))
            throw new InvalidOperationException("The update has no valid SHA-256 checksum.");
        if (VersionUtil.TryParseVersion(manifest.Version) == null)
            throw new InvalidOperationException("The update has no valid version.");

        var expected = NormalizeHex(manifest.InstallerSha256)!;
        var dir = AppPaths.UpdatesDir;
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.EnumerateFiles(dir, "WinSweep-Setup-*.exe"))
        {
            try { File.Delete(old); } catch { }
        }

        var safeVersion = manifest.Version.Replace("..", "").Replace('/', '_').Replace('\\', '_');
        var target = Path.Combine(dir, $"WinSweep-Setup-{safeVersion}.exe");
        var temp = target + ".partial";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, manifest.InstallerUrl);
            request.Headers.UserAgent.ParseAdd("WinSweep/" + AppPaths.VersionLabel);
            using var response = await SharedClient.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"The update download failed with error {(int)response.StatusCode}.");

            long? total = response.Content.Headers.ContentLength;
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var destination = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    done += read;
                    if (progress != null)
                    {
                        if (total is > 0) progress.Report(Math.Clamp((double)done / total.Value, 0, 1));
                        else progress.Report(-1);
                    }
                }
            }

            if (!VerifySha256(temp, expected))
                throw new InvalidDataException("The downloaded installer did not match the expected SHA-256 checksum. The update was not started.");

            File.Move(temp, target, overwrite: true);
            return target;
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }

    /// <summary>True when the app runs from the per-user installer folder.</summary>
    public static bool IsInstalledCopy(string? exePath = null)
    {
        try
        {
            exePath ??= Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return false;
            var installDir = Path.GetFullPath(Path.Combine(AppPaths.LocalAppData, "Programs", "WinSweep")).TrimEnd('\\', '/');
            var dir = Path.GetDirectoryName(Path.GetFullPath(exePath));
            return !string.IsNullOrEmpty(dir) &&
                   string.Equals(dir.TrimEnd('\\', '/'), installDir, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Builds the hidden cmd helper command: run the installer silently, delete the downloaded
    /// installer, remove the empty Updates folder, then start the updated app again.
    /// </summary>
    public static string BuildInstallerHelperCommand(string installerPath, string appExePath)
    {
        var updatesDir = Path.GetDirectoryName(installerPath);
        var command = $"/c \"\"{installerPath}\" {InstallerSilentArgs} & del /f /q \"{installerPath}\" >nul 2>&1";
        if (!string.IsNullOrEmpty(updatesDir) &&
            string.Equals(Path.GetFullPath(updatesDir).TrimEnd('\\', '/'), Path.GetFullPath(AppPaths.UpdatesDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            command += $" & rd \"{updatesDir}\" >nul 2>&1";
        }
        command += $" & start \"\" \"{appExePath}\"\"";
        return command;
    }

    /// <summary>
    /// Starts a hidden helper that runs the installer silently after this process exits,
    /// removes the downloaded installer and restarts the app.
    /// </summary>
    public static void StartInstallerAndRestart(string installerPath, string appExePath)
    {
        if (!File.Exists(installerPath))
            throw new FileNotFoundException("The update installer was not found.", installerPath);
        if (string.IsNullOrWhiteSpace(appExePath))
            throw new ArgumentException("The app path is empty.", nameof(appExePath));

        var command = BuildInstallerHelperCommand(installerPath, appExePath);
        var psi = new ProcessStartInfo("cmd.exe", command)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = AppPaths.DataDir
        };
        Process.Start(psi);
    }

    /// <summary>
    /// Removes downloaded update installers and partial downloads from the Updates folder.
    /// If the folder is empty after this, it is removed too. Returns the number of deleted files.
    /// </summary>
    public static int CleanupDownloadedInstallers(string? updatesDir = null)
    {
        var dir = updatesDir ?? AppPaths.UpdatesDir;
        if (!Directory.Exists(dir)) return 0;

        int removed = 0;
        try
        {
            foreach (var pattern in new[] { "WinSweep-Setup-*.exe", "WinSweep-Setup-*.partial" })
            {
                foreach (var file in Directory.EnumerateFiles(dir, pattern))
                {
                    try
                    {
                        File.Delete(file);
                        removed++;
                    }
                    catch
                    {
                        // A locked file is left for the next startup.
                    }
                }
            }

            if (!Directory.EnumerateFileSystemEntries(dir).Any())
            {
                try { Directory.Delete(dir); } catch { }
            }
        }
        catch
        {
            // Cleanup must never stop the app from starting.
        }
        return removed;
    }
}
