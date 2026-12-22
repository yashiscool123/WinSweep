using System.Globalization;
using System.Text.RegularExpressions;

namespace WinSweep.Core.Utilities;

public static partial class VersionUtil
{
    [GeneratedRegex(@"(?<![\d.])\d+(?:\.\d+){1,3}(?![\d.])")]
    private static partial Regex LooseVersionRegex();

    public static Version? ParseLoose(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = LooseVersionRegex().Match(text);
        if (!match.Success) return null;
        return TryParseVersion(match.Value);
    }

    public static Version? TryParseVersion(string text)
    {
        if (!Version.TryParse(text.Trim(), out var version)) return null;
        return Pad(version);
    }

    public static Version Pad(Version version) =>
        new(
            Math.Max(version.Major, 0),
            Math.Max(version.Minor, 0),
            Math.Max(version.Build, 0),
            Math.Max(version.Revision, 0));

    public static int Compare(Version a, Version b) => Pad(a).CompareTo(Pad(b));

    public static string Compact(Version version)
    {
        var v = Pad(version);
        if (v.Revision > 0) return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
        if (v.Build > 0) return $"{v.Major}.{v.Minor}.{v.Build}";
        return $"{v.Major}.{v.Minor}";
    }

    public static bool TryParseDriverDate(string? text, out DateTime date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var formats = new[]
        {
            "MM/dd/yyyy", "M/d/yyyy", "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "yyyy/MM/dd",
            "MM-dd-yyyy", "dd-MM-yyyy", "MM.dd.yyyy", "dd.MM.yyyy"
        };
        return DateTime.TryParseExact(text.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ||
               DateTime.TryParse(text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }
}
