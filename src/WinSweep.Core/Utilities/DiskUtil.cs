using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinSweep.Core.Utilities;

public enum DiskKind
{
    Unknown,
    HardDisk,
    SolidState
}

/// <summary>
/// Detects whether the disk that holds a path is a spinning hard disk or a solid-state disk.
/// Detection uses the Windows storage seek-penalty property and needs no administrator rights.
/// Results are cached per volume root.
/// </summary>
public static class DiskUtil
{
    private const uint FileReadAttributes = 0x80;
    private const uint FileShareRead = 1;
    private const uint FileShareWrite = 2;
    private const uint OpenExisting = 3;
    private const uint IoctlStorageQueryProperty = 0x002D1400;
    private const uint IoctlVolumeGetVolumeDiskExtents = 0x00560000;
    private const int StorageDeviceSeekPenaltyProperty = 7;
    private const int PropertyStandardQuery = 0;

    private static readonly ConcurrentDictionary<string, DiskKind> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static DiskKind GetDiskKind(string path)
    {
        string root;
        try { root = Path.GetPathRoot(Path.GetFullPath(path)) ?? ""; }
        catch { return DiskKind.Unknown; }
        if (root.Length < 3) return DiskKind.Unknown;
        if (root.StartsWith(@"\\", StringComparison.Ordinal)) return DiskKind.Unknown; // UNC or device path.
        return Cache.GetOrAdd(root, DetectForRoot);
    }

    public static bool IsHardDisk(string path) => GetDiskKind(path) == DiskKind.HardDisk;

    /// <summary>Worker count for a folder scan on the disk that holds the path.</summary>
    public static int ScanWorkers(string path) => WorkersForKind(GetDiskKind(path), Environment.ProcessorCount);

    public static int WorkersForKind(DiskKind kind, int logicalProcessors)
    {
        // Spinning disks lose time when several readers move the head at the same time.
        if (kind == DiskKind.HardDisk) return 1;
        return Math.Clamp(logicalProcessors - 1, 2, 8);
    }

    private static DiskKind DetectForRoot(string root)
    {
        string volume = @"\\.\" + root.TrimEnd('\\');
        using var volumeHandle = OpenDevice(volume);
        if (!volumeHandle.IsInvalid)
        {
            var kind = QuerySeekPenalty(volumeHandle);
            if (kind != DiskKind.Unknown) return kind;

            int diskNumber = QueryDiskNumber(volumeHandle);
            if (diskNumber >= 0)
            {
                using var physical = OpenDevice(@"\\.\PhysicalDrive" + diskNumber);
                if (!physical.IsInvalid)
                {
                    kind = QuerySeekPenalty(physical);
                    if (kind != DiskKind.Unknown) return kind;
                }
            }
        }
        return DiskKind.Unknown;
    }

    private static SafeFileHandle OpenDevice(string devicePath)
    {
        var handle = CreateFileW(devicePath, FileReadAttributes, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (!handle.IsInvalid) return handle;
        handle.Dispose();
        return CreateFileW(devicePath, 0, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
    }

    private static DiskKind QuerySeekPenalty(SafeFileHandle handle)
    {
        try
        {
            var query = new byte[12];
            BitConverter.GetBytes(StorageDeviceSeekPenaltyProperty).CopyTo(query, 0);
            BitConverter.GetBytes(PropertyStandardQuery).CopyTo(query, 4);
            var output = new byte[12];
            if (!DeviceIoControl(handle, IoctlStorageQueryProperty, query, query.Length, output, output.Length, out int returned, IntPtr.Zero))
                return DiskKind.Unknown;
            if (returned < 9) return DiskKind.Unknown;
            return output[8] != 0 ? DiskKind.HardDisk : DiskKind.SolidState;
        }
        catch
        {
            return DiskKind.Unknown;
        }
    }

    private static int QueryDiskNumber(SafeFileHandle handle)
    {
        try
        {
            var output = new byte[64];
            if (!DeviceIoControl(handle, IoctlVolumeGetVolumeDiskExtents, null, 0, output, output.Length, out int returned, IntPtr.Zero))
                return -1;
            // VOLUME_DISK_EXTENTS: DWORD NumberOfDiskExtents, DWORD padding, first DISK_EXTENT.DiskNumber.
            if (returned < 12 || BitConverter.ToInt32(output, 0) < 1) return -1;
            return BitConverter.ToInt32(output, 8);
        }
        catch
        {
            return -1;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice, uint dwIoControlCode, byte[]? lpInBuffer, int nInBufferSize,
        byte[] lpOutBuffer, int nOutBufferSize, out int lpBytesReturned, IntPtr lpOverlapped);
}
