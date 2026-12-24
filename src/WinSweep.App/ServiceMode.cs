using WinSweep.Core.Scheduling;
using WinSweep.Core.Utilities;

namespace WinSweep.App;

/// <summary>Runs the Windows service and the elevated install/remove helpers. No UI in these modes.</summary>
internal static class ServiceMode
{
    /// <summary>Entry point when the Service Control Manager starts WinSweep.exe with --service.</summary>
    public static int RunService()
    {
        return WindowsServiceHost.Run(WindowsServiceControl.ServiceName, ct => ServiceRuntime.Run(ct));
    }

    /// <summary>Elevated helper: saves the service pointer and creates or updates the service.</summary>
    public static int InstallHelper(string pendingPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(pendingPath) || !File.Exists(pendingPath))
            {
                ServiceLog.Write("Install failed: pending config file was not found.");
                return 2;
            }
            var pointer = ServicePointerStore.Load(pendingPath);
            if (pointer == null || !pointer.IsValid())
            {
                ServiceLog.Write("Install failed: pending config is not valid.");
                return 2;
            }
            var exe = !string.IsNullOrWhiteSpace(pointer.AppExePath) ? pointer.AppExePath : Environment.ProcessPath ?? "";
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                ServiceLog.Write("Install failed: app exe was not found.");
                return 3;
            }
            pointer.AppExePath = exe;
            ServicePointerStore.Save(pointer);
            if (!WindowsServiceControl.EnsureInstalled(exe, "--service", out var error))
            {
                ServiceLog.Write("Install failed: " + error);
                return 4;
            }
            ServiceLog.Write("Service installed for " + pointer.TargetUserProfile + " (" + exe + ").");
            return 0;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Install error: " + ex);
            return 1;
        }
    }

    /// <summary>Elevated helper: stops and removes the service and the service pointer.</summary>
    public static int RemoveHelper()
    {
        try
        {
            if (!WindowsServiceControl.Remove(out var error))
            {
                ServiceLog.Write("Remove failed: " + error);
                return 2;
            }
            // Remove the service pointer, log files and the folder when it is empty, so no
            // service data stays behind after the user removes the service.
            var serviceDir = ServicePointerStore.ProgramDataDir;
            if (Directory.Exists(serviceDir))
            {
                foreach (var name in new[] { "service.json", "service.log", "service.log.old" })
                {
                    try
                    {
                        var file = Path.Combine(serviceDir, name);
                        if (File.Exists(file)) File.Delete(file);
                    }
                    catch { }
                }
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(serviceDir).Any()) Directory.Delete(serviceDir);
                }
                catch { }
            }
            return 0;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Remove error: " + ex);
            return 1;
        }
    }
}
