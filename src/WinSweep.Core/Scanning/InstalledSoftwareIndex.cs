using Microsoft.Win32;
using WinSweep.Core.Rules;

namespace WinSweep.Core.Scanning;

/// <summary>
/// Names gathered from installed-software registration. Used to decide if an app data folder
/// or a Software registry key probably belongs to an app that is still installed.
/// Matching is deliberately broad: a false "in use" match only hides a possible leftover.
/// </summary>
public sealed class InstalledSoftwareIndex
{
    private static readonly string[] UninstallRoots =
    {
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKCU\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    };

    private static readonly HashSet<string> WeakTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "app", "apps", "application", "applications", "data", "cache", "caches", "config", "common", "shared", "default",
        "user", "users", "local", "roaming", "program", "programs", "windows", "win", "system", "software", "service",
        "services", "update", "updates", "updater", "installer", "setup", "uninstall", "temp", "tmp", "logs", "log",
        "backup", "backups", "driver", "drivers", "runtime", "redistributable", "sdk", "tools", "tool", "utility",
        "utilities", "suite", "manager", "client", "desktop", "launcher", "helper", "agent", "host", "platform",
        "corporation", "corp", "inc", "incorporated", "ltd", "limited", "llc", "gmbh", "co", "company", "technologies",
        "technology", "solutions", "solution", "systems", "group", "international", "holdings", "sro", "s.r.o", "bv", "sa",
        "ag", "plc", "llp", "lp", "the", "and", "for", "of", "by", "studio", "studios", "labs", "lab", "network", "networks",
        "digital", "media", "online", "global", "world", "team", "teams", "portable", "free", "pro", "premium", "edition",
        "version", "x64", "x86", "64bit", "32bit", "beta", "alpha", "preview", "release", "stable", "latest", "final", "pc",
        "run", "viewer", "editor", "browser", "player", "security", "utility", "control", "panel", "center", "centre", "sync"
    };

    private static readonly HashSet<string> AllowlistedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // Windows and shell folders.
        "microsoft", "windows", "packages", "programs", "temp", "tmp", "connecteddevicesplatform", "comms", "publish",
        "placeholdertilelogofolder", "isolatedstorage", "virtualstore", "peerdistrepub", "history", "grouppolicy",
        "application data", "local settings", "templates", "start menu", "sendto", "recent", "network", "printhood",
        "cookies", "nethood", "printers", "crashdumps", "elevateddiagnostics", "common", "common files", "default", "classes",
        "policies", "registeredapplications", "clients", "wow6432node", "syncengines", "sync framework",
        "vb and vba program settings", "odbc", "uninstall information", "reference assemblies", "windowsapps",
        "modifiablewindowsapps", "windows defender", "windows mail", "windows media player", "windows nt", "windows photo viewer",
        "windows sidebar", "windows powershell", "internet explorer", "inetcache", "webcache", "fontcache", "microsoft.net",
        "microsoft sql server", "installshield installation information", "package cache", "windows kits",
        "workflow manager tools", "xboxservice", "iis", "usoPrivate", "usoshared", "updshl", "boost_interprocess",
        "toastnotificationmanagercompat", ".identityservice", "speech", "publishers", "AcSdkInsLog", "gtk-2.0", "babl-0.1",
        "sentry", "sift", "pc manager store", "winsweep", "appinsights", "appdatalow", "changetracker",
        "company_name_unknown", "cvsm", "defaultuserenvironment", "dashboard", "gsettings", "inextuuid", "netscape",
        "nullsoft", "sysinternals", "gnu", "xamarin", "mspcmanager", "mspcmanager store", "agy", "advinstanalytics",
        "chrome for testing", "chromium", "cef", "electron", "electron-backend", "com.add0n.native_client",
        "packagemanagement",
        // Runtimes and developer tool data folders.
        "dotnet", "msbuild", "node", "npm", "npm-cache", "nuget", "pip", "yarn", "bun", "composer", "cargo", "rustup", "go",
        "go-build", "gradle", "maven", "m2", "android", "python", "python3", "powershell",
        "windowspowershell", "aspnet", "node-gyp", "typescript", "fnm", "pypa", "prisma",
        "ms-playwright-go", "azurefunctionstools", "ngrok", "rune", "sourcery", "nextjs-nodejs",
        "node-addon-native-custom-loader", "kotlin", "privazer", "java", "jre", "jdk", "vb",
        // Hardware, firmware and audio driver folders (drivers are not listed as installed apps).
        "intel", "amd", "nvidia", "nvidia corporation", "advanced micro devices", "realtek", "synaptics", "alps", "elan",
        "cypress", "wacom", "broadcom", "qualcomm", "atheros", "marvell", "via", "s3", "s3 graphics", "ageia technologies",
        "ati technologies", "asio", "bcm4378x", "cosmic byte", "ene", "ene_rgb_hal", "nahimic", "a-volute", "lightingservice",
        "nuvoton", "patriot", "sonix", "silicon integrated systems", "asus", "acer", "dell", "hp", "hewlett-packard", "lenovo",
        "toshiba", "samsung", "lg", "sony", "logitech", "razer", "corsair", "kingston", "sandisk", "seagate",
        "western digital", "wdc", "canon", "epson", "brother", "xerox", "lexmark", "creative", "sound blaster", "khronos",
        "khronos group", "oem", "partner", "pdsdk", "rpackage", "syncintegrationclients", "tap0901", "sharkdivert", "winpcap"
    };

    private static readonly string[] AllowlistedPrefixes = { "ene_rgb_hal", "regid." };

    private readonly HashSet<string> _tokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _compacts = new();
    public int Count { get; private set; }

    public static InstalledSoftwareIndex FromApps(params (string Name, string? Publisher, string? InstallLocation)[] apps)
    {
        var index = new InstalledSoftwareIndex();
        foreach (var app in apps) index.Add(app.Name, app.Publisher, app.InstallLocation, null);
        return index;
    }

    public static InstalledSoftwareIndex Load(ScanContext? ctx = null, string[]? uninstallRoots = null)
    {
        var index = new InstalledSoftwareIndex();
        foreach (var rootPath in uninstallRoots ?? UninstallRoots)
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
                        // SystemComponent hides updates and components. Windows Installer (MSI) entries are real apps.
                        if (IsTruthy(entry.GetValue("SystemComponent"))) continue;
                        if (!string.IsNullOrWhiteSpace(entry.GetValue("ParentKeyName") as string)) continue;
                        var releaseType = entry.GetValue("ReleaseType") as string ?? "";
                        if (releaseType.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
                            releaseType.Contains("Hotfix", StringComparison.OrdinalIgnoreCase)) continue;

                        var displayName = entry.GetValue("DisplayName") as string;
                        if (string.IsNullOrWhiteSpace(displayName)) continue;
                        var publisher = entry.GetValue("Publisher") as string;
                        var location = entry.GetValue("InstallLocation") as string;
                        var icon = entry.GetValue("DisplayIcon") as string;
                        index.Add(displayName, publisher, location, icon);
                        if (!IsGuidLike(subName))
                        {
                            index.AddTokens(subName);
                            index.AddCompact(subName);
                        }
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

        // Extra installed-app signals. These only add names, so they can only hide possible leftovers.
        foreach (var path in AppPathsRegistryRoots) index.AddSubKeyNames(path, ctx);
        index.AddSubKeyNames(@"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages", ctx);
        index.AddStartMenuShortcuts(Path.Combine(WinSweep.Core.Utilities.AppPaths.RoamingAppData, @"Microsoft\Windows\Start Menu\Programs"), ctx);
        index.AddStartMenuShortcuts(Path.Combine(WinSweep.Core.Utilities.AppPaths.ProgramDataDir, @"Microsoft\Windows\Start Menu\Programs"), ctx);
        return index;
    }

    private static readonly string[] AppPathsRegistryRoots =
    {
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\App Paths",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths"
    };

    private void AddSubKeyNames(string registryPath, ScanContext? ctx)
    {
        ctx?.CancellationToken.ThrowIfCancellationRequested();
        if (!RegistryPathParser.TryParse(registryPath, out var hive, out _, out var subKey)) return;
        try
        {
            using var baseKey = RegistryPathParser.OpenBase(hive);
            using var root = baseKey.OpenSubKey(subKey, writable: false);
            if (root == null) return;
            foreach (var name in root.GetSubKeyNames())
            {
                ctx?.CancellationToken.ThrowIfCancellationRequested();
                var main = name.Split('_', 2)[0];
                AddTokens(main);
                AddCompact(main);
                if (!main.Equals(name, StringComparison.Ordinal)) AddTokens(name);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }
    }

    private void AddStartMenuShortcuts(string root, ScanContext? ctx)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return;
        var stack = new Stack<(string Dir, int Depth)>();
        stack.Push((root, 0));
        while (stack.Count > 0)
        {
            ctx?.CancellationToken.ThrowIfCancellationRequested();
            var (dir, depth) = stack.Pop();
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*.lnk"))
                {
                    var stem = Path.GetFileNameWithoutExtension(file);
                    AddTokens(stem);
                    AddCompact(stem);
                }
                if (depth >= 1) continue;
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    try
                    {
                        if ((File.GetAttributes(sub) & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue;
                        stack.Push((sub, depth + 1));
                    }
                    catch { }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
            }
        }
    }

    /// <summary>True when the folder or key name probably belongs to an installed app, or must never be flagged.</summary>
    public bool IsLikelyInstalled(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return true;
        if (IsAllowlisted(name)) return true;
        if (IsGuidLike(name)) return true;
        var tokens = NameTokens(name);
        if (tokens.Count == 0) return true; // Generic or meaningless name; do not guess.
        if (tokens.Any(_tokens.Contains)) return true;
        // Also compare compact forms so "Node.js" and "@codebufffreebuff-desktop" match, and so a
        // short name such as "SFVIP" matches an installed shortcut name such as "SFVipPlayer".
        var compact = Compact(name);
        if (compact.Length >= 4 && _compacts.Any(c => compact.Contains(c, StringComparison.OrdinalIgnoreCase) || c.Contains(compact, StringComparison.OrdinalIgnoreCase))) return true;
        return false;
    }

    public static bool IsAllowlisted(string name)
    {
        var trimmed = name.Trim();
        if (AllowlistedNames.Contains(trimmed)) return true;
        foreach (var prefix in AllowlistedPrefixes)
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        var compact = Compact(trimmed);
        if (compact.Length < 3) return false;
        foreach (var allowed in AllowlistedNames)
        {
            if (allowed.Length < 3) continue;
            if (compact.Equals(Compact(allowed), StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static bool IsGuidLike(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) return false;
        if (trimmed.StartsWith('{') || trimmed.Count(c => c == '-') == 4 || trimmed.Length == 32)
            return Guid.TryParse(trimmed, out _) || Guid.TryParseExact(trimmed, "N", out _);
        return false;
    }

    public static List<string> NameTokens(string name)
    {
        var result = new List<string>();
        foreach (var token in InstallerMatcher.Tokenize(name))
        {
            if (token.Length < 2 || WeakTokens.Contains(token) || token.All(char.IsDigit)) continue;
            if (!result.Contains(token, StringComparer.OrdinalIgnoreCase)) result.Add(token);
        }
        return result;
    }

    private static string Compact(string value)
    {
        var chars = value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray();
        return new string(chars);
    }

    private void Add(string name, string? publisher, string? installLocation, string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        Count++;
        AddTokens(name);
        AddCompact(name);
        AddTokens(publisher);
        AddCompact(publisher);

        if (!string.IsNullOrWhiteSpace(installLocation))
        {
            try
            {
                var expanded = Environment.ExpandEnvironmentVariables(installLocation.Trim().Trim('"'));
                if (!expanded.Contains('%') && expanded.Length > 0)
                {
                    var leaf = Path.GetFileName(expanded.TrimEnd('\\', '/'));
                    AddTokens(leaf);
                    AddCompact(leaf);
                }
            }
            catch { }
        }

        if (!string.IsNullOrWhiteSpace(displayIcon))
        {
            try
            {
                var icon = displayIcon.Trim();
                if (icon.StartsWith('"'))
                {
                    int end = icon.IndexOf('"', 1);
                    if (end > 1) icon = icon[1..end];
                }
                else
                {
                    int comma = icon.IndexOf(',');
                    if (comma > 0) icon = icon[..comma];
                }
                icon = Environment.ExpandEnvironmentVariables(icon.Trim().Trim('"'));
                if (!icon.Contains('%') && icon.Length > 0)
                {
                    var stem = Path.GetFileNameWithoutExtension(icon);
                    AddTokens(stem);
                    AddCompact(stem);
                }
            }
            catch { }
        }
    }

    private void AddTokens(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var token in NameTokens(text)) _tokens.Add(token);
    }

    private void AddCompact(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var compact = Compact(text.Trim());
        if (compact.Length >= 4 && !_compacts.Contains(compact, StringComparer.OrdinalIgnoreCase)) _compacts.Add(compact);
    }

    private static bool IsTruthy(object? value) => value switch
    {
        int i => i != 0,
        long l => l != 0,
        string s => s.Equals("1", StringComparison.OrdinalIgnoreCase) || s.Equals("true", StringComparison.OrdinalIgnoreCase),
        _ => false
    };
}
