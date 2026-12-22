using System.Globalization;
using System.Text.Json;
using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Cleaning;

public static class BackupStore
{
    public static List<BackupInfo> List(string backupsDir)
    {
        var list = new List<BackupInfo>();
        if (!Directory.Exists(backupsDir)) return list;

        foreach (var path in Directory.EnumerateFiles(backupsDir).OrderByDescending(p => File.GetLastWriteTime(p)))
        {
            try
            {
                var info = new FileInfo(path);
                var ext = info.Extension.ToLowerInvariant();
                if (ext == ".reg")
                {
                    list.Add(new BackupInfo
                    {
                        Kind = BackupKind.RegistryBackup,
                        FilePath = path,
                        CreatedLocal = info.LastWriteTime,
                        SizeBytes = info.Length,
                        Summary = "Registry keys exported before cleaning."
                    });
                }
                else if (ext == ".json")
                {
                    var manifest = ReadManifest(path);
                    if (manifest == null) continue;
                    long registryEntries = manifest.RegistryKeysRemoved + manifest.RegistryValuesRemoved;
                    var parts = new List<string> { $"{ByteFormatter.Format(manifest.BytesFreed)} reclaimed", $"{manifest.FilesDeleted.ToString("N0", CultureInfo.InvariantCulture)} files" };
                    if (registryEntries > 0) parts.Add($"{registryEntries.ToString("N0", CultureInfo.InvariantCulture)} registry entries");
                    if (manifest.FilesSkipped > 0) parts.Add($"{manifest.FilesSkipped.ToString("N0", CultureInfo.InvariantCulture)} skipped");
                    if (manifest.Canceled) parts.Add("canceled");
                    list.Add(new BackupInfo
                    {
                        Kind = BackupKind.CleanupManifest,
                        FilePath = path,
                        CreatedLocal = manifest.FinishedAt == default ? info.LastWriteTime : manifest.FinishedAt.ToLocalTime(),
                        SizeBytes = info.Length,
                        Summary = string.Join(" · ", parts)
                    });
                }
            }
            catch
            {
                // Ignore files that are not readable backup records.
            }
        }

        return list.OrderByDescending(b => b.CreatedLocal).ToList();
    }

    public static CleanManifest? ReadManifest(string path)
    {
        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<CleanManifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return null;
        }
    }
}
