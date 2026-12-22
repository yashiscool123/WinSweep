using WinSweep.App.Controls;
using WinSweep.App.Theme;
using WinSweep.Core.Cleaning;
using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Views;

/// <summary>Lists registry backups (.reg) and cleanup logs (.json).</summary>
public sealed class BackupsView : UserControl
{
    private readonly AppServices _services;
    private readonly Label _title, _subtitle;
    private readonly ModernButton _openFolderButton, _refreshButton;
    private readonly Panel _header;
    private readonly CardPanel _gridCard;
    private readonly BufferedGrid _grid;
    private readonly Label _emptyLabel;
    private readonly Label _footer;

    public BackupsView(AppServices services)
    {
        _services = services;
        BackColor = Palette.Bg;
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Bg,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(Palette.S(this, 28), Palette.S(this, 18), Palette.S(this, 28), Palette.S(this, 20)),
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Header.
        _header = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = Padding.Empty };
        _title = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.Text, Font = UiFont.H1, Text = "Backups & logs", AutoEllipsis = true, UseMnemonic = false };
        _subtitle = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.TextMuted, Font = UiFont.Body, Text = "Every registry clean writes a restorable .reg file first. Each cleanup also writes a log.", AutoEllipsis = true };
        _openFolderButton = new ModernButton { Text = "Open backup folder", Style = ModernButtonStyle.Secondary, Icon = IconKind.Folder, Width = 186, Height = 42, BackColor = Palette.Bg };
        _refreshButton = new ModernButton { Text = "Refresh", Style = ModernButtonStyle.Ghost, Icon = IconKind.Restart, Width = 112, Height = 42, BackColor = Palette.Bg };
        _openFolderButton.Click += (_, _) => ShellActions.ShowInExplorer(_services.BackupsDir);
        _refreshButton.Click += (_, _) => RefreshData();
        _header.Controls.AddRange(new Control[] { _title, _subtitle, _openFolderButton, _refreshButton });
        _header.Resize += (_, _) => LayoutHeader();

        // Hint card.
        var hint = new HintCard
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 12),
            HintText = "To restore a registry backup, open the Backups folder, double-click the .reg file, and confirm. Import only the backup you need. File deletion is permanent; the JSON log lists every result."
        };

        // Grid.
        _gridCard = new CardPanel { Dock = DockStyle.Fill, FillColor = Palette.Surface, BackColor = Palette.Bg, BorderColor = Palette.Border, Radius = 12, Padding = new Padding(1), Margin = Padding.Empty };
        _grid = new BufferedGrid { Dock = DockStyle.Fill };
        GridTheme.Apply(_grid, 42);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "TYPE", Width = Palette.S(this, 132), Resizable = DataGridViewTriState.False });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "CREATED", Width = Palette.S(this, 156), Resizable = DataGridViewTriState.False });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SIZE", Width = Palette.S(this, 86), Resizable = DataGridViewTriState.False, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DETAILS", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 58, MinimumWidth = Palette.S(this, 180) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "FILE", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 42, MinimumWidth = Palette.S(this, 160), DefaultCellStyle = { ForeColor = Palette.TextMuted, SelectionForeColor = Palette.TextMuted } });
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].Tag is BackupInfo info)
                ShellActions.ShowInExplorer(info.FilePath);
        };
        _grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].Tag is BackupInfo info)
                e.ToolTipText = info.FilePath;
        };
        _grid.Resize += (_, _) =>
        {
            if (_grid.Width > 4 && _grid.Height > 4) _grid.Region = GridTheme.RoundedRegion(_grid, 11);
        };

        _emptyLabel = new Label
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Surface,
            ForeColor = Palette.TextMuted,
            Font = UiFont.Body,
            TextAlign = ContentAlignment.MiddleCenter,
            Text = "No backups yet.\r\nRegistry backups and cleanup logs appear here after your first cleanup.",
            Visible = false,
            Padding = new Padding(Palette.S(this, 24))
        };
        _gridCard.Controls.Add(_grid);
        _gridCard.Controls.Add(_emptyLabel);
        _emptyLabel.Resize += (_, _) => UpdateEmptyRegion();
        _emptyLabel.BringToFront();

        _footer = new Label
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Bg,
            ForeColor = Palette.TextDim,
            Font = UiFont.Small,
            Margin = new Padding(2, Palette.S(this, 8), 0, 0),
            Text = "Double-click a row to show the file in Explorer.",
            AutoEllipsis = true
        };

        root.Controls.Add(_header, 0, 0);
        root.Controls.Add(hint, 0, 1);
        root.Controls.Add(_gridCard, 0, 2);
        root.Controls.Add(_footer, 0, 3);
        Controls.Add(root);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutHeader();
        if (Visible) RefreshData();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated) RefreshData();
    }

    private void LayoutHeader()
    {
        if (_header == null || _openFolderButton == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _header.ClientSize.Width;
        int openW = S(186), refreshW = S(112), gap = S(8);
        _openFolderButton.Size = new Size(openW, S(42));
        _refreshButton.Size = new Size(refreshW, S(42));
        _openFolderButton.Location = new Point(Math.Max(0, w - openW), S(8));
        _refreshButton.Location = new Point(Math.Max(0, w - openW - gap - refreshW), S(8));
        int textW = Math.Max(100, w - openW - refreshW - gap - S(20));
        _title.SetBounds(0, 0, textW, S(36));
        _subtitle.SetBounds(S(2), S(39), textW, S(24));
    }

    public void RefreshData()
    {
        List<BackupInfo> list;
        try { list = BackupStore.List(_services.BackupsDir); }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Could not read backups: " + ex.Message);
            list = new List<BackupInfo>();
        }

        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var info in list)
        {
            int idx = _grid.Rows.Add(
                info.Kind == BackupKind.RegistryBackup ? "Registry backup" : "Cleanup log",
                info.CreatedLocal.ToString("MMM d, yyyy · HH:mm"),
                ByteFormatter.Format(info.SizeBytes),
                info.Summary,
                Path.GetFileName(info.FilePath));
            var row = _grid.Rows[idx];
            row.Tag = info;
            row.Height = Palette.S(this, 42);
            if (info.Kind == BackupKind.RegistryBackup)
            {
                row.Cells[0].Style.ForeColor = Palette.Accent;
                row.Cells[0].Style.SelectionForeColor = Palette.Accent;
                row.Cells[0].Style.Font = UiFont.SmallBold;
            }
            else
            {
                row.Cells[0].Style.ForeColor = Palette.Text;
                row.Cells[0].Style.SelectionForeColor = Palette.Text;
                row.Cells[0].Style.Font = UiFont.SmallBold;
            }
        }
        _grid.ResumeLayout();
        try { _grid.ClearSelection(); _grid.CurrentCell = null; } catch { }

        bool empty = list.Count == 0;
        _emptyLabel.Visible = empty;
        _grid.Visible = !empty;
        if (empty)
        {
            UpdateEmptyRegion();
            _emptyLabel.BringToFront();
        }
    }

    private void UpdateEmptyRegion()
    {
        if (_emptyLabel.Width < 4 || _emptyLabel.Height < 4) return;
        using var path = Palette.RoundRect(new RectangleF(0, 0, _emptyLabel.Width, _emptyLabel.Height), Palette.S(this, 11));
        _emptyLabel.Region = new Region(path);
    }

    private sealed class HintCard : Control
    {
        public string HintText { get; set; } = "";

        public HintCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Palette.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Palette.Prepare(g);
            if (Width < 20 || Height < 10) return;
            int S(int px) => Palette.S(this, px);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Palette.RoundRect(rect, S(12)))
            using (var fill = new SolidBrush(Palette.Surface)) g.FillPath(fill, path);
            using (var path = Palette.RoundRect(rect, S(12)))
            using (var border = new Pen(Palette.Border, 1f)) g.DrawPath(border, path);
            int iconSize = S(17);
            AppIcons.Draw(g, IconKind.Shield, new RectangleF(S(16), (Height - iconSize) / 2f, iconSize, iconSize), Palette.Accent, 2f);
            int left = S(44), right = S(12), top = S(6), bottom = S(6);
            var textRect = new Rectangle(left, top, Math.Max(10, Width - left - right), Math.Max(10, Height - top - bottom));
            TextRenderer.DrawText(g, HintText, UiFont.Small, textRect, Palette.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        }
    }
}
