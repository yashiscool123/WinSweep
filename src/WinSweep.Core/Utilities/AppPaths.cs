using WinSweep.Core.Models;

namespace WinSweep.Core.Utilities;

public static class AppPaths
{
    public const string ProductName = "WinSweep";
    public const string DisplayName = "WinSweep AI Cleaner";
    public const string VersionLabel = "1.5.0";
    public const string WebsiteUrl = "https://winsweep.vercel.app";
    public const string UpdateFeedUrl = "https://winsweep.vercel.app/api/update";
    public const string RulesFeedUrl = "https://winsweep.vercel.app/api/rules";
    public const string PrivacyUrl = "https://winsweep.vercel.app/privacy";
    public const string GitHubProfileUrl = "https://www.github.com/yashiscool123";
    public const string GitHubRepoUrl = "https://github.com/yashiscool123/WinSweep";
    public const string CopyrightHolder = "YS";

    private static string? _localAppDataOverride;
    private static string? _roamingAppDataOverride;
    private static string? _userProfileOverride;

    public static string LocalAppData => _localAppDataOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string RoamingAppData => _roamingAppDataOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string UserProfile => _userProfileOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // These folders must follow the overridden profile during a service run. Environment.GetFolderPath
    // would keep returning the LocalSystem profile folders.
    public static string DesktopDir => _userProfileOverride != null ? Path.Combine(_userProfileOverride, "Desktop") : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public static string DocumentsDir => _userProfileOverride != null ? Path.Combine(_userProfileOverride, "Documents") : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    public static string DownloadsDir => _userProfileOverride != null ? Path.Combine(_userProfileOverride, "Downloads") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    public static string OneDriveDir => _userProfileOverride != null ? Path.Combine(_userProfileOverride, "OneDrive") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive");
    public static string WindowsDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string ProgramDataDir => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    public static string SystemDriveRoot
    {
        get
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory);
            return string.IsNullOrEmpty(root) ? "C:\\" : root;
        }
    }

    public static string DataDir => Path.Combine(LocalAppData, ProductName);
    public static string RulesDir => Path.Combine(DataDir, "Rules");
    public static string BackupsDir => Path.Combine(DataDir, "Backups");
    public static string LogsDir => Path.Combine(DataDir, "Logs");
    public static string UpdatesDir => Path.Combine(DataDir, "Updates");
    public static string RulesVersionFile => Path.Combine(DataDir, "rules-version.json");

    public static void EnsureDataDirectories()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(RulesDir);
        Directory.CreateDirectory(BackupsDir);
        Directory.CreateDirectory(LogsDir);
    }

    /// <summary>Copies each bundled rule file that is missing from the user's rules folder.</summary>
    public static void EnsureRules(string bundledRulesDir)
    {
        Directory.CreateDirectory(RulesDir);
        foreach (var name in RuleFiles.All)
        {
            var dest = Path.Combine(RulesDir, name);
            var src = Path.Combine(bundledRulesDir, name);
            if (!File.Exists(dest) && File.Exists(src))
                File.Copy(src, dest);
        }
    }

    /// <summary>Overwrites the user's rules with the bundled defaults.</summary>
    public static void RestoreDefaultRules(string bundledRulesDir)
    {
        Directory.CreateDirectory(RulesDir);
        foreach (var name in RuleFiles.All)
        {
            var src = Path.Combine(bundledRulesDir, name);
            if (File.Exists(src))
                File.Copy(src, Path.Combine(RulesDir, name), overwrite: true);
        }
    }

    public static void WriteLog(string message) => WriteLogTo(LogsDir, message);

    /// <summary>Writes to the app log inside another WinSweep data folder (used by the service).</summary>
    public static void WriteLog(string message, string dataDir) => WriteLogTo(Path.Combine(dataDir, "Logs"), message);

    private static void WriteLogTo(string logsDir, string message)
    {
        try
        {
            Directory.CreateDirectory(logsDir);
            var path = Path.Combine(logsDir, "app.log");
            var info = new FileInfo(path);
            if (info.Exists && info.Length > 1024 * 1024)
            {
                var old = Path.Combine(logsDir, "app.old.log");
                File.Copy(path, old, overwrite: true);
                File.WriteAllText(path, "");
            }
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never take down the app.
        }
    }

    /// <summary>
    /// Points the app paths and the %LOCALAPPDATA%, %APPDATA% and %USERPROFILE% environment
    /// variables at another user profile for the duration of a service run. Dispose restores them.
    /// </summary>
    public static IDisposable UseUserEnvironment(string localAppData, string roamingAppData, string userProfile)
    {
        if (!Path.IsPathFullyQualified(localAppData) || !Path.IsPathFullyQualified(roamingAppData) || !Path.IsPathFullyQualified(userProfile))
            throw new ArgumentException("User folder paths must be full paths.");

        var scope = new UserEnvironmentScope(
            _localAppDataOverride, _roamingAppDataOverride, _userProfileOverride,
            Environment.GetEnvironmentVariable("LOCALAPPDATA"),
            Environment.GetEnvironmentVariable("APPDATA"),
            Environment.GetEnvironmentVariable("USERPROFILE"));
        _localAppDataOverride = localAppData;
        _roamingAppDataOverride = roamingAppData;
        _userProfileOverride = userProfile;
        Environment.SetEnvironmentVariable("LOCALAPPDATA", localAppData);
        Environment.SetEnvironmentVariable("APPDATA", roamingAppData);
        Environment.SetEnvironmentVariable("USERPROFILE", userProfile);
        return scope;
    }

    private sealed class UserEnvironmentScope : IDisposable
    {
        private readonly string? _local, _roaming, _profile;
        private readonly string? _envLocal, _envRoaming, _envProfile;
        private bool _disposed;

        public UserEnvironmentScope(string? local, string? roaming, string? profile, string? envLocal, string? envRoaming, string? envProfile)
        {
            _local = local; _roaming = roaming; _profile = profile;
            _envLocal = envLocal; _envRoaming = envRoaming; _envProfile = envProfile;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _localAppDataOverride = _local;
            _roamingAppDataOverride = _roaming;
            _userProfileOverride = _profile;
            Environment.SetEnvironmentVariable("LOCALAPPDATA", _envLocal);
            Environment.SetEnvironmentVariable("APPDATA", _envRoaming);
            Environment.SetEnvironmentVariable("USERPROFILE", _envProfile);
        }
    }
}
