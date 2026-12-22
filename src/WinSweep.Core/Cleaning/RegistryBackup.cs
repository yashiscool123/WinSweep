using System.Globalization;
using System.Text;
using Microsoft.Win32;
using WinSweep.Core.Models;
using WinSweep.Core.Scanning;
using WinSweep.Core.Utilities;

namespace WinSweep.Core.Cleaning;

public sealed class RegistryBackupResult
{
    public string? FilePath { get; set; }
    public HashSet<string> BackedUpItemIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Errors { get; } = new();
}

/// <summary>Writes selected registry keys and their subkeys to a single .reg version 5 file.</summary>
public static class RegistryBackup
{
    public static RegistryBackupResult WriteBackup(IReadOnlyList<CleanItem> items, string filePath)
    {
        var result = new RegistryBackupResult();
        var temp = filePath + ".tmp";
        var exported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(fs, new UnicodeEncoding(bigEndian: false, byteOrderMark: true), 8192, leaveOpen: true))
            {
                writer.NewLine = "\r\n";
                writer.WriteLine("Windows Registry Editor Version 5.00");
                writer.WriteLine();

                foreach (var item in items)
                {
                    if (!RegistryPathParser.TryParse(item.RegistryPath, out var hive, out var hiveLabel, out var subKey))
                    {
                        result.Errors.Add($"Unsupported registry path: {item.RegistryPath}");
                        continue;
                    }

                    try
                    {
                        using var baseKey = RegistryPathParser.OpenBase(hive);
                        using var key = baseKey.OpenSubKey(subKey, writable: false);
                        if (key == null)
                        {
                            // The key is already gone. There is nothing to back up or delete.
                            result.BackedUpItemIds.Add(item.Id);
                            continue;
                        }

                        var regRoot = hive == RegistryHive.CurrentUser ? "HKEY_CURRENT_USER" : "HKEY_LOCAL_MACHINE";
                        var regPath = regRoot + "\\" + subKey;
                        if (!exported.Add(regPath))
                        {
                            // The same key was already written by another selected item.
                            result.BackedUpItemIds.Add(item.Id);
                            continue;
                        }

                        int start = (int)fs.Position;
                        try
                        {
                            WriteKey(writer, key, regPath);
                            writer.Flush();
                            result.BackedUpItemIds.Add(item.Id);
                        }
                        catch (Exception ex)
                        {
                            // Roll back a partially written key so the backup file stays valid.
                            fs.SetLength(start);
                            fs.Position = start;
                            exported.Remove(regPath);
                            result.Errors.Add($"Backup failed for {hiveLabel}\\{subKey}: {ex.Message}");
                        }
                    }
                    catch (Exception ex)
                    {
                        result.Errors.Add($"Backup failed for {item.RegistryPath}: {ex.Message}");
                    }
                }

                writer.Flush();
                fs.Flush(flushToDisk: true);
            }

            if (result.BackedUpItemIds.Count == 0)
            {
                try { File.Delete(temp); } catch { }
                result.Errors.Add("No selected registry key could be backed up. No registry entries were changed.");
                return result;
            }

            File.Move(temp, filePath, overwrite: true);
            result.FilePath = filePath;
        }
        catch (Exception ex)
        {
            result.Errors.Add("Registry backup file could not be written: " + ex.Message);
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }

        return result;
    }

    private static void WriteKey(StreamWriter writer, RegistryKey key, string regPath)
    {
        writer.WriteLine($"[{regPath}]");
        foreach (var valueName in key.GetValueNames())
        {
            object? value;
            RegistryValueKind kind;
            try
            {
                value = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                kind = key.GetValueKind(valueName);
            }
            catch
            {
                continue;
            }

            var name = valueName.Length == 0 ? "@" : $"\"{EscapeString(valueName)}\"";
            writer.WriteLine($"{name}={FormatValue(value, kind)}");
        }
        writer.WriteLine();

        foreach (var subName in key.GetSubKeyNames())
        {
            using var sub = key.OpenSubKey(subName, writable: false);
            if (sub == null) continue;
            WriteKey(writer, sub, regPath + "\\" + subName);
        }
    }

    public static string EscapeString(string value)
    {
        var sb = new StringBuilder(value.Length + 8);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\0': sb.Append("\\0"); break;
                default: sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }

    public static string FormatValue(object? value, RegistryValueKind kind)
    {
        switch (kind)
        {
            case RegistryValueKind.String:
                return $"\"{EscapeString(value as string ?? "")}\"";
            case RegistryValueKind.ExpandString:
                return Hex(2, Encoding.Unicode.GetBytes((value as string ?? "") + "\0"));
            case RegistryValueKind.MultiString:
            {
                var parts = value as string[] ?? Array.Empty<string>();
                var sb = new StringBuilder();
                foreach (var part in parts) sb.Append(part).Append('\0');
                sb.Append('\0');
                return Hex(7, Encoding.Unicode.GetBytes(sb.ToString()));
            }
            case RegistryValueKind.DWord:
            {
                uint dword;
                try { dword = unchecked((uint)Convert.ToInt32(value, CultureInfo.InvariantCulture)); }
                catch { dword = 0; }
                return "dword:" + dword.ToString("x8", CultureInfo.InvariantCulture);
            }
            case RegistryValueKind.QWord:
            {
                ulong qword;
                try { qword = unchecked((ulong)Convert.ToInt64(value, CultureInfo.InvariantCulture)); }
                catch { qword = 0; }
                return Hex(11, BitConverter.GetBytes(qword));
            }
            case RegistryValueKind.Binary:
                return Hex(-1, value as byte[] ?? Array.Empty<byte>());
            case RegistryValueKind.None:
                return Hex(0, value as byte[] ?? Array.Empty<byte>());
            default:
                if (value is byte[] bytes) return Hex((int)kind, bytes);
                if (value is string s) return $"\"{EscapeString(s)}\"";
                if (value is int i) return "dword:" + unchecked((uint)i).ToString("x8", CultureInfo.InvariantCulture);
                return Hex((int)kind, Array.Empty<byte>());
        }
    }

    private static string Hex(int type, byte[] bytes)
    {
        var prefix = type switch
        {
            -1 => "hex:",
            0 => "hex(0):",
            2 => "hex(2):",
            7 => "hex(7):",
            11 => "hex(b):",
            _ => $"hex({type}):"
        };
        if (bytes.Length == 0) return prefix;
        return prefix + string.Join(",", bytes.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
    }
}
