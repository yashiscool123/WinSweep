using WinSweep.Core.Cleaning;
using WinSweep.Core.Scanning;

namespace WinSweep.App;

/// <summary>Shared services and actions passed to the views.</summary>
public sealed class AppServices
{
    public required string BundledRulesDir { get; init; }
    public required string RulesDir { get; init; }
    public required string BackupsDir { get; init; }
    public required string DataDir { get; init; }
    public required ScanEngine Scanner { get; init; }
    public required CleanEngine Cleaner { get; init; }
    public required bool IsAdmin { get; init; }
    public required Action RequestElevation { get; init; }
    public SchedulerCoordinator Scheduler { get; set; } = null!;
}

public static class ShellActions
{
    public static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
        }
    }

    public static void ShowInExplorer(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
            else if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
        }
        catch
        {
        }
    }
}
