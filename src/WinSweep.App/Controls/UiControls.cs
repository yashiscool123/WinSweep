using System.Drawing.Drawing2D;
using WinSweep.App.Theme;
using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Controls;

/// <summary>Rounded card. BackColor is the color behind the corners; FillColor is the card color.</summary>
public class CardPanel : Panel
{
    public int Radius { get; set; } = 14;
    public Color FillColor { get; set; } = Palette.Surface;
    public Color BorderColor { get; set; } = Palette.Border;
    public int BorderWidth { get; set; } = 1;

    public CardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Palette.Bg;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 3 || Height < 3) return;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Palette.RoundRect(rect, Palette.S(this, Radius));
        using var fill = new SolidBrush(FillColor);
        g.FillPath(fill, path);
        if (BorderWidth > 0)
        {
            using var pen = new Pen(BorderColor, BorderWidth);
            g.DrawPath(pen, path);
        }
    }
}

public enum ModernButtonStyle
{
    Primary,
    Secondary,
    Ghost,
    Danger,
    Warning
}

public class ModernButton : Button
{
    private bool _hover;
    private bool _pressed;

    public ModernButtonStyle Style { get; set; } = ModernButtonStyle.Secondary;
    public IconKind? Icon { get; set; }
    public int CornerRadius { get; set; } = 10;
    public bool Pill { get; set; }

    public ModernButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = Palette.Bg;
        ForeColor = Palette.Text;
        Font = UiFont.Button;
        Cursor = Cursors.Hand;
        TabStop = true;
        UseMnemonic = false;
        Height = 38;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs mevent) { if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(mevent); }
    protected override void OnMouseUp(MouseEventArgs mevent) { _pressed = false; Invalidate(); base.OnMouseUp(mevent); }
    protected override void OnEnabledChanged(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 2 || Height < 2) return;

        Color fill, border = Color.Transparent, text;
        switch (Style)
        {
            case ModernButtonStyle.Primary:
                fill = !Enabled ? Palette.Blend(Palette.Bg, Palette.Surface3, 0.8) : _pressed ? Palette.AccentPressed : _hover ? Palette.AccentHover : Palette.Accent;
                text = Enabled ? Palette.AccentInk : Palette.TextDim;
                break;
            case ModernButtonStyle.Ghost:
                fill = !Enabled ? Palette.Blend(BackColor, Palette.Surface, 0.25) : _pressed ? Palette.Surface3 : _hover ? Palette.Surface2 : Palette.Blend(BackColor, Palette.Surface, 0.35);
                text = Enabled ? (_hover ? Palette.Text : Palette.TextMuted) : Palette.TextDim;
                break;
            case ModernButtonStyle.Danger:
                fill = !Enabled ? Palette.Blend(Palette.Bg, Palette.Surface3, 0.8) : _pressed ? Palette.Hex("#EF4444") : _hover ? Palette.Hex("#FCA5A5") : Palette.Red;
                text = Enabled ? Palette.Hex("#2B0B0B") : Palette.TextDim;
                break;
            case ModernButtonStyle.Warning:
                fill = !Enabled ? Palette.Blend(Palette.Bg, Palette.Surface3, 0.8) : _pressed ? Palette.Hex("#F59E0B") : _hover ? Palette.Hex("#FCD34D") : Palette.Amber;
                text = Enabled ? Palette.Hex("#2B1B02") : Palette.TextDim;
                break;
            default:
                fill = !Enabled ? Palette.Blend(Palette.Bg, Palette.Surface, 0.7) : _pressed ? Palette.Hover : _hover ? Palette.Surface3 : Palette.Surface2;
                border = !Enabled ? Palette.Border : _hover ? Palette.Hex("#46617A") : Palette.BorderLight;
                text = Enabled ? Palette.Text : Palette.TextDim;
                break;
        }

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = Pill ? Height / 2f : Palette.S(this, CornerRadius);
        using var path = Palette.RoundRect(rect, radius);
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        if (border != Color.Transparent)
        {
            using var p = new Pen(border, 1f);
            g.DrawPath(p, path);
        }
        if (Focused && ShowFocusCues && Enabled)
        {
            using var focus = new Pen(Palette.WithAlpha(text, 140), 1f) { DashStyle = DashStyle.Dot };
            using var inner = Palette.RoundRect(RectangleF.Inflate(rect, -3, -3), Math.Max(2, radius - 3));
            g.DrawPath(focus, inner);
        }

        var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        bool hasText = !string.IsNullOrEmpty(Text);
        bool hasIcon = Icon.HasValue;
        int iconSize = Palette.S(this, 16);
        int gap = hasText && hasIcon ? Palette.S(this, 7) : 0;
        int textWidth = hasText ? TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width : 0;
        int total = (hasIcon ? iconSize : 0) + gap + textWidth;
        int startX = Math.Max(Palette.S(this, 8), (Width - total) / 2);
        float cy = Height / 2f;

        if (hasIcon)
            AppIcons.Draw(g, Icon!.Value, new RectangleF(startX, cy - iconSize / 2f, iconSize, iconSize), text, 2f);

        if (hasText)
        {
            int tx = startX + (hasIcon ? iconSize + gap : 0);
            var textRect = new Rectangle(tx, 0, Math.Max(8, Width - tx - Palette.S(this, 8)), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, text, flags | TextFormatFlags.Left);
        }
    }
}

