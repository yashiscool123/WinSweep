using System.Runtime.InteropServices;

namespace WinSweep.Core.Scheduling;

/// <summary>User idle time for the current interactive session.</summary>
public static class IdleUtil
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    [DllImport("kernel32.dll")]
    private static extern uint GetTickCount();

    /// <summary>Time since the last keyboard or mouse input in this session. Returns zero on failure.</summary>
    public static TimeSpan GetIdleTime()
    {
        try
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
            uint now = GetTickCount();
            uint idleMs = unchecked(now - info.dwTime);
            return TimeSpan.FromMilliseconds(idleMs);
        }
        catch
        {
            return TimeSpan.Zero;
        }
    }
}

/// <summary>Power status for the battery rule.</summary>
public static class PowerUtil
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    /// <summary>True only when Windows reports that the PC runs on battery power.</summary>
    public static bool IsOnBattery()
    {
        try
        {
            if (!GetSystemPowerStatus(out var status)) return false;
            return status.ACLineStatus == 0;
        }
        catch
        {
            return false;
        }
    }
}
