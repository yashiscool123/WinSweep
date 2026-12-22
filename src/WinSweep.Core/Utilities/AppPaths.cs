using WinSweep.Core.Models;

namespace WinSweep.Core.Utilities;

public static class AppPaths
{
    public const string ProductName = "WinSweep";
    public const string DisplayName = "WinSweep AI Cleaner";
    public const string VersionLabel = "1.2.1";
    public const string WebsiteUrl = "https://winsweep.vercel.app";
    public const string UpdateFeedUrl = "https://winsweep.vercel.app/api/update";
    public const string PrivacyUrl = "https://winsweep.vercel.app/privacy";
    public const string GitHubProfileUrl = "https://www.github.com/yashiscool123";
    public const string GitHubRepoUrl = "https://github.com/yashiscool123/WinSweep";
    public const string CopyrightHolder = "YS";

    public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string RoamingAppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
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

    public static void WriteLog(string message)
    {
        try
        {
            Directory.CreateDirectory(LogsDir);
            var path = Path.Combine(LogsDir, "app.log");
            var info = new FileInfo(path);
            if (info.Exists && info.Length > 1024 * 1024)
            {
                var old = Path.Combine(LogsDir, "app.old.log");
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
}