public class NavButton : Button
{
    private bool _hover;
    private bool _active;

    public IconKind Icon { get; set; } = IconKind.Sparkle;
    public bool Active
    {
        get => _active;
        set { if (_active != value) { _active = value; Invalidate(); } }
    }

    public NavButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = Palette.Sidebar;
        Font = UiFont.Nav;
        Cursor = Cursors.Hand;
        TabStop = true;
        UseMnemonic = false;
        Height = 44;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Palette.RoundRect(rect, Palette.S(this, 10));
        if (Active)
        {
            using var fill = new SolidBrush(Palette.Blend(BackColor, Palette.Accent, 0.16));
            g.FillPath(fill, path);
            using var border = new Pen(Palette.Blend(BackColor, Palette.Accent, 0.35), 1f);
            g.DrawPath(border, path);
            using var bar = new SolidBrush(Palette.Accent);
            using var barPath = Palette.RoundRect(new RectangleF(Palette.S(this, 0), Height / 2f - Palette.S(this, 11), Palette.S(this, 3), Palette.S(this, 22)), Palette.S(this, 1.5f));
            g.FillPath(bar, barPath);
        }
        else if (_hover)
        {
            using var fill = new SolidBrush(Palette.Surface2);
            g.FillPath(fill, path);
        }
        if (Focused && ShowFocusCues)
        {
            using var focus = new Pen(Palette.BorderLight, 1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(focus, path);
        }

        var iconColor = Active ? Palette.Accent : _hover ? Palette.Text : Palette.TextMuted;
        int iconSize = Palette.S(this, 18);
        AppIcons.Draw(g, Icon, new RectangleF(Palette.S(this, 17), Height / 2f - iconSize / 2f, iconSize, iconSize), iconColor, 1.9f);
        var textColor = Active ? Palette.Text : _hover ? Palette.Text : Palette.TextMuted;
        var textRect = new Rectangle(Palette.S(this, 48), 0, Math.Max(10, Width - Palette.S(this, 56)), Height);
        TextRenderer.DrawText(g, Text, Active ? UiFont.NavBold : UiFont.Nav, textRect, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

public class DriveChip : Button
{
    private bool _hover;
    private bool _checked;
    private DriveSummary _drive = new("C:\\", "C:", "Local Disk", 1, 1);

    public DriveSummary Drive
    {
        get => _drive;
        set { _drive = value; Invalidate(); }
    }

    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public DriveChip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = Palette.Bg;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 46;
        Width = 176;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { _hover = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 10 || Height < 10) return;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Palette.RoundRect(rect, Palette.S(this, 11));
        Color fill = !Enabled ? Palette.Surface : Checked ? Palette.Blend(Palette.Surface, Palette.Accent, 0.11) : _hover ? Palette.Surface2 : Palette.Surface;
        Color border = !Enabled ? Palette.Border : Checked ? Palette.Blend(Palette.Border, Palette.Accent, 0.55) : _hover ? Palette.BorderLight : Palette.Border;
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        using (var p = new Pen(border, 1f)) g.DrawPath(p, path);

        var iconColor = !Enabled ? Palette.TextDim : Checked ? Palette.Accent : Palette.TextMuted;
        int iconSize = Palette.S(this, 17);
        AppIcons.Draw(g, IconKind.Drive, new RectangleF(Palette.S(this, 13), Height / 2f - iconSize / 2f - Palette.S(this, 2), iconSize, iconSize), iconColor, 1.8f);

        int textX = Palette.S(this, 37);
        var nameRect = new Rectangle(textX, Palette.S(this, 6), Palette.S(this, 38), Palette.S(this, 19));
        TextRenderer.DrawText(g, _drive.Name, UiFont.BodyBold, nameRect, Enabled ? Palette.Text : Palette.TextDim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        var freeRect = new Rectangle(textX + Palette.S(this, 30), Palette.S(this, 6), Math.Max(10, Width - textX - Palette.S(this, 30) - Palette.S(this, 12)), Palette.S(this, 19));
        TextRenderer.DrawText(g, $"{ByteFormatter.Format(_drive.FreeBytes)} free", UiFont.Small, freeRect, Enabled ? Palette.TextMuted : Palette.TextDim,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        // Capacity bar.
        float barX = textX;
        float barY = Height - Palette.S(this, 13);
        float barW = Math.Max(10, Width - textX - Palette.S(this, 13));
        float barH = Math.Max(3, Palette.S(this, 4));
        using var track = Palette.RoundRect(new RectangleF(barX, barY, barW, barH), barH / 2f);
        using (var tb = new SolidBrush(Palette.Border)) g.FillPath(tb, track);
        float freeW = Math.Max(barH, barW * (float)_drive.FreeFraction);
        using var freePath = Palette.RoundRect(new RectangleF(barX, barY, freeW, barH), barH / 2f);
        using (var fb = new SolidBrush(Enabled ? (Checked ? Palette.Accent : Palette.Slate) : Palette.TextDim)) g.FillPath(fb, freePath);

        if (Focused && ShowFocusCues)
        {
            using var focus = new Pen(Palette.BorderLight, 1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(focus, Palette.RoundRect(RectangleF.Inflate(rect, -3, -3), Palette.S(this, 8)));
        }
    }
}

public class SegmentControl : Control
{
    private string[] _items = Array.Empty<string>();
    private int _selectedIndex;
    private int _hoverIndex = -1;

    public event EventHandler? SelectedIndexChanged;

    public string[] Items
    {
        get => _items;
        set
        {
            _items = value ?? Array.Empty<string>();
            _selectedIndex = Math.Clamp(_selectedIndex, 0, Math.Max(0, _items.Length - 1));
            Invalidate();
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = Math.Clamp(value, 0, Math.Max(0, _items.Length - 1));
            if (clamped == _selectedIndex) return;
            _selectedIndex = clamped;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public SegmentControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Palette.Bg;
        Font = UiFont.Small;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = 38;
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left) { SelectedIndex--; e.Handled = true; }
        else if (e.KeyCode == Keys.Right) { SelectedIndex++; e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int idx = IndexAt(e.X);
        if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int idx = IndexAt(e.X);
            if (idx >= 0) SelectedIndex = idx;
            Focus();
        }
        base.OnMouseDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    private int IndexAt(int x)
    {
        if (_items.Length == 0) return -1;
        int pad = Palette.S(this, 3);
        int seg = Math.Max(1, (Width - pad * 2) / _items.Length);
        int idx = (x - pad) / seg;
        return idx < 0 || idx >= _items.Length ? -1 : idx;
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 6 || Height < 6) return;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = Palette.S(this, 10);
        using var bgPath = Palette.RoundRect(rect, radius);
        using (var bg = new SolidBrush(Enabled ? Palette.Surface : Palette.Blend(Palette.Surface, Palette.Bg, 0.45))) g.FillPath(bg, bgPath);
        using (var border = new Pen(Palette.Border, 1f)) g.DrawPath(border, bgPath);

        if (_items.Length == 0) return;
        int pad = Palette.S(this, 3);
        float segW = (Width - pad * 2f) / _items.Length;
        for (int i = 0; i < _items.Length; i++)
        {
            var segRect = new RectangleF(pad + i * segW, pad, segW, Height - pad * 2f - 0.5f);
            bool selected = i == _selectedIndex;
            if (selected)
            {
                using var path = Palette.RoundRect(segRect, Math.Max(3, radius - pad));
                using var fill = new SolidBrush(Enabled ? Palette.Blend(Palette.Surface2, Palette.Accent, 0.22) : Palette.Surface2);
                g.FillPath(fill, path);
                using var pen = new Pen(Palette.Blend(Palette.Border, Palette.Accent, 0.45), 1f);
                g.DrawPath(pen, path);
            }
            else if (i == _hoverIndex && Enabled)
            {
                using var path = Palette.RoundRect(segRect, Math.Max(3, radius - pad));
                using var fill = new SolidBrush(Palette.Surface2);
                g.FillPath(fill, path);
            }
            var color = !Enabled ? Palette.TextDim : selected ? Palette.Text : Palette.TextMuted;
            var textRect = Rectangle.Round(segRect);
            TextRenderer.DrawText(g, _items[i], selected ? UiFont.SmallBold : UiFont.Small, textRect, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }
}

public class SlimProgressBar : Control
{
    private double _value;

    public double Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0, 1); Invalidate(); }
    }

    public Color BarColor { get; set; } = Palette.Accent;
    public Color TrackColor { get; set; } = Palette.Surface3;

    public SlimProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Palette.Surface;
        Height = 8;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 2 || Height < 2) return;
        float h = Height;
        float r = h / 2f;
        using var track = Palette.RoundRect(new RectangleF(0, 0, Width, h), r);
        using (var tb = new SolidBrush(TrackColor)) g.FillPath(tb, track);
        if (_value <= 0.001) return;
        float w = Math.Max(h, (float)(Width * _value));
        using var fill = Palette.RoundRect(new RectangleF(0, 0, Math.Min(w, Width), h), r);
        using var fb = new SolidBrush(BarColor);
        g.FillPath(fb, fill);
    }
}

public class SearchBox : Panel
{
    private readonly TextBox _inner;
    private bool _focused;

    public Color FillColor { get; set; } = Palette.Surface;
    public Color BorderColor { get; set; } = Palette.Border;
    public Color FocusBorderColor { get; set; } = Palette.AccentPressed;

    public new string Text
    {
        get => _inner.Text;
        set => _inner.Text = value;
    }

    public new event EventHandler? TextChanged;

    public SearchBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Palette.Bg;
        Height = 40;
        Margin = Padding.Empty;
        _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = FillColor,
            ForeColor = Palette.Text,
            Font = UiFont.Body,
            PlaceholderText = "Search items or paths",
            AutoSize = false,
            TabStop = true
        };
        _inner.TextChanged += (_, _) => TextChanged?.Invoke(this, EventArgs.Empty);
        _inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        _inner.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        _inner.MouseEnter += (_, _) => { };
        Controls.Add(_inner);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        LayoutInner();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _inner.Focus();
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 4 || Height < 4) return;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Palette.RoundRect(rect, Palette.S(this, 10));
        using (var b = new SolidBrush(FillColor)) g.FillPath(b, path);
        using (var p = new Pen(_focused ? FocusBorderColor : BorderColor, 1f)) g.DrawPath(p, path);
        int icon = Palette.S(this, 15);
        AppIcons.Draw(g, IconKind.Scan, new RectangleF(Palette.S(this, 13), Height / 2f - icon / 2f, icon, icon), _focused ? Palette.Accent : Palette.TextDim, 1.8f);
    }

    private void LayoutInner()
    {
        if (_inner is null) return;
        int x = Palette.S(this, 37);
        int h = Palette.S(this, 22);
        _inner.SetBounds(x, Math.Max(0, (Height - h) / 2 - 1), Math.Max(20, Width - x - Palette.S(this, 12)), h);
    }
}

