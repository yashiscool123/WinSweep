using System.Runtime.InteropServices;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Scheduling;

public enum WindowsServiceState
{
    NotInstalled,
    Stopped,
    StartPending,
    StopPending,
    Running,
    Paused,
    Unknown
}

/// <summary>Installs, starts, stops, removes and queries the WinSweepScheduler Windows service.</summary>
public static class WindowsServiceControl
{
    public const string ServiceName = "WinSweepScheduler";
    public const string DisplayName = "WinSweep Scheduler";
    public const string Description = "Runs scheduled WinSweep cleanup for the user who turned on the scheduler service.";

    private const uint SC_MANAGER_ALL_ACCESS = 0xF003F;
    private const uint SC_MANAGER_CONNECT = 0x0001;
    private const uint SERVICE_ALL_ACCESS = 0xF01FF;
    private const uint SERVICE_QUERY_STATUS = 0x0004;
    private const uint SERVICE_START = 0x0010;
    private const uint SERVICE_STOP = 0x0020;
    private const uint SERVICE_CHANGE_CONFIG = 0x0002;
    private const uint SERVICE_WIN32_OWN_PROCESS = 0x00000010;
    private const uint SERVICE_AUTO_START = 0x00000002;
    private const uint SERVICE_ERROR_NORMAL = 0x00000001;
    private const uint SERVICE_NO_CHANGE = 0xFFFFFFFF;
    private const uint SERVICE_CONTROL_STOP = 0x00000001;
    private const uint SERVICE_CONFIG_DESCRIPTION = 1;
    private const int ERROR_SERVICE_DOES_NOT_EXIST = 1060;
    private const int ERROR_SERVICE_ALREADY_RUNNING = 1056;

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_DESCRIPTION
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string lpDescription;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateServiceW(
        IntPtr scManager, string serviceName, string displayName,
        uint desiredAccess, uint serviceType, uint startType, uint errorControl,
        string binaryPathName, string? loadOrderGroup, IntPtr tagId,
        string? dependencies, string? serviceStartName, string? password);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ChangeServiceConfigW(
        IntPtr service, uint serviceType, uint startType, uint errorControl,
        string binaryPathName, string? loadOrderGroup, IntPtr tagId,
        string? dependencies, string? serviceStartName, string? password, string displayName);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ChangeServiceConfig2W(IntPtr service, uint infoLevel, ref SERVICE_DESCRIPTION info);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool StartServiceW(IntPtr service, uint numArgs, IntPtr[]? args);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool ControlService(IntPtr service, uint control, out SERVICE_STATUS status);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(IntPtr service, out SERVICE_STATUS status);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DeleteService(IntPtr service);

    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(IntPtr handle);

