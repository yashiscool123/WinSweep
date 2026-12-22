using System.Drawing.Drawing2D;
using WinSweep.App.Controls;
using WinSweep.App.Theme;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Views;

/// <summary>Landing card with a short explanation, feature list, illustration and the primary Scan button.</summary>
public sealed class HeroPanel : Control
{
    private readonly ModernButton _scanButton;
    public event EventHandler? ScanRequested;

    public HeroPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Palette.Bg;
        _scanButton = new ModernButton
        {
            Text = "Scan now",
            Style = ModernButtonStyle.Primary,
            Icon = IconKind.Scan,
            Width = 164,
            Height = 44,
            BackColor = Theme.Palette.Surface,
            CornerRadius = 12,
            Font = UiFont.Button
        };
        _scanButton.Click += (_, _) => ScanRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_scanButton);
        Resize += (_, _) => LayoutButton();
    }

    private int TopOffset() => Math.Max(Palette.S(this, 18), (Height - Palette.S(this, 402)) / 2 - Palette.S(this, 4));

    private void LayoutButton()
    {
        _scanButton.Size = new Size(Palette.S(this, 164), Palette.S(this, 44));
        _scanButton.Location = new Point(Palette.S(this, 36), TopOffset() + Palette.S(this, 344));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 20 || Height < 20) return;
        int S(int px) => Palette.S(this, px);

        var card = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Palette.RoundRect(card, S(18)))
        using (var fill = new SolidBrush(Palette.Surface)) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(card, S(18)))
        using (var border = new Pen(Palette.Border, 1f)) g.DrawPath(border, path);

        // Soft accent glow in the top-left corner.
        using (var glowPath = new GraphicsPath())
        {
            glowPath.AddEllipse(Width * 0.05f - S(180), -S(170), S(420), S(300));
            using var glowBrush = new SolidBrush(Palette.WithAlpha(Palette.Accent, 10));
            var oldClip = g.Clip;
            using var cardPath = Palette.RoundRect(card, S(18));
            g.SetClip(cardPath, System.Drawing.Drawing2D.CombineMode.Intersect);
            g.FillPath(glowBrush, glowPath);
            g.Clip = oldClip;
        }

        int top = TopOffset();
        int pad = S(36);
        int leftW = Math.Min(S(470), (int)(Width * 0.54));

        // Badge.
        var badgeText = $"WINDOWS AI CLEANER · v{AppPaths.VersionLabel}";
        var badgeMeasure = TextRenderer.MeasureText(g, badgeText, UiFont.TinyBold, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        int badgeW = badgeMeasure.Width + S(34);
        var badgeRect = new RectangleF(pad, top, badgeW, S(24));
        using (var path = Palette.RoundRect(badgeRect, S(12)))
        using (var fill = new SolidBrush(Palette.Blend(Palette.Surface, Palette.Accent, 0.14))) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(badgeRect, S(12)))
        using (var pen = new Pen(Palette.Blend(Palette.Surface, Palette.Accent, 0.45), 1f)) g.DrawPath(pen, path);
        AppIcons.Draw(g, IconKind.Sparkle, new RectangleF(pad + S(10), top + S(6), S(12), S(12)), Palette.Accent, 2f);
        TextRenderer.DrawText(g, badgeText, UiFont.TinyBold, new Rectangle((int)badgeRect.X + S(27), (int)badgeRect.Y, badgeW - S(30), (int)badgeRect.Height), Palette.Accent,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        // Heading.
        int headY = top + S(34);
        TextRenderer.DrawText(g, "Reclaim space.", UiFont.Hero, new Rectangle(pad, headY, leftW + S(30), S(46)), Palette.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "Keep what matters.", UiFont.Hero, new Rectangle(pad, headY + S(43), leftW + S(30), S(46)), Palette.Accent,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        // Body copy.
        var body = "Find the junk other cleaners miss: AI app caches and histories, old Windows updates, duplicate drivers, stale installers and registry leftovers. You choose what goes.";
        var bodyRect = new Rectangle(pad, top + S(135), leftW, S(66));
        TextRenderer.DrawText(g, body, UiFont.HeroSub, bodyRect, Palette.TextMuted, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Top);

        // Feature rows.
        var features = new (IconKind Icon, string Text, Color Color)[]
        {
            (IconKind.Cpu, "AI app caches, histories and model downloads", Palette.Accent),
            (IconKind.Windows, "Windows temp, old updates and duplicate drivers", Palette.Blue),
            (IconKind.Shield, "Old installers and registry junk — backed up first", Palette.Violet)
        };
        int fy = top + S(218);
        foreach (var feature in features)
        {
            var tile = new RectangleF(pad, fy, S(26), S(26));
            using (var p = Palette.RoundRect(tile, S(8)))
            using (var b = new SolidBrush(Palette.Blend(Palette.Surface, feature.Color, 0.15))) g.FillPath(b, p);
            AppIcons.Draw(g, feature.Icon, new RectangleF(tile.X + S(5), tile.Y + S(5), S(16), S(16)), feature.Color, 1.8f);
            TextRenderer.DrawText(g, feature.Text, UiFont.Body, new Rectangle(pad + S(38), fy - S(1), leftW - S(38), S(28)), Palette.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            fy += S(34);
        }

        // Small note beside the Scan button.
        if (_scanButton.Right + S(12) < pad + leftW)
        {
            TextRenderer.DrawText(g, "No account. No telemetry. Runs on this PC.", UiFont.Small, new Rectangle(_scanButton.Right + S(14), _scanButton.Top, pad + leftW - _scanButton.Right - S(14), _scanButton.Height), Palette.TextDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        // Illustration on the right.
        int rightX = pad + leftW + S(12);
        int rightW = Width - rightX - S(24);
        if (rightW >= S(270))
            DrawIllustration(g, new RectangleF(rightX, top, rightW, S(388)), S);
    }

    private static void DrawIllustration(Graphics g, RectangleF area, Func<int, int> S)
    {
        float cx = area.X + area.Width / 2f;
        float cy = area.Y + area.Height / 2f + S(4);

        // Concentric rings.
        float[] radii = { S(132), S(99), S(68) };
        int[] alphas = { 11, 18, 28 };
        for (int i = 0; i < radii.Length; i++)
        {
            float r = radii[i];
            using var ring = new SolidBrush(Palette.WithAlpha(Palette.Accent, alphas[i]));
            g.FillEllipse(ring, cx - r, cy - r, r * 2, r * 2);
        }
        using (var pen = new Pen(Palette.WithAlpha(Palette.Accent, 55), 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
        {
            float r = S(116);
            g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
        }

        // Orbit dots.
        using (var dot = new SolidBrush(Palette.Accent))
        {
            g.FillEllipse(dot, cx - S(126), cy - S(14), S(7), S(7));
            g.FillEllipse(dot, cx + S(86), cy - S(82), S(5), S(5));
            using var blueDot = new SolidBrush(Palette.Blue);
            g.FillEllipse(blueDot, cx + S(56), cy + S(88), S(6), S(6));
        }

        // Floating chips.
        DrawChip(g, new RectangleF(cx - S(142), cy - S(118), S(124), S(38)), IconKind.Cpu, "AI caches", Palette.Accent, S);
        DrawChip(g, new RectangleF(cx + S(20), cy - S(70), S(162), S(38)), IconKind.Windows, "Windows updates", Palette.Blue, S);
        DrawChip(g, new RectangleF(cx - S(128), cy + S(82), S(146), S(38)), IconKind.Shield, "Registry backup", Palette.Violet, S);

        // Central emblem with gradient.
        float size = S(94);
        var emblem = new RectangleF(cx - size / 2f, cy - size / 2f, size, size);
        using (var path = Palette.RoundRect(emblem, S(27)))
        using (var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(emblem, Palette.Accent, Palette.Blue, 45f))
            g.FillPath(gradient, path);
        using (var path = Palette.RoundRect(emblem, S(27)))
        using (var innerLight = new Pen(Color.FromArgb(70, 255, 255, 255), 1.2f)) g.DrawPath(innerLight, path);
        AppIcons.Draw(g, IconKind.Sparkle, new RectangleF(cx - S(27), cy - S(29), S(56), S(56)), Color.White, 2f);
    }

    private static void DrawChip(Graphics g, RectangleF rect, IconKind icon, string text, Color accent, Func<int, int> S)
    {
        using (var path = Palette.RoundRect(rect, S(11)))
        using (var fill = new SolidBrush(Palette.Surface2)) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(rect, S(11)))
        using (var pen = new Pen(Palette.Blend(Palette.Surface2, accent, 0.38), 1f)) g.DrawPath(pen, path);
        var tile = new RectangleF(rect.X + S(9), rect.Y + (rect.Height - S(22)) / 2f, S(22), S(22));
        using (var tp = Palette.RoundRect(tile, S(7)))
        using (var tb = new SolidBrush(Palette.Blend(Palette.Surface2, accent, 0.2))) g.FillPath(tb, tp);
        AppIcons.Draw(g, icon, RectangleF.Inflate(tile, -S(5), -S(5)), accent, 1.8f);
        var textRect = new Rectangle((int)(tile.Right + S(7)), (int)rect.Y, (int)(rect.Right - tile.Right - S(15)), (int)rect.Height);
        TextRenderer.DrawText(g, text, UiFont.SmallBold, textRect, Palette.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