public class StatCard : Control
{
    public string Title { get; set; } = "";
    public string ValueText { get; set; } = "0 B";
    public string Subtitle { get; set; } = "";
    public Color Accent { get; set; } = Palette.Accent;
    public IconKind Icon { get; set; } = IconKind.Sparkle;

    public StatCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Palette.Bg;
        Height = 100;
        TabStop = false;
    }

    public void SetValues(string value, string subtitle)
    {
        ValueText = value;
        Subtitle = subtitle;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        Palette.Prepare(g);
        if (Width < 10 || Height < 10) return;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Palette.RoundRect(rect, Palette.S(this, 14)))
        using (var fill = new SolidBrush(Palette.Surface)) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(rect, Palette.S(this, 14)))
        using (var pen = new Pen(Palette.Border, 1f)) g.DrawPath(pen, path);

        // Accent line at the left edge.
        using (var accentBar = new SolidBrush(Accent))
        using (var barPath = Palette.RoundRect(new RectangleF(0, Palette.S(this, 20), Palette.S(this, 3), Height - Palette.S(this, 40)), Palette.S(this, 1.5f)))
            g.FillPath(accentBar, barPath);

        float tile = Palette.S(this, 38);
        var tileRect = new RectangleF(Palette.S(this, 17), Palette.S(this, 18), tile, tile);
        using (var tp = Palette.RoundRect(tileRect, Palette.S(this, 11)))
        using (var tb = new SolidBrush(Palette.Blend(Palette.Surface, Accent, 0.17))) g.FillPath(tb, tp);
        float ins = tile * 0.25f;
        AppIcons.Draw(g, Icon, new RectangleF(tileRect.X + ins, tileRect.Y + ins, tile - ins * 2, tile - ins * 2), Accent, 2f);

        int x = (int)(tileRect.Right + Palette.S(this, 12));
        int w = Math.Max(10, Width - x - Palette.S(this, 12));
        TextRenderer.DrawText(g, Title, UiFont.SmallBold, new Rectangle(x, Palette.S(this, 13), w, Palette.S(this, 17)), Palette.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, ValueText, UiFont.Stat, new Rectangle(x, Palette.S(this, 30), w, Palette.S(this, 37)), Palette.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Subtitle, UiFont.Small, new Rectangle(x, Palette.S(this, 69), w, Palette.S(this, 18)), Palette.TextDim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}
