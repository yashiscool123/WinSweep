using System.Drawing.Drawing2D;

namespace WinSweep.App.Theme;

public enum IconKind
{
    Sparkle,
    Scan,
    Shield,
    Clock,
    Sliders,
    Trash,
    Check,
    Alert,
    Drive,
    Cpu,
    Windows,
    Download,
    Folder,
    Wrench,
    Package,
    AppWindow,
    Code,
    Database,
    Globe,
    External,
    Restart
}

/// <summary>Small vector icon set drawn with GDI+. No image files are loaded at runtime.</summary>
public static class AppIcons
{
    public static void Draw(Graphics g, IconKind kind, RectangleF r, Color color, float strokeWidth = 1.8f)
    {
        var state = g.Save();
        Palette.Prepare(g);
        // Work in a normalized 0..1 square.
        g.TranslateTransform(r.X, r.Y);
        float scale = Math.Min(r.Width, r.Height);
        g.ScaleTransform(scale, scale);
        float sw = Math.Max(0.055f, strokeWidth / Math.Max(scale, 1f));
        using var pen = new Pen(color, sw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);

        switch (kind)
        {
            case IconKind.Sparkle:
                using (var path = SparklePath(0.5f, 0.5f, 0.46f, 0.2f))
                    g.FillPath(brush, path);
                using (var p2 = SparklePath(0.82f, 0.18f, 0.14f, 0.22f))
                    g.FillPath(brush, p2);
                break;
            case IconKind.Scan:
                g.DrawEllipse(pen, 0.14f, 0.14f, 0.5f, 0.5f);
                g.DrawLine(pen, 0.58f, 0.58f, 0.87f, 0.87f);
                break;
            case IconKind.Shield:
            {
                using var path = new GraphicsPath();
                path.AddLines(new[]
                {
                    new PointF(0.5f, 0.08f), new PointF(0.84f, 0.2f), new PointF(0.84f, 0.48f),
                    new PointF(0.78f, 0.7f), new PointF(0.62f, 0.86f), new PointF(0.5f, 0.93f),
                    new PointF(0.38f, 0.86f), new PointF(0.22f, 0.7f), new PointF(0.16f, 0.48f), new PointF(0.16f, 0.2f)
                });
                path.CloseFigure();
                g.DrawPath(pen, path);
                g.DrawLines(pen, new[] { new PointF(0.34f, 0.5f), new PointF(0.46f, 0.62f), new PointF(0.68f, 0.38f) });
                break;
            }
            case IconKind.Clock:
                g.DrawEllipse(pen, 0.1f, 0.1f, 0.8f, 0.8f);
                g.DrawLines(pen, new[] { new PointF(0.5f, 0.28f), new PointF(0.5f, 0.52f), new PointF(0.68f, 0.63f) });
                break;
            case IconKind.Sliders:
                foreach (var (y, knob) in new[] { (0.27f, 0.66f), (0.5f, 0.36f), (0.73f, 0.58f) })
                {
                    g.DrawLine(pen, 0.12f, y, 0.88f, y);
                    g.FillEllipse(Brushes.Transparent, 0, 0, 0, 0);
                    var saved = g.Save();
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using var back = new SolidBrush(Color.FromArgb(255, 18, 28, 38));
                    g.FillEllipse(back, knob - 0.105f, y - 0.105f, 0.21f, 0.21f);
                    g.DrawEllipse(pen, knob - 0.095f, y - 0.095f, 0.19f, 0.19f);
                    g.Restore(saved);
                }
                break;
            case IconKind.Trash:
                g.DrawLine(pen, 0.16f, 0.28f, 0.84f, 0.28f);
                g.DrawLines(pen, new[] { new PointF(0.38f, 0.28f), new PointF(0.4f, 0.14f), new PointF(0.6f, 0.14f), new PointF(0.62f, 0.28f) });
                g.DrawLines(pen, new[] { new PointF(0.24f, 0.28f), new PointF(0.29f, 0.86f), new PointF(0.71f, 0.86f), new PointF(0.76f, 0.28f) });
                g.DrawLine(pen, 0.42f, 0.45f, 0.43f, 0.7f);
                g.DrawLine(pen, 0.58f, 0.45f, 0.57f, 0.7f);
                break;
            case IconKind.Check:
                g.DrawLines(pen, new[] { new PointF(0.17f, 0.52f), new PointF(0.4f, 0.75f), new PointF(0.84f, 0.26f) });
                break;
            case IconKind.Alert:
                using (var path = new GraphicsPath())
                {
                    path.AddLines(new[] { new PointF(0.5f, 0.1f), new PointF(0.92f, 0.84f), new PointF(0.08f, 0.84f) });
                    path.CloseFigure();
                    g.DrawPath(pen, path);
                }
                g.DrawLine(pen, 0.5f, 0.36f, 0.5f, 0.58f);
                g.FillEllipse(brush, 0.455f, 0.67f, 0.09f, 0.09f);
                break;
            case IconKind.Drive:
                g.DrawRoundedRect(pen, 0.1f, 0.26f, 0.8f, 0.48f, 0.1f);
                g.DrawLine(pen, 0.12f, 0.58f, 0.88f, 0.58f);
                g.FillEllipse(brush, 0.7f, 0.66f, 0.07f, 0.07f);
                break;
            case IconKind.Cpu:
                g.DrawRoundedRect(pen, 0.25f, 0.25f, 0.5f, 0.5f, 0.09f);
                g.DrawRoundedRect(pen, 0.39f, 0.39f, 0.22f, 0.22f, 0.04f);
                foreach (var p in new[] { 0.35f, 0.5f, 0.65f })
                {
                    g.DrawLine(pen, p, 0.1f, p, 0.24f);
                    g.DrawLine(pen, p, 0.76f, p, 0.9f);
                    g.DrawLine(pen, 0.1f, p, 0.24f, p);
                    g.DrawLine(pen, 0.76f, p, 0.9f, p);
                }
                break;
            case IconKind.Windows:
                DrawQuad(g, pen, 0.12f, 0.14f, 0.34f, 0.32f);
                DrawQuad(g, pen, 0.54f, 0.14f, 0.34f, 0.32f);
                DrawQuad(g, pen, 0.12f, 0.54f, 0.34f, 0.32f);
                DrawQuad(g, pen, 0.54f, 0.54f, 0.34f, 0.32f);
                break;
            case IconKind.Download:
                g.DrawLine(pen, 0.5f, 0.12f, 0.5f, 0.62f);
                g.DrawLines(pen, new[] { new PointF(0.3f, 0.44f), new PointF(0.5f, 0.64f), new PointF(0.7f, 0.44f) });
                g.DrawLines(pen, new[] { new PointF(0.16f, 0.72f), new PointF(0.16f, 0.86f), new PointF(0.84f, 0.86f), new PointF(0.84f, 0.72f) });
                break;
            case IconKind.Folder:
                g.DrawLines(pen, new[]
                {
                    new PointF(0.1f, 0.3f), new PointF(0.1f, 0.82f), new PointF(0.9f, 0.82f), new PointF(0.9f, 0.34f),
                    new PointF(0.48f, 0.34f), new PointF(0.4f, 0.22f), new PointF(0.1f, 0.22f), new PointF(0.1f, 0.3f)
                });
                break;
            case IconKind.Wrench:
                g.DrawLine(pen, 0.22f, 0.8f, 0.64f, 0.38f);
                g.DrawArc(pen, 0.5f, 0.08f, 0.4f, 0.4f, 35, 285);
                g.DrawArc(pen, 0.28f, 0.72f, 0.16f, 0.16f, 0, 180);
                break;
            case IconKind.Package:
                g.DrawRoundedRect(pen, 0.12f, 0.26f, 0.76f, 0.6f, 0.07f);
                g.DrawLines(pen, new[] { new PointF(0.12f, 0.4f), new PointF(0.5f, 0.24f), new PointF(0.88f, 0.4f) });
                g.DrawLine(pen, 0.5f, 0.24f, 0.5f, 0.5f);
                break;
            case IconKind.AppWindow:
                g.DrawRoundedRect(pen, 0.1f, 0.16f, 0.8f, 0.68f, 0.1f);
                g.DrawLine(pen, 0.12f, 0.36f, 0.88f, 0.36f);
                g.FillEllipse(brush, 0.2f, 0.24f, 0.055f, 0.055f);
                g.FillEllipse(brush, 0.3f, 0.24f, 0.055f, 0.055f);
                g.FillEllipse(brush, 0.4f, 0.24f, 0.055f, 0.055f);
                break;
            case IconKind.Code:
                g.DrawLines(pen, new[] { new PointF(0.36f, 0.25f), new PointF(0.12f, 0.5f), new PointF(0.36f, 0.75f) });
                g.DrawLines(pen, new[] { new PointF(0.64f, 0.25f), new PointF(0.88f, 0.5f), new PointF(0.64f, 0.75f) });
                g.DrawLine(pen, 0.56f, 0.2f, 0.44f, 0.8f);
                break;
            case IconKind.Database:
                g.DrawEllipse(pen, 0.16f, 0.12f, 0.68f, 0.24f);
                g.DrawLine(pen, 0.16f, 0.24f, 0.16f, 0.76f);
                g.DrawLine(pen, 0.84f, 0.24f, 0.84f, 0.76f);
                g.DrawArc(pen, 0.16f, 0.64f, 0.68f, 0.24f, 0, 180);
                g.DrawArc(pen, 0.16f, 0.42f, 0.68f, 0.24f, 0, 180);
                break;
            case IconKind.Globe:
                g.DrawEllipse(pen, 0.14f, 0.14f, 0.72f, 0.72f);
                g.DrawEllipse(pen, 0.34f, 0.14f, 0.32f, 0.72f);
                g.DrawLine(pen, 0.14f, 0.5f, 0.86f, 0.5f);
                break;
            case IconKind.External:
                g.DrawLines(pen, new[] { new PointF(0.5f, 0.18f), new PointF(0.16f, 0.18f), new PointF(0.16f, 0.84f), new PointF(0.82f, 0.84f), new PointF(0.82f, 0.5f) });
                g.DrawLine(pen, 0.48f, 0.52f, 0.86f, 0.14f);
                g.DrawLines(pen, new[] { new PointF(0.6f, 0.14f), new PointF(0.86f, 0.14f), new PointF(0.86f, 0.4f) });
                break;
            case IconKind.Restart:
                g.DrawArc(pen, 0.14f, 0.14f, 0.72f, 0.72f, 40, 275);
                g.DrawLines(pen, new[] { new PointF(0.6f, 0.1f), new PointF(0.77f, 0.24f), new PointF(0.57f, 0.34f) });
                break;
        }

        g.Restore(state);
    }

