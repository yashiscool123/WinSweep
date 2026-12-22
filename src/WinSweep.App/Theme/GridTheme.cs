using WinSweep.App.Controls;

namespace WinSweep.App.Theme;

public sealed class BufferedGrid : DataGridView
{
    public BufferedGrid()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
    }
}

/// <summary>Shared dark styling for simple read-only grids.</summary>
public static class GridTheme
{
    public static void Apply(DataGridView grid, int rowHeight = 40)
    {
        grid.BackgroundColor = Palette.Surface;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.None;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = Palette.S(grid, 36);
        grid.RowHeadersVisible = false;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.AllowUserToOrderColumns = false;
        grid.MultiSelect = false;
        grid.ReadOnly = true;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.RowTemplate.Height = Palette.S(grid, rowHeight);
        grid.ShowCellToolTips = true;
        grid.TabStop = false;

        grid.DefaultCellStyle.BackColor = Palette.Surface;
        grid.DefaultCellStyle.ForeColor = Palette.Text;
        grid.DefaultCellStyle.SelectionBackColor = Palette.Surface3;
        grid.DefaultCellStyle.SelectionForeColor = Palette.Text;
        grid.DefaultCellStyle.Font = UiFont.Small;
        grid.DefaultCellStyle.Padding = new Padding(Palette.S(grid, 8), 0, Palette.S(grid, 8), 0);
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Palette.Surface;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Palette.TextDim;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Palette.Surface;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Palette.TextDim;

        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex != -1) return;
            var g = e.Graphics!;
            var bounds = e.CellBounds;
            using (var b = new SolidBrush(Palette.Surface)) g.FillRectangle(b, bounds);
            using (var line = new Pen(Palette.Border, 1f)) g.DrawLine(line, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
            var alignment = e.ColumnIndex >= 0 && e.ColumnIndex < grid.Columns.Count ? grid.Columns[e.ColumnIndex].DefaultCellStyle.Alignment : DataGridViewContentAlignment.MiddleLeft;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            int padL = Palette.S(grid, 8);
            int padR = Palette.S(grid, 8);
            if (alignment is DataGridViewContentAlignment.MiddleRight or DataGridViewContentAlignment.TopRight or DataGridViewContentAlignment.BottomRight)
                flags |= TextFormatFlags.Right;
            else if (alignment is DataGridViewContentAlignment.MiddleCenter or DataGridViewContentAlignment.TopCenter or DataGridViewContentAlignment.BottomCenter)
                flags |= TextFormatFlags.HorizontalCenter;
            else
                flags |= TextFormatFlags.Left;
            var rect = new Rectangle(bounds.X + padL, bounds.Y, Math.Max(4, bounds.Width - padL - padR), bounds.Height - 1);
            var header = e.ColumnIndex >= 0 && e.ColumnIndex < grid.Columns.Count ? grid.Columns[e.ColumnIndex].HeaderText : "";
            TextRenderer.DrawText(g, header, UiFont.TinyBold, rect, Palette.TextDim, flags);
            e.Handled = true;
        };
        grid.HandleCreated += (_, _) => NativeMethods.UseDarkScrollbars(grid);
    }

    public static Region RoundedRegion(Control control, int radius)
    {
        if (control.Width < 4 || control.Height < 4) return new Region();
        using var path = Palette.RoundRect(new RectangleF(0, 0, control.Width, control.Height), Palette.S(control, radius));
        return new Region(path);
    }
}
