using System.Globalization;

namespace WinSweep.Core.Utilities;

public static class ByteFormatter
{
    private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };

    public static string Format(long bytes)
    {
        if (bytes <= 0) return "0 B";
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        string number;
        if (unit == 0)
            number = ((long)value).ToString(CultureInfo.InvariantCulture);
        else if (unit == 1)
            number = value >= 100 ? value.ToString("0", CultureInfo.InvariantCulture) : value.ToString("0.#", CultureInfo.InvariantCulture);
        else
            number = value >= 100 ? value.ToString("0", CultureInfo.InvariantCulture) : value.ToString("0.0#", CultureInfo.InvariantCulture);

        return $"{number} {Units[unit]}";
    }

    public static string FormatSigned(long bytes)
    {
        if (bytes == 0) return "0 B";
        return (bytes > 0 ? "+" : "-") + Format(Math.Abs(bytes));
    }
}
