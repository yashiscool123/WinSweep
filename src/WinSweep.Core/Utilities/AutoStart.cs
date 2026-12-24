using Microsoft.Win32;

namespace WinSweep.Core.Utilities;

/// <summary>Per-user sign-in entry for the tray app (HKCU Run). Opt-in only.</summary>
public static class StartupRegistration
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "WinSweep";
    public const string BackgroundArgument = "--background";

    public static string BuildCommand(string exePath, string extraArgs = BackgroundArgument) =>
        $"\"{exePath}\" {extraArgs}";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled, string? exePath = null)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key == null) return false;
            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }

            exePath ??= Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return false;
            key.SetValue(ValueName, BuildCommand(exePath), RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