    private static void DrawQuad(Graphics g, Pen pen, float x, float y, float w, float h)
    {
        using var path = new GraphicsPath();
        path.AddLines(new[]
        {
            new PointF(x + w * 0.08f, y), new PointF(x + w, y), new PointF(x + w, y + h * 0.92f),
            new PointF(x, y + h), new PointF(x, y + h * 0.08f)
        });
        path.CloseFigure();
        g.DrawPath(pen, path);
    }

    private static GraphicsPath SparklePath(float cx, float cy, float radius, float innerRatio)
    {
        var path = new GraphicsPath();
        var points = new PointF[8];
        for (int i = 0; i < 8; i++)
        {
            double angle = -Math.PI / 2 + i * Math.PI / 4;
            float rad = i % 2 == 0 ? radius : radius * innerRatio;
            points[i] = new PointF(cx + (float)Math.Cos(angle) * rad, cy + (float)Math.Sin(angle) * rad);
        }
        path.AddPolygon(points);
        return path;
    }
}

internal static class GraphicsExtensions
{
    public static void DrawRoundedRect(this Graphics g, Pen pen, float x, float y, float w, float h, float radius)
    {
        using var path = Palette.RoundRect(new RectangleF(x, y, w, h), radius);
        g.DrawPath(pen, path);
    }
}
