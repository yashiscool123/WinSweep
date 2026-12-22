using WinSweep.App.Controls;
using WinSweep.App.Theme;

namespace WinSweep.App.Views;

/// <summary>Amber notice shown in standard mode with a restart-as-administrator button.</summary>
public sealed class AdminBanner : Control
{
    private readonly ModernButton _restartButton;
    public event EventHandler? RestartRequested;

    public AdminBanner()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Palette.Bg;
        _restartButton = new ModernButton
        {
            Text = "Restart as administrator",
            Style = ModernButtonStyle.Secondary,
            Icon = IconKind.Restart,
            Width = 212,
            Height = 32,
            BackColor = Palette.Blend(Palette.Bg, Palette.Amber, 0.10),
            Font = UiFont.SmallBold,
            CornerRadius = 9
        };
        _restartButton.Click += (_, _) => RestartRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_restartButton);
        Resize += (_, _) => LayoutButton();
    }

    private void LayoutButton()
    {
        if (_restartButton == null) return;
        _restartButton.Size = new Size(Palette.S(this, 212), Palette.S(this, 32));
        _restartButton.Location = new Point(Width - _restartButton.Width - Palette.S(this, 6), (Height - _restartButton.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 40 || Height < 10) return;
        int S(int px) => Palette.S(this, px);

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Palette.RoundRect(rect, S(10)))
        using (var fill = new SolidBrush(Palette.Blend(Palette.Bg, Palette.Amber, 0.10))) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(rect, S(10)))
        using (var border = new Pen(Palette.Blend(Palette.Bg, Palette.Amber, 0.34), 1f)) g.DrawPath(border, path);

        int iconSize = S(17);
        AppIcons.Draw(g, IconKind.Alert, new RectangleF(S(14), Height / 2f - iconSize / 2f, iconSize, iconSize), Palette.Amber, 2f);

        int textX = S(40);
        int textW = Math.Max(20, _restartButton.Left - textX - S(12));
        var text = "Standard mode. Restart as administrator to clean system files, updates, drivers and all-user registry keys.";
        TextRenderer.DrawText(g, text, UiFont.Small, new Rectangle(textX, 0, textW, Height), Palette.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
