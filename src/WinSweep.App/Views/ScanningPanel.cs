using WinSweep.App.Controls;
using WinSweep.App.Theme;

namespace WinSweep.App.Views;

/// <summary>Centered progress card used for both scanning and cleaning.</summary>
public sealed class ScanningPanel : Control
{
    private readonly ModernButton _cancelButton;
    private string _title = "Scanning your PC";
    private string _detail = "Preparing…";
    private string _hint = "";
    private string _percent = "0%";
    private double _progress;
    private bool _canCancel;
    private Color _accent = Palette.Accent;
    private IconKind _icon = IconKind.Scan;

    public event EventHandler? CancelRequested;

    public ScanningPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Palette.Bg;
        _cancelButton = new ModernButton
        {
            Text = "Cancel scan",
            Style = ModernButtonStyle.Secondary,
            Icon = IconKind.Alert,
            Width = 142,
            Height = 40,
            BackColor = Palette.Surface
        };
        _cancelButton.Click += (_, _) => CancelRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_cancelButton);
        Resize += (_, _) => LayoutCancel();
    }

    public void Configure(string title, string detail, double progress, string hint, bool canCancel, Color accent, IconKind icon, string cancelText = "Cancel scan")
    {
        _title = title;
        _detail = detail;
        _hint = hint;
        _progress = Math.Clamp(progress, 0, 1);
        _percent = $"{(int)Math.Round(_progress * 100)}%";
        _canCancel = canCancel;
        _accent = accent;
        _icon = icon;
        _cancelButton.Text = cancelText;
        _cancelButton.Enabled = true;
        _cancelButton.Visible = canCancel;
        LayoutCancel();
        Invalidate();
    }

    public void SetCancelling()
    {
        _detail = "Stopping scan…";
        _cancelButton.Enabled = false;
        _cancelButton.Text = "Canceling…";
        _canCancel = true;
        Invalidate();
    }

    public void UpdateProgress(string detail, double value)
    {
        _detail = detail;
        _progress = Math.Clamp(value, 0, 1);
        _percent = $"{(int)Math.Round(_progress * 100)}%";
        Invalidate();
    }

    private void LayoutCancel()
    {
        if (_cancelButton == null) return;
        _cancelButton.Size = new Size(Palette.S(this, 142), Palette.S(this, 40));
        _cancelButton.Location = new Point((Width - _cancelButton.Width) / 2, Height / 2 + Palette.S(this, 82));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 40 || Height < 40) return;
        int S(int px) => Palette.S(this, px);

        var card = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Palette.RoundRect(card, S(18)))
        using (var fill = new SolidBrush(Palette.Surface)) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(card, S(18)))
        using (var border = new Pen(Palette.Border, 1f)) g.DrawPath(border, path);

        int cy = Height / 2;
        float cx = Width / 2f;

        // Emblem with two soft rings.
        float eSize = S(76);
        var emblem = new RectangleF(cx - eSize / 2f, cy - S(164), eSize, eSize);
        using (var ring = new SolidBrush(Palette.WithAlpha(_accent, 12)))
            g.FillEllipse(ring, emblem.X - S(22), emblem.Y - S(22), emblem.Width + S(44), emblem.Height + S(44));
        using (var path = Palette.RoundRect(emblem, S(22)))
        using (var fill = new SolidBrush(Palette.Blend(Palette.Surface, _accent, 0.17))) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(emblem, S(22)))
        using (var pen = new Pen(Palette.Blend(Palette.Surface, _accent, 0.45), 1f)) g.DrawPath(pen, path);
        AppIcons.Draw(g, _icon, RectangleF.Inflate(emblem, -S(21), -S(21)), _accent, 2f);

        int contentW = Math.Min(S(500), Width - S(80));
        int left = (int)(cx - contentW / 2f);
        TextRenderer.DrawText(g, _title, UiFont.H2, new Rectangle(left, cy - S(74), contentW, S(32)), Palette.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, _detail, UiFont.Body, new Rectangle(left, cy - S(38), contentW, S(24)), Palette.TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        // Progress bar.
        int barH = S(9);
        int barY = cy + S(2);
        using (var track = Palette.RoundRect(new RectangleF(left, barY, contentW, barH), barH / 2f))
        using (var tb = new SolidBrush(Palette.Surface3)) g.FillPath(tb, track);
        if (_progress > 0.001)
        {
            float fillW = Math.Max(barH, (float)(contentW * _progress));
            using var fillPath = Palette.RoundRect(new RectangleF(left, barY, fillW, barH), barH / 2f);
            using var fb = new SolidBrush(_accent);
            g.FillPath(fb, fillPath);
        }

        TextRenderer.DrawText(g, _percent, UiFont.SmallBold, new Rectangle(left, cy + S(18), contentW, S(20)), _accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        if (!string.IsNullOrEmpty(_hint))
        {
            TextRenderer.DrawText(g, _hint, UiFont.Small, new Rectangle(left, cy + S(43), contentW, S(22)), Palette.TextDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }
}
