using Microsoft.Win32;
using WinSweep.Core.Models;
using WinSweep.Core.Rules;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scanning;

public static class RegistryPathParser
{
    public static bool TryParse(string path, out RegistryHive hive, out string hiveLabel, out string subKey)
    {
        hive = RegistryHive.CurrentUser;
        hiveLabel = "HKCU";
        subKey = "";
        if (string.IsNullOrWhiteSpace(path)) return false;

        var trimmed = path.Trim();
        int slash = trimmed.IndexOf('\\');
        var root = slash < 0 ? trimmed : trimmed[..slash];
        subKey = slash < 0 ? "" : trimmed[(slash + 1)..].Trim('\\');

        switch (root.ToUpperInvariant())
        {
            case "HKCU":
            case "HKEY_CURRENT_USER":
                hive = RegistryHive.CurrentUser;
                hiveLabel = "HKCU";
                return subKey.Length > 0;
            case "HKLM":
            case "HKEY_LOCAL_MACHINE":
                hive = RegistryHive.LocalMachine;
                hiveLabel = "HKLM";
                return subKey.Length > 0;
            default:
                return false;
        }
    }

    public static RegistryKey OpenBase(RegistryHive hive) => RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
}

public static class RegistryScanner
{
    public static List<CleanItem> Scan(RegistryRule rule, ScanContext ctx, InstalledSoftwareIndex? software = null)
    {
        var items = new List<CleanItem>();
        if (!RegistryPathParser.TryParse(rule.Path, out var hive, out var hiveLabel, out var subKey))
        {
            ctx.AddWarning($"Registry rule '{rule.Id}' has an unsupported path: {rule.Path}");
            return items;
        }

        bool needsAdmin = hive == RegistryHive.LocalMachine;
        string fullPath = $"{hiveLabel}\\{subKey}";

        try
        {
            using var baseKey = RegistryPathParser.OpenBase(hive);
            switch (rule.Type)
            {
                case RegistryRuleType.Key:
                {
                    using var key = baseKey.OpenSubKey(subKey, writable: false);
                    if (key == null) break;
                    items.Add(NewRegistryItem(rule, ctx, rule.Name, fullPath, hiveLabel, subKey, ItemKind.RegistryKey, needsAdmin));
                    break;
                }
                case RegistryRuleType.Values:
                {
                    using var key = baseKey.OpenSubKey(subKey, writable: false);
                    if (key == null) break;
                    var protectedNames = rule.ProtectedValues
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var names = key.GetValueNames().Where(n => !protectedNames.Contains(n)).ToList();
                    if (names.Count == 0) break;
                    var item = NewRegistryItem(rule, ctx, rule.Name, fullPath, hiveLabel, subKey, ItemKind.RegistryValues, needsAdmin);
                    item.ValueNames = names;
                    item.EntryCount = names.Count;
                    items.Add(item);
                    break;
                }
                case RegistryRuleType.StaleMuiCache:
                {
                    using var key = baseKey.OpenSubKey(subKey, writable: false);
                    if (key == null) break;
                    var stale = new List<string>();
                    const string suffix = ".FriendlyAppName";
                    foreach (var valueName in key.GetValueNames())
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        string exePath;
                        if (valueName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        {
                            exePath = valueName[..^suffix.Length].Trim();
                        }
                        else
                        {
                            // Legacy MUICache keys use the executable path as the value name.
                            exePath = valueName.Trim();
                        }
                        if (exePath.Length == 0) continue;
                        try { exePath = Environment.ExpandEnvironmentVariables(exePath); }
                        catch { continue; }
                        if (!IsMissingLocalPath(exePath)) continue;
                        stale.Add(valueName);
                    }
                    if (stale.Count == 0) break;
                    var item = NewRegistryItem(rule, ctx, rule.Name, fullPath, hiveLabel, subKey, ItemKind.RegistryValues, needsAdmin);
                    item.ValueNames = stale;
                    item.EntryCount = stale.Count;
                    items.Add(item);
                    break;
                }
                case RegistryRuleType.StaleAppPaths:
                {
                    using var root = baseKey.OpenSubKey(subKey, writable: false);
                    if (root == null) break;
                    foreach (var name in root.GetSubKeyNames())
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            using var entry = root.OpenSubKey(name, writable: false);
                            if (entry == null) continue;
                            var target = entry.GetValue("") as string;
                            if (string.IsNullOrWhiteSpace(target)) continue;
                            var exe = ExtractExecutablePath(target);
                            if (string.IsNullOrWhiteSpace(exe)) continue;
                            try { exe = Environment.ExpandEnvironmentVariables(exe); }
                            catch { continue; }
                            if (!IsMissingLocalPath(exe)) continue;

                            var entrySubKey = $"{subKey}\\{name}";
                            var item = NewRegistryItem(rule, ctx, $"{name} (missing target)", $"{hiveLabel}\\{entrySubKey}", hiveLabel, entrySubKey, ItemKind.RegistryKey, needsAdmin);
                            item.Description = $"{rule.Description} Missing target: {target}";
                            items.Add(item);
                        }
                        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                        {
                            ctx.SkippedItems++;
                        }
                    }
                    break;
                }
                case RegistryRuleType.OrphanSoftware:
                {
                    using var root = baseKey.OpenSubKey(subKey, writable: false);
                    if (root == null) break;
                    var knowledge = ctx.Rules.LeftoverRules;
                    if (knowledge.Count == 0) break; // Without the safe knowledge base, do not guess.
                    software ??= InstalledSoftwareIndex.Load(ctx);
                    foreach (var name in root.GetSubKeyNames())
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        var candidate = LeftoverKnowledge.FindReportableCandidate(knowledge, software.IsLikelyInstalled, name, LeftoverScope.Registry);
                        if (candidate == null) continue; // Unknown, generic, protected or installed key: leave it alone.
                        var entrySubKey = $"{subKey}\\{name}";
                        var item = NewRegistryItem(rule, ctx, $"{name} (uninstalled app key)", $"{hiveLabel}\\{entrySubKey}", hiveLabel, entrySubKey, ItemKind.RegistryKey, needsAdmin);
                        var owner = string.IsNullOrWhiteSpace(candidate.Owner) ? "its app" : candidate.Owner;
                        item.Description = $"{rule.Description} Key named for {owner}, which is not in Installed apps. Review before removing.";
                        items.Add(item);
                    }
                    break;
                }
                case RegistryRuleType.StalePathValues:
                {
                    using var key = baseKey.OpenSubKey(subKey, writable: false);
                    if (key == null) break;
                    var stale = new List<string>();
                    foreach (var valueName in key.GetValueNames())
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        var valuePath = ExtractPathFromName(valueName);
                        if (valuePath == null) continue;
                        if (IsMissingLocalPath(valuePath)) stale.Add(valueName);
                    }
                    if (stale.Count == 0) break;
                    var item = NewRegistryItem(rule, ctx, rule.Name, fullPath, hiveLabel, subKey, ItemKind.RegistryValues, needsAdmin);
                    item.ValueNames = stale;
                    item.EntryCount = stale.Count;
                    items.Add(item);
                    break;
                }
                case RegistryRuleType.StaleExeKeys:
                {
                    using var root = baseKey.OpenSubKey(subKey, writable: false);
                    if (root == null) break;
                    foreach (var childName in root.GetSubKeyNames())
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            using var child = root.OpenSubKey(childName, writable: false);
                            if (child == null) continue;
                            string? exe = null;
                            foreach (var valueName in new[] { "ExecutablePath", "MatchedExeFullPath" })
                            {
                                exe = child.GetValue(valueName) as string;
                                if (!string.IsNullOrWhiteSpace(exe)) break;
                            }
                            if (string.IsNullOrWhiteSpace(exe)) continue;
                            var exePath = ExtractExecutablePath(exe);
                            if (string.IsNullOrWhiteSpace(exePath)) continue;
                            if (!IsMissingLocalPath(exePath)) continue;

                            var entrySubKey = $"{subKey}\\{childName}";
                            var item = NewRegistryItem(rule, ctx, $"{childName} (program missing)", $"{hiveLabel}\\{entrySubKey}", hiveLabel, entrySubKey, ItemKind.RegistryKey, needsAdmin);
                            item.Description = $"{rule.Description} Missing program: {exePath}";
                            items.Add(item);
                        }
                        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                        {
                            ctx.SkippedItems++;
                        }
                    }
                    break;
                }
                case RegistryRuleType.StaleRun:
                {
                    using var key = baseKey.OpenSubKey(subKey, writable: false);
                    if (key == null) break;
                    var stale = new List<string>();
                    foreach (var valueName in key.GetValueNames())
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        if (string.IsNullOrWhiteSpace(valueName)) continue;
                        var command = key.GetValue(valueName) as string;
                        if (string.IsNullOrWhiteSpace(command)) continue;
                        var exe = ExtractExecutablePath(command);
                        if (string.IsNullOrWhiteSpace(exe)) continue;
                        if (!Path.IsPathRooted(exe)) continue; // Relative commands are left alone.
                        if (IsMissingLocalPath(exe)) stale.Add(valueName);
                    }
                    if (stale.Count == 0) break;
                    var item = NewRegistryItem(rule, ctx, rule.Name, fullPath, hiveLabel, subKey, ItemKind.RegistryValues, needsAdmin);
                    item.ValueNames = stale;
                    item.EntryCount = stale.Count;
                    items.Add(item);
                    break;
                }
                case RegistryRuleType.OrphanUninstall:
                {
                    using var root = baseKey.OpenSubKey(subKey, writable: false);
                    if (root == null) break;
                    foreach (var name in root.GetSubKeyNames())
                    {
                        ctx.CancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            using var entry = root.OpenSubKey(name, writable: false);
                            if (entry == null) continue;
                            var displayName = entry.GetValue("DisplayName") as string;
                            if (string.IsNullOrWhiteSpace(displayName)) continue;
                            if (IsTruthy(entry.GetValue("SystemComponent")) || IsTruthy(entry.GetValue("WindowsInstaller")) || IsTruthy(entry.GetValue("NoRemove"))) continue;
                            if (!string.IsNullOrWhiteSpace(entry.GetValue("ParentKeyName") as string)) continue;
                            var releaseType = entry.GetValue("ReleaseType") as string ?? "";
                            if (releaseType.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
                                releaseType.Contains("Hotfix", StringComparison.OrdinalIgnoreCase)) continue;
                            if (displayName.StartsWith("Update for", StringComparison.OrdinalIgnoreCase) ||
                                displayName.StartsWith("Security Update for", StringComparison.OrdinalIgnoreCase) ||
                                displayName.StartsWith("Hotfix for", StringComparison.OrdinalIgnoreCase)) continue;

                            var uninstall = entry.GetValue("UninstallString") as string;
                            if (string.IsNullOrWhiteSpace(uninstall)) uninstall = entry.GetValue("QuietUninstallString") as string;
                            if (string.IsNullOrWhiteSpace(uninstall)) continue;
                            if (uninstall.Contains("msiexec", StringComparison.OrdinalIgnoreCase)) continue;

                            var exe = ExtractExecutablePath(uninstall);
                            if (string.IsNullOrWhiteSpace(exe)) continue;
                            try { exe = Environment.ExpandEnvironmentVariables(exe); }
                            catch { continue; }
                            if (!IsMissingLocalPath(exe)) continue;

                            var installLocation = entry.GetValue("InstallLocation") as string;
                            if (!string.IsNullOrWhiteSpace(installLocation))
                            {
                                try { installLocation = Environment.ExpandEnvironmentVariables(installLocation.Trim().Trim('"')); }
                                catch { installLocation = null; }
                                if (!string.IsNullOrWhiteSpace(installLocation) && !installLocation.Contains('%') && Directory.Exists(installLocation))
                                    continue;
                            }

                            var icon = entry.GetValue("DisplayIcon") as string;
                            if (!string.IsNullOrWhiteSpace(icon))
                            {
                                var iconPath = ExtractAnyPath(icon);
                                if (!string.IsNullOrWhiteSpace(iconPath))
                                {
                                    try { iconPath = Environment.ExpandEnvironmentVariables(iconPath); }
                                    catch { iconPath = null; }
                                    if (!string.IsNullOrWhiteSpace(iconPath) && !iconPath.Contains('%') && File.Exists(iconPath))
                                        continue;
                                }
                            }

                            var entrySubKey = $"{subKey}\\{name}";
                            var item = NewRegistryItem(rule, ctx, $"{displayName} (uninstaller missing)", $"{hiveLabel}\\{entrySubKey}", hiveLabel, entrySubKey, ItemKind.RegistryKey, needsAdmin);
                            item.Description = $"{rule.Description} Missing uninstaller: {exe}";
                            items.Add(item);
                        }
                        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                        {
                            ctx.SkippedItems++;
                        }
                    }
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            ctx.AddWarning($"Registry rule '{rule.Id}' could not be read: {ex.Message}");
        }

        return items;
    }

    private static CleanItem NewRegistryItem(RegistryRule rule, ScanContext ctx, string name, string location, string hiveLabel, string subKey, ItemKind kind, bool needsAdmin)
    {
        bool selected = rule.DefaultSelected;
        return new CleanItem
        {
            RuleId = rule.Id,
            Category = rule.Category,
            Name = name,
            Location = location,
            Description = rule.Description,
            Risk = rule.Risk,
            DefaultSelected = selected,
            Selected = selected,
            Kind = kind,
            NeedsAdmin = needsAdmin,
            RegistryHive = hiveLabel,
            RegistrySubKey = subKey,
            EntryCount = 1
        };
    }

    private static bool IsTruthy(object? value) => value switch
    {
        int i => i != 0,
        long l => l != 0,
        string s => s.Equals("1", StringComparison.OrdinalIgnoreCase) || s.Equals("true", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    /// <summary>
    /// True only when the path is a rooted path on a ready fixed local disk and the file or folder is gone.
    /// Paths on removable drives, network shares, unmounted drives or with unresolved variables are never
    /// treated as missing, because the target may simply be unavailable right now.
    /// </summary>
    public static bool IsMissingLocalPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string expanded;
        try { expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')); }
        catch { return false; }
        if (expanded.Contains('%')) return false;
        if (!Path.IsPathRooted(expanded)) return false;
        if (expanded.StartsWith(@"\\", StringComparison.Ordinal)) return false; // UNC network path.
        try
        {
            var root = Path.GetPathRoot(expanded);
            if (string.IsNullOrEmpty(root)) return false;
            var drive = new DriveInfo(root);
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady) return false;
            if (File.Exists(expanded) || Directory.Exists(expanded)) return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? ExtractPathFromName(string valueName)
    {
        var name = valueName.Trim();
        if (name.Length == 0) return null;
        const string suffix = ".FriendlyAppName";
        if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) name = name[..^suffix.Length].Trim();
        if (!Path.IsPathRooted(name)) return null;
        return name;
    }

    public static string? ExtractExecutablePath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var s = command.Trim();
        if (s.StartsWith('"'))
        {
            int end = s.IndexOf('"', 1);
            if (end > 1) return s[1..end];
        }
        int exe = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe >= 0) return s[..(exe + 4)].Trim().Trim('"');
        int space = s.IndexOf(' ');
        var first = space > 0 ? s[..space] : s;
        return first.Trim().Trim('"');
    }

    private static string? ExtractAnyPath(string value)
    {
        var s = value.Trim();
        if (s.StartsWith('"'))
        {
            int end = s.IndexOf('"', 1);
            if (end > 1) return s[1..end];
        }
        int best = -1;
        foreach (var ext in new[] { ".exe", ".ico", ".dll", ".png" })
        {
            int idx = s.IndexOf(ext, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0 && (best < 0 || idx + ext.Length < best)) best = idx + ext.Length;
        }
        if (best > 0) return s[..best].Trim().Trim('"');
        int comma = s.IndexOf(',');
        return (comma > 0 ? s[..comma] : s).Trim().Trim('"');
    }
}
