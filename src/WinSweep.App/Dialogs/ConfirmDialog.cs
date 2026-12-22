using WinSweep.App.Controls;
using WinSweep.App.Theme;

namespace WinSweep.App.Dialogs;

/// <summary>Custom dark confirmation dialog with a headline, explanation, bullet details and two actions.</summary>
public sealed class ConfirmDialog : Form
{
    private readonly string _headline;
    private readonly string _body;
    private readonly string[] _details;
    private readonly string _note;
    private readonly string _confirmText;
    private readonly bool _danger;
    private readonly ModernButton _cancel;
    private readonly ModernButton _confirm;
    private readonly int _cancelWidth;
    private readonly int _confirmWidth;
    private int _bodyHeight;
    private int _cardHeight;

    public bool Confirmed { get; private set; }

    public ConfirmDialog(string title, string headline, string body, string[] details, string note, string confirmText, bool danger = true, string cancelText = "Cancel")
    {
        _headline = headline;
        _body = body;
        _details = details;
        _note = note;
        _confirmText = confirmText;
        _danger = danger;

        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Palette.Bg;
        ForeColor = Palette.Text;
        Font = UiFont.Body;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        DoubleBuffered = true;
        KeyPreview = true;

        MeasureContent();
        ClientSize = new Size(560, 28 + 48 + 12 + _bodyHeight + 20 + _cardHeight + 22 + 42 + 26);

        int confirmTextWidth = TextRenderer.MeasureText(confirmText, UiFont.Button, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        int cancelTextWidth = TextRenderer.MeasureText(cancelText, UiFont.Button, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        _confirmWidth = Math.Max(150, confirmTextWidth + 16 + 7 + 34);
        _cancelWidth = Math.Max(110, cancelTextWidth + 34);

        _cancel = new ModernButton { Text = cancelText, Style = ModernButtonStyle.Secondary, Width = _cancelWidth, Height = 40, BackColor = Palette.Bg, DialogResult = DialogResult.Cancel };
        _confirm = new ModernButton { Text = confirmText, Style = danger ? ModernButtonStyle.Danger : ModernButtonStyle.Primary, Width = _confirmWidth, Height = 40, BackColor = Palette.Bg, Icon = danger ? IconKind.Trash : IconKind.Check };
        Controls.Add(_cancel);
        Controls.Add(_confirm);
        _confirm.Click += (_, _) => { Confirmed = true; DialogResult = DialogResult.OK; };
        AcceptButton = _confirm;
        CancelButton = _cancel;
        Resize += (_, _) => LayoutButtons();
        Load += (_, _) => { LayoutButtons(); NativeMethods.UseDarkTitleBar(this); };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.UseDarkTitleBar(this);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; e.Handled = true; }
        base.OnKeyDown(e);
    }

    private void LayoutButtons()
    {
        int confirmW = Palette.S(this, _confirmWidth);
        int cancelW = Palette.S(this, _cancelWidth);
        int h = Palette.S(this, 40);
        int right = Palette.S(this, 32);
        int y = ClientSize.Height - Palette.S(this, 42 + 24);
        _confirm.Size = new Size(confirmW, h);
        _confirm.Location = new Point(ClientSize.Width - right - confirmW, y);
        _cancel.Size = new Size(cancelW, h);
        _cancel.Location = new Point(_confirm.Left - Palette.S(this, 10) - cancelW, y);
    }

    private void MeasureContent()
    {
        int width = 560 - 64 - 66;
        _bodyHeight = Math.Max(20, TextRenderer.MeasureText(_body, UiFont.Body, new Size(width, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height);
        _cardHeight = 18 + _details.Length * 27 + 6;
        if (!string.IsNullOrWhiteSpace(_note))
        {
            var noteH = TextRenderer.MeasureText(_note, UiFont.Small, new Size(560 - 64 - 44, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
            _cardHeight += Math.Max(20, noteH) + 12;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Palette.Bg);
        Palette.Prepare(g);
        int pad = Palette.S(this, 32);
        int top = Palette.S(this, 26);
        var accent = _danger ? Palette.Red : Palette.Accent;

        // Icon tile.
        var tile = new RectangleF(pad, top, Palette.S(this, 46), Palette.S(this, 46));
        using (var p = Palette.RoundRect(tile, Palette.S(this, 13)))
        using (var b = new SolidBrush(Palette.Blend(Palette.Bg, accent, 0.18))) g.FillPath(b, p);
        AppIcons.Draw(g, _danger ? IconKind.Trash : IconKind.Check, RectangleF.Inflate(tile, -Palette.S(this, 12), -Palette.S(this, 12)), accent, 2f);

        int tx = pad + Palette.S(this, 60);
        int tw = ClientSize.Width - tx - pad;
        TextRenderer.DrawText(g, _headline, UiFont.H2, new Rectangle(tx, top, tw, Palette.S(this, 28)), Palette.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        var bodyRect = new Rectangle(tx, top + Palette.S(this, 31), tw, Palette.S(this, _bodyHeight + 4));
        TextRenderer.DrawText(g, _body, UiFont.Body, bodyRect, Palette.TextMuted, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Top);

        // Detail card.
        int cardY = top + Palette.S(this, 48 + 12 + _bodyHeight + 20);
        var card = new RectangleF(pad - Palette.S(this, 2), cardY, ClientSize.Width - (pad - Palette.S(this, 2)) * 2, Palette.S(this, _cardHeight));
        using (var path = Palette.RoundRect(card, Palette.S(this, 12)))
        using (var fill = new SolidBrush(Palette.Surface)) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(card, Palette.S(this, 12)))
        using (var border = new Pen(Palette.Border, 1f)) g.DrawPath(border, path);

        int y = (int)card.Y + Palette.S(this, 15);
        foreach (var line in _details)
        {
            using (var dot = new SolidBrush(accent))
                g.FillEllipse(dot, card.X + Palette.S(this, 17), y + Palette.S(this, 7), Palette.S(this, 5), Palette.S(this, 5));
            var lineRect = new Rectangle((int)card.X + Palette.S(this, 31), y, (int)card.Width - Palette.S(this, 46), Palette.S(this, 22));
            TextRenderer.DrawText(g, line, UiFont.Body, lineRect, Palette.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            y += Palette.S(this, 27);
        }
        if (!string.IsNullOrWhiteSpace(_note))
        {
            var noteRect = new Rectangle((int)card.X + Palette.S(this, 16), y + Palette.S(this, 4), (int)card.Width - Palette.S(this, 32), (int)(card.Bottom - y - Palette.S(this, 12)));
            TextRenderer.DrawText(g, _note, UiFont.Small, noteRect, Palette.Amber, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Top);
        }
    }
}
