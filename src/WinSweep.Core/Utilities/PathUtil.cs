using WinSweep.Core.Models;

namespace WinSweep.Core.Utilities;

public static class PathUtil
{
    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(root) && full.Equals(root, StringComparison.OrdinalIgnoreCase))
            return full;
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    public static bool IsUnderOrEqual(string path, string parent)
    {
        var p = Normalize(path);
        var n = Normalize(parent);
        if (p.Equals(n, StringComparison.OrdinalIgnoreCase)) return true;
        return p.Length > n.Length &&
               p.StartsWith(n, StringComparison.OrdinalIgnoreCase) &&
               p[n.Length] == Path.DirectorySeparatorChar;
    }

    public static bool IsReparsePoint(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch { return true; }
    }

    public static bool NeedsAdminForPath(string path)
    {
        var p = Normalize(path);
        var windows = Normalize(AppPaths.WindowsDir);
        var programData = Normalize(AppPaths.ProgramDataDir);
        var systemDrive = Normalize(AppPaths.SystemDriveRoot);

        if (p.Equals(windows, StringComparison.OrdinalIgnoreCase) || IsUnderOrEqual(p, windows)) return true;
        if (IsUnderOrEqual(p, programData)) return true;

        foreach (var name in new[] { "Windows.old", "$WINDOWS.~BT", "$WINDOWS.~WS", "$WinREAgent" })
        {
            var candidate = Path.Combine(AppPaths.SystemDriveRoot, name);
            if (IsUnderOrEqual(p, candidate)) return true;
        }

        // Anything at the root of a drive (other than a user folder) needs elevation.
        var root = Path.GetPathRoot(p);
        if (!string.IsNullOrEmpty(root) && p.Length <= root.Length + 2 && !p.Equals(systemDrive, StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    /// <summary>True for folders whose contents must never be treated as junk by a broad rule.</summary>
    public static bool IsProtectedRoot(string path)
    {
        var p = Normalize(path);
        var driveRoot = Path.GetPathRoot(p);
        if (!string.IsNullOrEmpty(driveRoot) && p.Equals(Normalize(driveRoot), StringComparison.OrdinalIgnoreCase)) return true;

        var protectedPaths = new List<string?>
        {
            AppPaths.WindowsDir,
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.SystemX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            AppPaths.ProgramDataDir,
            AppPaths.UserProfile,
            AppPaths.LocalAppData,
            AppPaths.RoamingAppData,
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) is { Length: > 0 } up ? Path.Combine(up, "Downloads") : null,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) is { Length: > 0 } up2 ? Path.Combine(up2, "OneDrive") : null
        };

        foreach (var candidate in protectedPaths)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            if (p.Equals(Normalize(candidate), StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static bool IsAdmin()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static string FriendlyPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        var p = path;
        void Swap(string root, string token)
        {
            if (!string.IsNullOrEmpty(root) && p.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                p = token + p[root.Length..];
        }
        Swap(Normalize(AppPaths.LocalAppData), "%LOCALAPPDATA%");
        Swap(Normalize(AppPaths.RoamingAppData), "%APPDATA%");
        Swap(Normalize(AppPaths.UserProfile), "%USERPROFILE%");
        Swap(Normalize(AppPaths.WindowsDir), "%WINDIR%");
        Swap(Normalize(AppPaths.ProgramDataDir), "%PROGRAMDATA%");
        return p;
    }
}

public static class DriveUtil
{
    public static List<DriveSummary> GetFixedDrives()
    {
        var list = new List<DriveSummary>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                    var root = d.RootDirectory.FullName;
                    list.Add(new DriveSummary(
                        root,
                        d.Name.TrimEnd('\\'),
                        string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel,
                        d.TotalSize,
                        d.AvailableFreeSpace));
                }
                catch
                {
                    // Skip drives that disappear or cannot be queried.
                }
            }
        }
        catch
        {
        }
        return list.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static long? GetFreeSpace(string root)
    {
        try { return new DriveInfo(root).AvailableFreeSpace; }
        catch { return null; }
    }

    /// <summary>Normalizes selected paths or drive roots to one unique drive root per drive.</summary>
    public static List<string> ResolveDriveRoots(IEnumerable<string> paths)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            try
            {
                var full = Path.GetFullPath(path);
                var root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root)) continue;
                var normalized = PathUtil.Normalize(root);
                if (seen.Add(normalized)) result.Add(normalized);
            }
            catch
            {
                // Ignore invalid selected paths.
            }
        }
        return result;
    }
}
