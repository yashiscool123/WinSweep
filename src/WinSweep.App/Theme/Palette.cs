using System.Drawing.Drawing2D;

namespace WinSweep.App.Theme;

public static class Palette
{
    public static readonly Color Bg = Hex("#0B1117");
    public static readonly Color Sidebar = Hex("#0D151D");
    public static readonly Color Surface = Hex("#121C26");
    public static readonly Color Surface2 = Hex("#172430");
    public static readonly Color Surface3 = Hex("#1D2D3C");
    public static readonly Color Hover = Hex("#213345");
    public static readonly Color Border = Hex("#213141");
    public static readonly Color BorderLight = Hex("#30465B");
    public static readonly Color Text = Hex("#EAF2F7");
    public static readonly Color TextMuted = Hex("#9AB0C1");
    public static readonly Color TextDim = Hex("#6A8093");
    public static readonly Color Accent = Hex("#2DD4BF");
    public static readonly Color AccentHover = Hex("#67E8D9");
    public static readonly Color AccentPressed = Hex("#14B8A6");
    public static readonly Color AccentInk = Hex("#052B28");
    public static readonly Color Blue = Hex("#60A5FA");
    public static readonly Color Violet = Hex("#A78BFA");
    public static readonly Color Amber = Hex("#FBBF24");
    public static readonly Color Orange = Hex("#FB923C");
    public static readonly Color Red = Hex("#F87171");
    public static readonly Color Pink = Hex("#F472B6");
    public static readonly Color Green = Hex("#34D399");
    public static readonly Color Yellow = Hex("#FACC15");
    public static readonly Color Slate = Hex("#94A3B8");

    public static Color Hex(string hex) => ColorTranslator.FromHtml(hex);

    public static Color WithAlpha(Color color, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), color.R, color.G, color.B);

    public static Color Blend(Color a, Color b, double amountB)
    {
        amountB = Math.Clamp(amountB, 0, 1);
        return Color.FromArgb(
            (int)Math.Round(a.R + (b.R - a.R) * amountB),
            (int)Math.Round(a.G + (b.G - a.G) * amountB),
            (int)Math.Round(a.B + (b.B - a.B) * amountB));
    }

    public static Color AccentForCategory(string? category) => category switch
    {
        "AI Application Cache" => Hex("#2DD4BF"),
        "AI Application History" => Hex("#A78BFA"),
        "AI Model Downloads" => Hex("#F472B6"),
        "Windows Temporary Files" => Hex("#60A5FA"),
        "Windows Update Leftovers" => Hex("#38BDF8"),
        "Old Drivers" => Hex("#FB923C"),
        "Old Software Installers" => Hex("#FACC15"),
        "Uninstalled App Leftovers" => Hex("#F59E0B"),
        "Application Logs & Temp" => Hex("#34D399"),
        "Browser Cleaning" => Hex("#22D3EE"),
        "Developer Caches" => Hex("#94A3B8"),
        "Registry Junk" => Hex("#F87171"),
        "Sign-in, License & Keys" => Hex("#FB7185"),
        _ => Hex("#2DD4BF")
    };

    public static Color RiskColor(WinSweep.Core.Models.RiskLevel risk) => risk switch
    {
        WinSweep.Core.Models.RiskLevel.Safe => Hex("#34D399"),
        WinSweep.Core.Models.RiskLevel.Review => Hex("#FBBF24"),
        _ => Hex("#F87171")
    };

    public static GraphicsPath RoundRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float max = Math.Min(rect.Width, rect.Height) / 2f;
        radius = Math.Max(0, Math.Min(radius, max));
        if (radius <= 0.1f)
        {
            path.AddRectangle(rect);
            return path;
        }
        float d = radius * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    }

    public static int S(Control control, int pixels) =>
        (int)Math.Round(pixels * control.DeviceDpi / 96.0);

    public static float S(Control control, float pixels) =>
        (float)Math.Round(pixels * control.DeviceDpi / 96.0);
}

public static class UiFont
{
    public const string Family = "Segoe UI";

    public static readonly Font Body = new(Family, 9.5f);
    public static readonly Font BodyBold = new(Family, 9.5f, FontStyle.Bold);
    public static readonly Font Small = new(Family, 8.5f);
    public static readonly Font SmallBold = new(Family, 8.25f, FontStyle.Bold);
    public static readonly Font Tiny = new(Family, 7.75f);
    public static readonly Font TinyBold = new(Family, 7.5f, FontStyle.Bold);
    public static readonly Font Nav = new(Family, 10f);
    public static readonly Font NavBold = new(Family, 10f, FontStyle.Bold);
    public static readonly Font H1 = new(Family, 22f, FontStyle.Bold);
    public static readonly Font H2 = new(Family, 15f, FontStyle.Bold);
    public static readonly Font H3 = new(Family, 11.5f, FontStyle.Bold);
    public static readonly Font Stat = new(Family, 20f, FontStyle.Bold);
    public static readonly Font Hero = new(Family, 29f, FontStyle.Bold);
    public static readonly Font HeroSub = new(Family, 10f);
    public static readonly Font Button = new(Family, 9.25f, FontStyle.Bold);
}