    public static WindowsServiceState Query()
    {
        IntPtr scm = IntPtr.Zero, service = IntPtr.Zero;
        try
        {
            scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) return WindowsServiceState.Unknown;
            service = OpenServiceW(scm, ServiceName, SERVICE_QUERY_STATUS);
            if (service == IntPtr.Zero)
                return Marshal.GetLastWin32Error() == ERROR_SERVICE_DOES_NOT_EXIST ? WindowsServiceState.NotInstalled : WindowsServiceState.Unknown;
            if (!QueryServiceStatus(service, out var status)) return WindowsServiceState.Unknown;
            return status.dwCurrentState switch
            {
                1 => WindowsServiceState.Stopped,
                2 => WindowsServiceState.StartPending,
                3 => WindowsServiceState.StopPending,
                4 => WindowsServiceState.Running,
                7 => WindowsServiceState.Paused,
                _ => WindowsServiceState.Unknown
            };
        }
        catch
        {
            return WindowsServiceState.Unknown;
        }
        finally
        {
            if (service != IntPtr.Zero) CloseServiceHandle(service);
            if (scm != IntPtr.Zero) CloseServiceHandle(scm);
        }
    }

    /// <summary>Creates the service or updates its binary path and start type. Needs administrator rights.</summary>
    public static bool EnsureInstalled(string exePath, string args, out string error)
    {
        error = "";
        IntPtr scm = IntPtr.Zero, service = IntPtr.Zero;
        try
        {
            var binaryPath = $"\"{exePath}\" {args}".Trim();
            scm = OpenSCManagerW(null, null, SC_MANAGER_ALL_ACCESS);
            if (scm == IntPtr.Zero)
            {
                error = "Could not open the Windows service manager (error " + Marshal.GetLastWin32Error() + ").";
                return false;
            }

            service = OpenServiceW(scm, ServiceName, SERVICE_ALL_ACCESS);
            if (service == IntPtr.Zero)
            {
                int openError = Marshal.GetLastWin32Error();
                if (openError != ERROR_SERVICE_DOES_NOT_EXIST)
                {
                    error = "Could not open the existing service (error " + openError + ").";
                    return false;
                }

                service = CreateServiceW(
                    scm, ServiceName, DisplayName, SERVICE_ALL_ACCESS,
                    SERVICE_WIN32_OWN_PROCESS, SERVICE_AUTO_START, SERVICE_ERROR_NORMAL,
                    binaryPath, null, IntPtr.Zero, null, null, null);
                if (service == IntPtr.Zero)
                {
                    error = "Could not create the service (error " + Marshal.GetLastWin32Error() + ").";
                    return false;
                }
            }
            else if (!ChangeServiceConfigW(
                         service, SERVICE_NO_CHANGE, SERVICE_AUTO_START, SERVICE_NO_CHANGE,
                         binaryPath, null, IntPtr.Zero, null, null, null, DisplayName))
            {
                error = "Could not update the service (error " + Marshal.GetLastWin32Error() + ").";
                return false;
            }

            var description = new SERVICE_DESCRIPTION { lpDescription = Description };
            ChangeServiceConfig2W(service, SERVICE_CONFIG_DESCRIPTION, ref description);

            if (!StartServiceW(service, 0, null))
            {
                int startError = Marshal.GetLastWin32Error();
                if (startError != ERROR_SERVICE_ALREADY_RUNNING)
                {
                    error = "The service was installed but could not start (error " + startError + ").";
                    return false;
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (service != IntPtr.Zero) CloseServiceHandle(service);
            if (scm != IntPtr.Zero) CloseServiceHandle(scm);
        }
    }

    /// <summary>Stops and removes the service. Needs administrator rights.</summary>
    public static bool Remove(out string error)
    {
        error = "";
        IntPtr scm = IntPtr.Zero, service = IntPtr.Zero;
        try
        {
            scm = OpenSCManagerW(null, null, SC_MANAGER_ALL_ACCESS);
            if (scm == IntPtr.Zero)
            {
                error = "Could not open the Windows service manager (error " + Marshal.GetLastWin32Error() + ").";
                return false;
            }
            service = OpenServiceW(scm, ServiceName, SERVICE_STOP | SERVICE_QUERY_STATUS | 0x00010000 /* DELETE */);
            if (service == IntPtr.Zero)
            {
                int openError = Marshal.GetLastWin32Error();
                if (openError == ERROR_SERVICE_DOES_NOT_EXIST) return true;
                error = "Could not open the service (error " + openError + ").";
                return false;
            }

            if (QueryServiceStatus(service, out var status) && status.dwCurrentState != 1)
            {
                ControlService(service, SERVICE_CONTROL_STOP, out _);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 10000)
                {
                    Thread.Sleep(300);
                    if (!QueryServiceStatus(service, out status) || status.dwCurrentState == 1) break;
                }
            }

            if (!DeleteService(service))
            {
                int deleteError = Marshal.GetLastWin32Error();
                if (deleteError != ERROR_SERVICE_DOES_NOT_EXIST)
                {
                    error = "Could not remove the service (error " + deleteError + ").";
                    return false;
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (service != IntPtr.Zero) CloseServiceHandle(service);
            if (scm != IntPtr.Zero) CloseServiceHandle(scm);
        }
    }
}

/// <summary>Native service dispatcher so WinSweep.exe can run as the WinSweepScheduler service.</summary>
public static class WindowsServiceHost
{
    private const uint SERVICE_WIN32_OWN_PROCESS = 0x10;
    private const uint SERVICE_START_PENDING = 2;
    private const uint SERVICE_STOPPED = 1;
    private const uint SERVICE_RUNNING = 4;
    private const uint SERVICE_ACCEPT_STOP = 0x1;
    private const uint SERVICE_ACCEPT_SHUTDOWN = 0x4;
    private const uint SERVICE_CONTROL_STOP = 1;
    private const uint SERVICE_CONTROL_INTERROGATE = 4;
    private const uint SERVICE_CONTROL_SHUTDOWN = 5;
    private const int ERROR_FAILED_SERVICE_CONTROLLER_CONNECT = 1063;

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_TABLE_ENTRY
    {
        public IntPtr lpServiceName;
        public IntPtr lpServiceProc;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void ServiceMainDelegate(int argc, IntPtr argv);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate IntPtr HandlerExDelegate(uint control, uint eventType, IntPtr eventData, IntPtr context);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool StartServiceCtrlDispatcherW([In] SERVICE_TABLE_ENTRY[] serviceTable);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr RegisterServiceCtrlHandlerExW(string serviceName, HandlerExDelegate handler, IntPtr context);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetServiceStatus(IntPtr statusHandle, ref SERVICE_STATUS status);

    /// <summary>Runs the service loop. Returns 0 after a clean service stop, non-zero otherwise.</summary>
    public static int Run(string serviceName, Action<CancellationToken> runLoop)
    {
        var cts = new CancellationTokenSource();
        IntPtr statusHandle = IntPtr.Zero;
        uint currentState = SERVICE_START_PENDING;
        uint controlsAccepted = 0;

        void ApplyStatus(uint state, uint accepted, uint waitHint = 0)
        {
            currentState = state;
            controlsAccepted = accepted;
            if (statusHandle == IntPtr.Zero) return;
            var status = new SERVICE_STATUS
            {
                dwServiceType = SERVICE_WIN32_OWN_PROCESS,
                dwCurrentState = state,
                dwControlsAccepted = accepted,
                dwWin32ExitCode = 0,
                dwServiceSpecificExitCode = 0,
                dwCheckPoint = 0,
                dwWaitHint = waitHint
            };
            SetServiceStatus(statusHandle, ref status);
        }

        HandlerExDelegate handler = (control, _, _, _) =>
        {
            switch (control)
            {
                case SERVICE_CONTROL_STOP:
                case SERVICE_CONTROL_SHUTDOWN:
                    ApplyStatus(3 /* STOP_PENDING */, 0, 5000);
                    try { cts.Cancel(); } catch { }
                    break;
                case SERVICE_CONTROL_INTERROGATE:
                    ApplyStatus(currentState, controlsAccepted);
                    break;
            }
            return IntPtr.Zero;
        };

        ServiceMainDelegate main = (_, _) =>
        {
            statusHandle = RegisterServiceCtrlHandlerExW(serviceName, handler, IntPtr.Zero);
            if (statusHandle == IntPtr.Zero) return;
            ApplyStatus(SERVICE_START_PENDING, 0, 3000);
            ApplyStatus(SERVICE_RUNNING, SERVICE_ACCEPT_STOP | SERVICE_ACCEPT_SHUTDOWN);
            try
            {
                runLoop(cts.Token);
            }
            catch (Exception ex)
            {
                ServiceLog.Write("Service loop error: " + ex);
            }
            ApplyStatus(SERVICE_STOPPED, 0);
        };

        var namePtr = Marshal.StringToHGlobalUni(serviceName);
        try
        {
            var table = new[]
            {
                new SERVICE_TABLE_ENTRY { lpServiceName = namePtr, lpServiceProc = Marshal.GetFunctionPointerForDelegate(main) },
                new SERVICE_TABLE_ENTRY { lpServiceName = IntPtr.Zero, lpServiceProc = IntPtr.Zero }
            };
            if (!StartServiceCtrlDispatcherW(table))
            {
                int error = Marshal.GetLastWin32Error();
                if (error != ERROR_FAILED_SERVICE_CONTROLLER_CONNECT)
                    ServiceLog.Write("Service dispatcher failed with error " + error + ".");
                return 1;
            }
            GC.KeepAlive(main);
            GC.KeepAlive(handler);
            return 0;
        }
        finally
        {
            Marshal.FreeHGlobal(namePtr);
            cts.Dispose();
        }
    }
}

/// <summary>Background loop of the WinSweepScheduler service.</summary>
public static class ServiceRuntime
{
    public static void Run(CancellationToken ct, string? exeDir = null)
    {
        exeDir ??= AppContext.BaseDirectory;
        ServiceLog.Write("Service started.");
        var wake = TimeSpan.FromSeconds(20);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = SchedulerService.Tick(DateTime.UtcNow, exeDir);
                if (result != null)
                    ServiceLog.Write("Run finished: " + result.Summary);
            }
            catch (Exception ex)
            {
                ServiceLog.Write("Tick failed: " + ex.Message);
            }
            try { ct.WaitHandle.WaitOne(wake); } catch { }
        }
        ServiceLog.Write("Service stopped.");
    }
}
