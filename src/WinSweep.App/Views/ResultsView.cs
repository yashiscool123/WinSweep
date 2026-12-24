using System.Drawing.Drawing2D;
using WinSweep.App.Controls;
using WinSweep.App.Theme;
using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Views;

/// <summary>Stats, filters, grouped results grid, bulk selection and the Clean Selected action bar.</summary>
public sealed class ResultsView : UserControl
{
    private enum CheckState { Unchecked, Checked, Indeterminate }

    private sealed class GridRow
    {
        public bool IsCategory;
        public string Category = "";
        public CleanItem? Item;
        public List<CleanItem> Items = new();
    }

    private sealed class BufferedGrid : DataGridView
    {
        private readonly ResultsView _view;
        private ResultsGridAccessibleObject? _accessible;

        public BufferedGrid(ResultsView view)
        {
            _view = view;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override AccessibleObject CreateAccessibilityInstance() =>
            _accessible = new ResultsGridAccessibleObject(_view, this);

        public void ResetAccessibility()
        {
            if (_accessible == null) return;
            NotifyAccessibilityViewChanged();
        }

        public void NotifyAccessibilityViewChanged()
        {
            if (_accessible == null) return;
            try { AccessibilityNotifyClients(AccessibleEvents.Reorder, -1); } catch { }
        }

        // The built-in DataGridView accessibility tree exposes every row and every cell (thousands of
        // elements), so UI Automation reads are slow and can time out. This provider keeps the
        // DataGridView UIA patterns (for direct row/column access) but limits the UIA tree to the
        // rows that are visible in the viewport and gives each row a real name and value.
        private sealed class ResultsGridAccessibleObject : DataGridViewAccessibleObject, IRowRoot
        {
            private readonly ResultsView _view;
            private readonly BufferedGrid _grid;

            public ResultsGridAccessibleObject(ResultsView view, BufferedGrid grid) : base(grid)
            {
                _view = view;
                _grid = grid;
            }

            internal ResultsView View => _view;
            internal AccessibleObject? GetHeader() => _grid.ColumnHeadersVisible ? base.GetChild(0) : null;
            ResultsView IRowRoot.View => _view;
            (int First, int Last) IRowRoot.GetDisplayedRange() => GetDisplayedRange();
            AccessibleObject? IRowRoot.GetRowObject(int rowIndex) => GetRowObject(rowIndex);
            AccessibleObject? IRowRoot.GetHeader() => GetHeader();

            public override string? Description
            {
                get
                {
                    if (_view._report == null) return "No scan results.";
                    int shown = _view._visible.Count;
                    int selected = _view._report.Items.Count(i => i.Selected);
                    return $"{shown} {(shown == 1 ? "item" : "items")} shown, {selected} selected. Only visible rows are listed. Use the search box or filter to narrow the list.";
                }
            }

            internal (int First, int Last) GetDisplayedRange()
            {
                int count = _grid.Rows.Count;
                if (count == 0 || !_grid.IsHandleCreated) return (-1, -1);
                int first = -1, last = -1;
                try
                {
                    first = _grid.Rows.GetFirstRow(DataGridViewElementStates.Visible | DataGridViewElementStates.Displayed);
                    last = _grid.Rows.GetLastRow(DataGridViewElementStates.Visible | DataGridViewElementStates.Displayed);
                }
                catch { }
                if (first < 0 || last < first)
                {
                    try
                    {
                        first = _grid.FirstDisplayedScrollingRowIndex;
                        if (first < 0) first = _grid.Rows.GetFirstRow(DataGridViewElementStates.Visible);
                        int displayed = Math.Max(1, _grid.DisplayedRowCount(true));
                        last = Math.Min(count - 1, first + displayed - 1);
                    }
                    catch { first = 0; last = Math.Min(count - 1, 15); }
                }
                if (first < 0) return (-1, -1);
                return (first, Math.Min(last, count - 1));
            }

            private List<Control> VisibleScrollBars()
            {
                var bars = new List<Control>();
                foreach (Control control in _grid.Controls)
                    if (control is ScrollBar && control.Visible) bars.Add(control);
                return bars;
            }

            internal AccessibleObject? GetRowObject(int rowIndex)
            {
                if (rowIndex < 0 || rowIndex >= _grid.Rows.Count) return null;
                return _grid.Rows[rowIndex].AccessibilityObject;
            }

            public override int GetChildCount()
            {
                if (!_grid.IsHandleCreated) return 0;
                int count = _grid.ColumnHeadersVisible ? 1 : 0;
                var (first, last) = GetDisplayedRange();
                if (first >= 0 && last >= first) count += last - first + 1;
                count += VisibleScrollBars().Count;
                return count;
            }

            public override AccessibleObject? GetChild(int index)
            {
                if (index < 0 || !_grid.IsHandleCreated) return null;
                if (_grid.ColumnHeadersVisible)
                {
                    if (index == 0) return base.GetChild(0);
                    index--;
                }
                var (first, last) = GetDisplayedRange();
                int rows = first >= 0 && last >= first ? last - first + 1 : 0;
                if (index < rows) return GetRowObject(first + index);
                index -= rows;
                var bars = VisibleScrollBars();
                if (index >= 0 && index < bars.Count) return bars[index].AccessibilityObject;
                return null;
            }

            public override AccessibleObject? HitTest(int x, int y)
            {
                if (!_grid.IsHandleCreated) return null;
                Point pt = _grid.PointToClient(new Point(x, y));
                if (!_grid.ClientRectangle.Contains(pt)) return null;
                var hit = _grid.HitTest(pt.X, pt.Y);
                if (hit.Type == DataGridViewHitTestType.Cell && hit.RowIndex >= 0)
                {
                    var (first, last) = GetDisplayedRange();
                    if (hit.RowIndex >= first && hit.RowIndex <= last) return GetRowObject(hit.RowIndex);
                }
                if (hit.Type == DataGridViewHitTestType.ColumnHeader && _grid.ColumnHeadersVisible) return base.GetChild(0);
                return base.HitTest(x, y) ?? this;
            }

            public override AccessibleObject? GetFocused()
            {
                if (!_grid.Focused || _grid.CurrentRow == null) return null;
                var (first, last) = GetDisplayedRange();
                int rowIndex = _grid.CurrentRow.Index;
                return rowIndex >= first && rowIndex <= last ? GetRowObject(rowIndex) : null;
            }
        }
    }

    private readonly StatCard _statTotal, _statAi, _statWindows, _statRegistry;
    private readonly SearchBox _search;
    private readonly SegmentControl _riskSegment;
    private readonly ModernButton _btnRecommended, _btnAll, _btnNone, _btnFlagged;
    private readonly Panel _toolbar;
    private readonly CardPanel _gridCard;
    private readonly BufferedGrid _grid;
    private readonly Label _emptyLabel;
    private readonly CardPanel _actionBar;
    private readonly Label _selectionLabel, _selectionSub;
    private readonly ModernButton _cleanButton;
    private readonly ToolTip _tips = new();
    private readonly bool _isAdmin;
    private readonly CleaningPreferences _preferences;

    private ScanReport? _report;
    private List<CleanItem> _visible = new();
    private HashSet<CleanItem> _visibleSet = new();
    private bool _busy;
    private bool _suppressFilter;

    public event EventHandler? CleanRequested;

    public ResultsView(bool isAdmin = true, CleaningPreferences? preferences = null)
    {
        _isAdmin = isAdmin;
        _preferences = preferences ?? CleaningSelectionStore.Load();
        BackColor = Palette.Bg;
        DoubleBuffered = true;

        // Stats row.
        _statTotal = new StatCard { Title = "RECLAIMABLE", Icon = IconKind.Sparkle, Accent = Palette.Accent };
        _statAi = new StatCard { Title = "AI LEFTOVERS", Icon = IconKind.Cpu, Accent = Palette.Violet };
        _statWindows = new StatCard { Title = "WINDOWS & UPDATES", Icon = IconKind.Windows, Accent = Palette.Blue };
        _statRegistry = new StatCard { Title = "REGISTRY ITEMS", Icon = IconKind.Database, Accent = Palette.Red };

        var stats = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Palette.Bg, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty };
        stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _statTotal.Dock = _statAi.Dock = _statWindows.Dock = _statRegistry.Dock = DockStyle.Fill;
        _statTotal.Margin = new Padding(0, 0, 6, 0);
        _statAi.Margin = new Padding(6, 0, 6, 0);
        _statWindows.Margin = new Padding(6, 0, 6, 0);
        _statRegistry.Margin = new Padding(6, 0, 0, 0);
        stats.Controls.Add(_statTotal, 0, 0);
        stats.Controls.Add(_statAi, 1, 0);
        stats.Controls.Add(_statWindows, 2, 0);
        stats.Controls.Add(_statRegistry, 3, 0);

        // Toolbar.
        _toolbar = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = new Padding(0, 12, 0, 8) };
        _search = new SearchBox { BackColor = Palette.Bg, FillColor = Palette.Surface, BorderColor = Palette.Border, FocusBorderColor = Palette.AccentPressed };
        _riskSegment = new SegmentControl { BackColor = Palette.Bg, Items = new[] { "All", "Safe", "Review" } };
        _btnRecommended = MakeToolbarButton("Recommended", 110);
        _btnAll = MakeToolbarButton("All", 48);
        _btnNone = MakeToolbarButton("None", 54);
        _btnFlagged = MakeToolbarButton("Flagged", 70);
        _toolbar.Controls.AddRange(new Control[] { _search, _riskSegment, _btnRecommended, _btnAll, _btnNone, _btnFlagged });
        _toolbar.Resize += (_, _) => LayoutToolbar();

        _tips.AutoPopDelay = 9000;
        _tips.InitialDelay = 350;
        _tips.ReshowDelay = 150;
        _tips.ShowAlways = true;
        _tips.SetToolTip(_btnRecommended, "Reset selection to the safe items that are on by default.");
        _tips.SetToolTip(_btnAll, "Select every item in the report, including items hidden by the filter.");
        _tips.SetToolTip(_btnNone, "Clear every selection, including items hidden by the filter.");
        _tips.SetToolTip(_btnFlagged, "Add all Review and Caution items to the selection, except opt-in sign-in and license data.");
        _tips.SetToolTip(_riskSegment, "Show all risks, only safe items, or only items that need review.");

        // Grid card.
        _gridCard = new CardPanel { Dock = DockStyle.Fill, FillColor = Palette.Surface, BackColor = Palette.Bg, BorderColor = Palette.Border, Radius = 12, Padding = new Padding(1), Margin = Padding.Empty };
        _grid = new BufferedGrid(this)
        {
            Dock = DockStyle.Fill,
            BackgroundColor = Palette.Surface,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.None,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = Palette.S(this, 36),
            RowHeadersVisible = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AllowUserToResizeColumns = false,
            AllowUserToOrderColumns = false,
            MultiSelect = false,
            ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            RowTemplate = new ResultsGridRow { Height = Palette.S(this, 40) },
            ShowCellToolTips = true,
            TabStop = true,
            AccessibleName = "Scan results"
        };
        _grid.DefaultCellStyle.BackColor = Palette.Surface;
        _grid.DefaultCellStyle.ForeColor = Palette.Text;
        _grid.DefaultCellStyle.SelectionBackColor = Palette.Surface3;
        _grid.DefaultCellStyle.SelectionForeColor = Palette.Text;
        _grid.DefaultCellStyle.Font = UiFont.Body;
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Palette.Surface;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Palette.TextDim;
        _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Palette.Surface;
        _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Palette.TextDim;

        var colCheck = new DataGridViewTextBoxColumn { HeaderText = "", Width = Palette.S(this, 44), ReadOnly = true, Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable };
        var colName = new DataGridViewTextBoxColumn { HeaderText = "ITEM", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 43, MinimumWidth = Palette.S(this, 160), ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable };
        var colWhere = new DataGridViewTextBoxColumn { HeaderText = "LOCATION / DETAILS", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 57, MinimumWidth = Palette.S(this, 180), ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable };
        var colSize = new DataGridViewTextBoxColumn { HeaderText = "SIZE", Width = Palette.S(this, 102), ReadOnly = true, Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable };
        var colRisk = new DataGridViewTextBoxColumn { HeaderText = "RISK", Width = Palette.S(this, 88), ReadOnly = true, Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable };
        _grid.Columns.AddRange(new DataGridViewColumn[] { colCheck, colName, colWhere, colSize, colRisk });

        colName.DefaultCellStyle.Font = UiFont.Body;
        colName.DefaultCellStyle.ForeColor = Palette.Text;
        colName.DefaultCellStyle.SelectionForeColor = Palette.Text;
        colWhere.DefaultCellStyle.Font = UiFont.Small;
        colWhere.DefaultCellStyle.ForeColor = Palette.TextMuted;
        colWhere.DefaultCellStyle.SelectionForeColor = Palette.TextMuted;
        _grid.CellPainting += Grid_CellPainting;
        _grid.CellClick += Grid_CellClick;
        _grid.CellDoubleClick += Grid_CellDoubleClick;
        _grid.CellToolTipTextNeeded += Grid_CellToolTipTextNeeded;
        _grid.KeyDown += Grid_KeyDown;
        _grid.Resize += (_, _) => UpdateGridRegion();
        _grid.Scroll += (_, _) => _grid.NotifyAccessibilityViewChanged();
        _grid.HandleCreated += (_, _) => NativeMethods.UseDarkScrollbars(_grid);

        _emptyLabel = new Label
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Surface,
            ForeColor = Palette.TextMuted,
            Font = UiFont.Body,
            TextAlign = ContentAlignment.MiddleCenter,
            Visible = false,
            Padding = new Padding(Palette.S(this, 24))
        };
        _emptyLabel.Resize += (_, _) => UpdateEmptyRegion();
        _gridCard.Controls.Add(_grid);
        _gridCard.Controls.Add(_emptyLabel);
        _emptyLabel.BringToFront();

        // Action bar.
        _actionBar = new CardPanel { Dock = DockStyle.Fill, FillColor = Palette.Surface, BackColor = Palette.Bg, BorderColor = Palette.Border, Radius = 12, Margin = new Padding(0, 12, 0, 0) };
        _selectionLabel = new Label { AutoSize = false, BackColor = Palette.Surface, ForeColor = Palette.Text, Font = UiFont.BodyBold, AutoEllipsis = true, Text = "No items selected" };
        _selectionSub = new Label { AutoSize = false, BackColor = Palette.Surface, ForeColor = Palette.TextMuted, Font = UiFont.Small, AutoEllipsis = true, Text = "Select items above or use the bulk buttons." };
        _cleanButton = new ModernButton { Text = "Clean selected", Style = ModernButtonStyle.Danger, Icon = IconKind.Trash, Width = 178, Height = 40, BackColor = Palette.Surface, CornerRadius = 10 };
        _cleanButton.Click += (_, _) => { if (!_busy) CleanRequested?.Invoke(this, EventArgs.Empty); };
        _actionBar.Controls.AddRange(new Control[] { _selectionLabel, _selectionSub, _cleanButton });
        _actionBar.Resize += (_, _) => LayoutActionBar();

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Palette.Bg, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty, Padding = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.Controls.Add(stats, 0, 0);
        layout.Controls.Add(_toolbar, 0, 1);
        layout.Controls.Add(_gridCard, 0, 2);
        layout.Controls.Add(_actionBar, 0, 3);
        Controls.Add(layout);

        _btnRecommended.Click += (_, _) => { if (!_busy) { SetSelectionMode(0); } };
        _btnAll.Click += (_, _) => { if (!_busy) { SetSelectionMode(1); } };
        _btnNone.Click += (_, _) => { if (!_busy) { SetSelectionMode(2); } };
        _btnFlagged.Click += (_, _) => { if (!_busy) { SetSelectionMode(3); } };
        _search.TextChanged += (_, _) => { if (!_suppressFilter) RebuildGrid(); };
        _riskSegment.SelectedIndexChanged += (_, _) => { if (!_suppressFilter) RebuildGrid(); };
    }

    private ModernButton MakeToolbarButton(string text, int width)
    {
        return new ModernButton
        {
            Text = text,
            Style = ModernButtonStyle.Ghost,
            Pill = true,
            Width = width,
            Height = 32,
            BackColor = Palette.Bg,
            Font = UiFont.SmallBold
        };
    }

    public void SetReport(ScanReport report)
    {
        _report = report;
        // Apply the user's saved check boxes. Unsaved items keep the rule default.
        // In standard mode, system items stay unchecked until the user picks them.
        CleaningSelectionStore.Apply(_preferences, report, _isAdmin);
        _suppressFilter = true;
        _search.Text = "";
        _riskSegment.SelectedIndex = 0;
        _suppressFilter = false;
        RebuildGrid();
        UpdateStats();
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        _btnRecommended.Enabled = _btnAll.Enabled = _btnNone.Enabled = _btnFlagged.Enabled = !busy;
        _riskSegment.Enabled = !busy;
        _search.Enabled = !busy;
        UpdateSelectionUi();
    }

    /// <summary>Updates the report after a cleanup: removes finished items and recalculates partial ones.</summary>
    public ScanReport ApplyCleanResult(CleanResult result)
    {
        if (_report == null) return new ScanReport();
        var map = new Dictionary<string, ItemResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in result.ItemResults) map[r.ItemId] = r;

        var remaining = new List<CleanItem>();
        foreach (var item in _report.Items)
        {
            if (map.TryGetValue(item.Id, out var r))
            {
                if (r.Outcome is ItemOutcome.Cleaned or ItemOutcome.Skipped) continue;

                if (r.Outcome == ItemOutcome.Partial)
                {
                    if (item.Kind == ItemKind.Files)
                    {
                        item.Paths = item.Paths.Where(p => { try { return File.Exists(p); } catch { return false; } }).ToList();
                        if (item.Paths.Count == 0) continue;
                        long bytes = 0;
                        foreach (var p in item.Paths) { try { bytes += new FileInfo(p).Length; } catch { } }
                        item.Bytes = bytes;
                        item.FileCount = item.Paths.Count;
                    }
                    else if (item.Kind == ItemKind.DirectoryContents)
                    {
                        item.Bytes = Math.Max(0, item.Bytes - r.BytesFreed);
                        int left = Math.Max(0, item.FileCount - r.FilesDeleted);
                        if (left == 0 && r.FilesSkipped == 0) continue;
                        item.FileCount = Math.Max(left, r.FilesSkipped);
                    }
                }
                if (!_isAdmin && item.NeedsAdmin) item.Selected = false;
            }
            remaining.Add(item);
        }

        _report.Items = remaining;
        RebuildGrid();
        UpdateStats();
        return _report;
    }

    private void SetSelectionMode(int mode)
    {
        if (_report == null) return;
        foreach (var item in _report.Items)
        {
            switch (mode)
            {
                case 0: item.Selected = item.DefaultSelected && (_isAdmin || !item.NeedsAdmin); break; // Recommended
                case 1: item.Selected = true; break;                 // All
                case 2: item.Selected = false; break;                // None
                case 3: if (!Categories.IsSensitive(item.Category) && item.Risk != RiskLevel.Safe) item.Selected = true; break; // Flagged skips opt-in sign-in and license data
            }
        }
        RememberSelection();
        _grid.Invalidate();
        UpdateSelectionUi();
    }

    private void RememberSelection()
    {
        if (_report == null) return;
        CleaningSelectionStore.Remember(_preferences, _report.Items, _isAdmin);
        try { CleaningSelectionStore.Save(_preferences); }
        catch (Exception ex) { AppPaths.WriteLog("Could not save cleaning selections: " + ex.Message); }
    }

    private void UpdateStats()
    {
        if (_report == null)
        {
            _statTotal.SetValues("0 B", "No items found");
            _statAi.SetValues("0 B", "No AI leftovers");
            _statWindows.SetValues("0 B", "No Windows leftovers");
            _statRegistry.SetValues("0", "No registry junk found");
            return;
        }

        long aiBytes = _report.BytesFor(Categories.AiCache, Categories.AiHistory, Categories.AiModels);
        int aiCount = _report.CountFor(Categories.AiCache, Categories.AiHistory, Categories.AiModels);
        long winBytes = _report.BytesFor(Categories.WindowsTemp, Categories.WindowsUpdate, Categories.OldDrivers);
        int winCount = _report.CountFor(Categories.WindowsTemp, Categories.WindowsUpdate, Categories.OldDrivers);
        int regCount = _report.CountFor(Categories.Registry);
        long regEntries = _report.RegistryEntryCount;

        _statTotal.SetValues(ByteFormatter.Format(_report.TotalBytes), _report.Items.Count == 0 ? "No items found" : $"{_report.Items.Count} items found");
        _statAi.SetValues(ByteFormatter.Format(aiBytes), aiCount == 0 ? "No AI leftovers" : $"{aiCount} items found");
        _statWindows.SetValues(ByteFormatter.Format(winBytes), winCount == 0 ? "No Windows leftovers" : $"{winCount} items found");
        _statRegistry.SetValues(regEntries.ToString("N0"), regCount == 0 ? "No registry junk found" : regCount == 1 ? "1 item · backup first" : $"{regCount} items · backup first");
    }

    private void RebuildGrid()
    {
        if (_report == null)
        {
            _visible.Clear();
            _visibleSet.Clear();
            _grid.Rows.Clear();
            UpdateEmptyState();
            UpdateSelectionUi();
            return;
        }

        string query = _search.Text.Trim();
        int filter = _riskSegment.SelectedIndex;
        _visible = _report.Items.Where(item =>
        {
            if (filter == 1 && item.Risk != RiskLevel.Safe) return false;
            if (filter == 2 && item.Risk == RiskLevel.Safe) return false;
            if (query.Length == 0) return true;
            return item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   item.Location.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   item.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   item.Description.Contains(query, StringComparison.OrdinalIgnoreCase);
        }).ToList();
        _visibleSet = new HashSet<CleanItem>(_visible);

        int S(int px) => Palette.S(this, px);
        _grid.SuspendLayout();
        _grid.Rows.Clear();

        foreach (var group in _visible.GroupBy(i => i.Category))
        {
            var list = group.ToList();
            string category = list[0].Category;

            int catIndex = _grid.Rows.Add();
            var catRow = _grid.Rows[catIndex];
            catRow.Tag = new GridRow { IsCategory = true, Category = category, Items = list };
            catRow.Height = S(36);
            catRow.Cells[0].Value = "";
            catRow.Cells[1].Value = category;
            catRow.Cells[2].Value = $"{list.Count} {(list.Count == 1 ? "item" : "items")}";
            catRow.Cells[3].Value = GroupSizeText(category, list);
            catRow.Cells[4].Value = "";

            foreach (var item in list)
            {
                int idx = _grid.Rows.Add();
                var row = _grid.Rows[idx];
                row.Tag = new GridRow { Item = item };
                row.Height = S(40);
                row.Cells[0].Value = "";
                row.Cells[1].Value = item.Name;
                row.Cells[2].Value = item.Location;
                row.Cells[3].Value = item.SizeText;
                row.Cells[4].Value = item.RiskLabel;
                row.Cells[1].Style.Padding = new Padding(S(10), 0, S(6), 0);
                row.Cells[2].Style.Padding = new Padding(S(8), 0, S(8), 0);
                row.Cells[1].Style.Font = UiFont.Body;
                row.Cells[1].Style.ForeColor = Palette.Text;
                row.Cells[1].Style.SelectionForeColor = Palette.Text;
                row.Cells[2].Style.Font = UiFont.Small;
                row.Cells[2].Style.ForeColor = Palette.TextMuted;
                row.Cells[2].Style.SelectionForeColor = Palette.TextMuted;
            }
        }

        _grid.ResumeLayout();
        try { _grid.ClearSelection(); _grid.CurrentCell = null; } catch { }
        _grid.ResetAccessibility();
        UpdateEmptyState();
        UpdateSelectionUi();
    }

    private void UpdateEmptyState()
    {
        bool empty = _visible.Count == 0;
        _emptyLabel.Visible = empty;
        _grid.Visible = !empty;
        if (empty)
        {
            _emptyLabel.Text = _report == null || _report.Items.Count == 0
                ? "No junk was found in the selected locations.\r\nYour PC is already clean."
                : "No items match your search or filter.\r\nTry a different word or set the filter to All.";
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

    private void UpdateGridRegion()
    {
        if (_grid.Width < 4 || _grid.Height < 4) return;
        using var path = Palette.RoundRect(new RectangleF(0, 0, _grid.Width, _grid.Height), Palette.S(this, 11));
        _grid.Region = new Region(path);
    }

    private void UpdateSelectionUi()
    {
        if (_report == null)
        {
            _selectionLabel.Text = "No items selected";
            _selectionSub.Text = "Run a scan first.";
            _cleanButton.Enabled = false;
            return;
        }

        var selected = _report.Items.Where(i => i.Selected).ToList();
        int count = selected.Count;
        _selectionLabel.Text = count == 0 ? "No items selected" : $"{count} {(count == 1 ? "item" : "items")} selected";

        if (count == 0)
        {
            _selectionSub.Text = "Select items above or use the bulk buttons.";
        }
        else
        {
            long bytes = selected.Sum(i => i.Bytes);
            int registryEntries = selected.Where(i => i.Kind is ItemKind.RegistryKey or ItemKind.RegistryValues)
                .Sum(i => i.Kind == ItemKind.RegistryKey ? 1 : Math.Max(i.EntryCount, i.ValueNames?.Count ?? 0));
            int registryItems = selected.Count(i => i.Kind is ItemKind.RegistryKey or ItemKind.RegistryValues);
            int drivers = selected.Count(i => i.Kind == ItemKind.DriverPackage);
            int dism = selected.Count(i => i.Kind == ItemKind.Dism);
            int hidden = selected.Count(i => !_visibleSet.Contains(i));

            var parts = new List<string>();
            if (hidden > 0) parts.Add($"{hidden} hidden by filter");
            if (bytes > 0) parts.Add($"{ByteFormatter.Format(bytes)} of files");
            if (registryItems > 0) parts.Add($"{registryEntries:N0} registry {(registryEntries == 1 ? "entry" : "entries")} · backup first");
            if (drivers > 0) parts.Add($"{drivers} driver {(drivers == 1 ? "package" : "packages")}");
            if (dism > 0) parts.Add("DISM component cleanup");
            if (parts.Count == 0) parts.Add("No measurable size");
            _selectionSub.Text = string.Join("  ·  ", parts);
        }

        _cleanButton.Enabled = !_busy && count > 0;
    }

    private void LayoutToolbar()
    {
        if (_toolbar.Width < 100) return;
        int S(int px) => Palette.S(this, px);
        int width = _toolbar.ClientSize.Width;
        int height = _toolbar.ClientSize.Height;
        int segW = S(196);
        int gap = S(6);
        int[] widths = { S(108), S(46), S(52), S(68) };
        int buttonsW = widths.Sum() + gap * 3;
        int buttonsStart = Math.Max(0, width - buttonsW);
        int searchW = Math.Clamp((int)(width * 0.24), S(150), S(250));
        if (searchW + S(10) + segW > buttonsStart - S(8))
            searchW = Math.Max(S(110), buttonsStart - S(8) - segW - S(10));

        _search.SetBounds(0, 0, searchW, S(38));
        _riskSegment.SetBounds(searchW + S(10), S(1), segW, S(36));

        int x = buttonsStart;
        int y = Math.Max(0, (height - S(32)) / 2);
        var buttons = new[] { _btnRecommended, _btnAll, _btnNone, _btnFlagged };
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].SetBounds(x, y, widths[i], S(32));
            x += widths[i] + gap;
        }
    }

    private void LayoutActionBar()
    {
        if (_actionBar.Width < 100) return;
        int S(int px) => Palette.S(this, px);
        int bw = S(178);
        int bh = S(40);
        int w = _actionBar.ClientSize.Width;
        int h = _actionBar.ClientSize.Height;
        _cleanButton.Size = new Size(bw, bh);
        _cleanButton.Location = new Point(w - bw - S(14), (h - bh) / 2);
        int textW = Math.Max(20, w - bw - S(46));
        _selectionLabel.SetBounds(S(18), S(9), textW, S(22));
        _selectionSub.SetBounds(S(18), S(31), textW, S(19));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutToolbar();
        LayoutActionBar();
    }

    private void ToggleRow(DataGridViewRow row)
    {
        if (_busy || row.Tag is not GridRow gr) return;
        if (gr.IsCategory)
        {
            bool all = gr.Items.All(i => i.Selected);
            foreach (var item in gr.Items) item.Selected = !all;
        }
        else if (gr.Item != null)
        {
            gr.Item.Selected = !gr.Item.Selected;
        }
        RememberSelection();
        _grid.Invalidate();
        UpdateSelectionUi();
    }

    private void Grid_CellClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (_busy || e.RowIndex < 0 || e.ColumnIndex != 0) return;
        ToggleRow(_grid.Rows[e.RowIndex]);
    }

    private void Grid_CellDoubleClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (_busy || e.RowIndex < 0 || e.ColumnIndex == 0) return;
        ToggleRow(_grid.Rows[e.RowIndex]);
    }

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        if (_busy) return;
        if (e.KeyCode == Keys.Space && _grid.CurrentRow != null)
        {
            ToggleRow(_grid.CurrentRow);
            e.Handled = true;
        }
    }

    private void Grid_CellToolTipTextNeeded(object? sender, DataGridViewCellToolTipTextNeededEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        if (_grid.Rows[e.RowIndex].Tag is not GridRow gr) return;
        if (gr.IsCategory)
        {
            var info = Categories.Find(gr.Category);
            if (info != null) e.ToolTipText = info.Description;
        }
        else if (gr.Item != null)
        {
            var text = $"{gr.Item.Name}\n{gr.Item.Location}\n\n{gr.Item.Description}";
            if (gr.Item.NeedsAdmin && !_isAdmin) text += "\n\nNeeds administrator rights. Restart WinSweep as administrator to clean this item.";
            e.ToolTipText = text.Length > 900 ? text[..900] + "…" : text;
        }
    }

    private static string GroupSizeText(string category, List<CleanItem> items)
    {
        if (category == Categories.Registry)
        {
            long entries = items.Sum(i => i.Kind == ItemKind.RegistryKey ? 1 : Math.Max(i.EntryCount, i.ValueNames?.Count ?? 0));
            return $"{entries:N0} {(entries == 1 ? "entry" : "entries")}";
        }
        long bytes = items.Sum(i => i.Bytes);
        if (category == Categories.OldDrivers && bytes == 0 && items.All(i => i.SizeUnknown)) return "Unknown";
        return ByteFormatter.Format(bytes);
    }

    private static CheckState GroupState(List<CleanItem> items)
    {
        int selected = items.Count(i => i.Selected);
        if (selected == 0) return CheckState.Unchecked;
        return selected == items.Count ? CheckState.Checked : CheckState.Indeterminate;
    }

    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex == -1)
        {
            PaintHeader(e);
            return;
        }
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        if (_grid.Rows[e.RowIndex].Tag is not GridRow gr) return;

        var g = e.Graphics!;
        var bounds = e.CellBounds;
        int col = e.ColumnIndex;
        int S(int px) => Palette.S(this, px);

        if (col == 0)
        {
            bool cat = gr.IsCategory;
            Color bg = cat ? Palette.Surface2 : (_grid.Rows[e.RowIndex].Selected ? Palette.Surface3 : Palette.Surface);
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, bounds);
            var state = cat ? GroupState(gr.Items) : (gr.Item!.Selected ? CheckState.Checked : CheckState.Unchecked);
            DrawCheckBox(g, bounds, state, S(16), S(4));
            e.Handled = true;
            return;
        }
        if (gr.IsCategory)
        {
            PaintCategoryCell(g, bounds, gr, col, S);
            e.Handled = true;
            return;
        }

        var item = gr.Item!;
        if (col == 3)
        {
            Color bg = _grid.Rows[e.RowIndex].Selected ? Palette.Surface3 : Palette.Surface;
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, bounds);
            bool muted = item.Kind is ItemKind.RegistryKey or ItemKind.RegistryValues or ItemKind.Dism;
            var rect = new Rectangle(bounds.X, bounds.Y, bounds.Width - S(10), bounds.Height);
            TextRenderer.DrawText(g, item.SizeText, muted ? UiFont.Small : UiFont.SmallBold, rect, muted ? Palette.TextMuted : Palette.Text,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            e.Handled = true;
        }
        else if (col == 4)
        {
            Color bg = _grid.Rows[e.RowIndex].Selected ? Palette.Surface3 : Palette.Surface;
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, bounds);
            var rc = Palette.RiskColor(item.Risk);
            int pillH = S(22);
            int pillW = Math.Min(S(66), bounds.Width - S(10));
            var pill = new RectangleF(bounds.X + S(5), bounds.Y + (bounds.Height - pillH) / 2f, pillW, pillH);
            using (var path = Palette.RoundRect(pill, pillH / 2f))
            using (var fill = new SolidBrush(Palette.Blend(bg, rc, 0.16))) g.FillPath(fill, path);
            using (var path = Palette.RoundRect(pill, pillH / 2f))
            using (var pen = new Pen(Palette.Blend(bg, rc, 0.45), 1f)) g.DrawPath(pen, path);
            TextRenderer.DrawText(g, item.RiskLabel, UiFont.TinyBold, Rectangle.Round(pill), rc,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            e.Handled = true;
        }
    }

    private void PaintHeader(DataGridViewCellPaintingEventArgs e)
    {
        var g = e.Graphics!;
        var bounds = e.CellBounds;
        using (var b = new SolidBrush(Palette.Surface)) g.FillRectangle(b, bounds);
        using (var pen = new Pen(Palette.Border, 1f)) g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);

        int S(int px) => Palette.S(this, px);
        string text = e.ColumnIndex switch { 1 => "ITEM", 2 => "LOCATION / DETAILS", 3 => "SIZE", 4 => "RISK", _ => "" };
        if (text.Length == 0) { e.Handled = true; return; }
        int padLeft = e.ColumnIndex == 1 ? S(10) : S(8);
        int padRight = e.ColumnIndex == 3 ? S(10) : S(8);
        var rect = new Rectangle(bounds.X + padLeft, bounds.Y, Math.Max(4, bounds.Width - padLeft - padRight), bounds.Height - 1);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | (e.ColumnIndex == 3 ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(g, text, UiFont.TinyBold, rect, Palette.TextDim, flags);
        e.Handled = true;
    }

    private void PaintCategoryCell(Graphics g, Rectangle bounds, GridRow gr, int col, Func<int, int> S)
    {
        using (var bg = new SolidBrush(Palette.Surface2)) g.FillRectangle(bg, bounds);
        using (var line = new Pen(Palette.Border, 1f)) g.DrawLine(line, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        var accent = Palette.AccentForCategory(gr.Category);

        if (col == 1)
        {
            using (var bar = new SolidBrush(accent))
            using (var barPath = Palette.RoundRect(new RectangleF(bounds.X + S(7), bounds.Y + S(10), S(3), Math.Max(4, bounds.Height - S(20))), S(3) / 2f))
                g.FillPath(bar, barPath);
            AppIcons.Draw(g, CategoryIcon(gr.Category), new RectangleF(bounds.X + S(18), bounds.Y + (bounds.Height - S(15)) / 2f, S(15), S(15)), accent, 1.8f);
            var rect = new Rectangle(bounds.X + S(40), bounds.Y, Math.Max(10, bounds.Width - S(44)), bounds.Height);
            TextRenderer.DrawText(g, gr.Category, UiFont.SmallBold, rect, Palette.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
        else if (col == 2)
        {
            var rect = new Rectangle(bounds.X + S(8), bounds.Y, Math.Max(10, bounds.Width - S(12)), bounds.Height);
            TextRenderer.DrawText(g, $"{gr.Items.Count} {(gr.Items.Count == 1 ? "item" : "items")}", UiFont.Small, rect, Palette.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
        else if (col == 3)
        {
            var rect = new Rectangle(bounds.X, bounds.Y, Math.Max(10, bounds.Width - S(10)), bounds.Height);
            TextRenderer.DrawText(g, GroupSizeText(gr.Category, gr.Items), UiFont.SmallBold, rect, Palette.Text,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    private static IconKind CategoryIcon(string category) => category switch
    {
        Categories.AiCache => IconKind.Cpu,
        Categories.AiHistory => IconKind.Clock,
        Categories.AiModels => IconKind.Download,
        Categories.WindowsTemp => IconKind.Folder,
        Categories.WindowsUpdate => IconKind.Windows,
        Categories.OldDrivers => IconKind.Wrench,
        Categories.OldInstallers => IconKind.Package,
        Categories.AppLogs => IconKind.AppWindow,
        Categories.BrowserCleaning => IconKind.Globe,
        Categories.DeveloperCaches => IconKind.Code,
        Categories.Leftovers => IconKind.Package,
        Categories.Registry => IconKind.Database,
        Categories.Sensitive => IconKind.Shield,
        _ => IconKind.Folder
    };

    private static void DrawCheckBox(Graphics g, Rectangle cell, CheckState state, int size, int radius)
    {
        Palette.Prepare(g);
        float x = cell.X + (cell.Width - size) / 2f;
        float y = cell.Y + (cell.Height - size) / 2f;
        var box = new RectangleF(x, y, size, size);
        using var path = Palette.RoundRect(box, radius);
        if (state == CheckState.Unchecked)
        {
            using var fill = new SolidBrush(Palette.Surface3);
            g.FillPath(fill, path);
            using var pen = new Pen(Palette.BorderLight, 1.5f);
            g.DrawPath(pen, path);
            return;
        }
        using (var fill = new SolidBrush(Palette.Accent)) g.FillPath(fill, path);
        if (state == CheckState.Indeterminate)
        {
            using var pen = new Pen(Palette.AccentInk, Math.Max(2f, size * 0.14f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            float cy = box.Y + box.Height / 2f;
            g.DrawLine(pen, box.X + size * 0.26f, cy, box.Right - size * 0.26f, cy);
        }
        else
        {
            AppIcons.Draw(g, IconKind.Check, RectangleF.Inflate(box, -size * 0.19f, -size * 0.19f), Palette.AccentInk, 2.5f);
        }
    }
    private interface IRowRoot
    {
        ResultsView View { get; }
        (int First, int Last) GetDisplayedRange();
        AccessibleObject? GetRowObject(int rowIndex);
        AccessibleObject? GetHeader();
    }

    // DataGridViewRowAccessibleObject is a protected nested type, so rows use this subclass to
    // give the row the item text and to navigate only over the visible rows.
    private sealed class ResultsGridRow : DataGridViewRow
    {
        protected override AccessibleObject CreateAccessibilityInstance() => new RowAccessibleObject(this);

        private sealed class RowAccessibleObject : DataGridViewRowAccessibleObject
        {
            private readonly ResultsGridRow _row;

            public RowAccessibleObject(ResultsGridRow row) : base(row)
            {
                _row = row;
            }

            private IRowRoot? Root =>
                _row.DataGridView?.AccessibilityObject as IRowRoot;
            private ResultsView? View => Root?.View;
            private GridRow? Info => _row.Tag as GridRow;
            private int RowIndex => _row.Index;

            public override string Name
            {
                get
                {
                    var info = Info;
                    if (info == null) return "";
                    if (info.IsCategory)
                        return $"{info.Category}, {info.Items.Count} {(info.Items.Count == 1 ? "item" : "items")}, {GroupSizeText(info.Category, info.Items)}";
                    return info.Item?.Name ?? "";
                }
            }

            public override string Value
            {
                get
                {
                    var parts = new List<string>();
                    for (int c = 0; c < _row.Cells.Count; c++)
                    {
                        string text = _row.Cells[c].Value?.ToString() ?? "";
                        if (text.Length > 0) parts.Add(text);
                    }
                    return string.Join("; ", parts);
                }
            }

            public override string? Description
            {
                get
                {
                    var info = Info;
                    if (info == null) return "";
                    if (info.IsCategory) return Categories.Find(info.Category)?.Description ?? "";
                    var item = info.Item;
                    if (item == null) return "";
                    string text = item.Description;
                    var view = View;
                    if (item.NeedsAdmin && view != null && !view._isAdmin) text += " Needs administrator rights.";
                    return text.Length > 600 ? text[..600] + "…" : text;
                }
            }

            public override AccessibleStates State
            {
                get
                {
                    var state = base.State | AccessibleStates.ReadOnly;
                    var info = Info;
                    if (info != null)
                    {
                        if (info.IsCategory)
                        {
                            var group = GroupState(info.Items);
                            if (group == CheckState.Checked) state |= AccessibleStates.Checked;
                            else if (group == CheckState.Indeterminate) state |= AccessibleStates.Mixed;
                        }
                        else if (info.Item?.Selected == true)
                        {
                            state |= AccessibleStates.Checked;
                        }
                    }
                    return state;
                }
            }

            public override string? DefaultAction => "Toggle selection";

            public override void DoDefaultAction()
            {
                View?.ToggleRow(_row);
            }

            public override int GetChildCount() => _row.Cells.Count;
            public override AccessibleObject? GetChild(int index) => base.GetChild(index);

            public override AccessibleObject? Navigate(AccessibleNavigation navdir)
            {
                var root = Root;
                int rowIndex = RowIndex;
                if (root == null || rowIndex < 0) return null;
                var (first, last) = root.GetDisplayedRange();
                if (first < 0) return null;
                switch (navdir)
                {
                    case AccessibleNavigation.FirstChild:
                        return GetChildCount() > 0 ? GetChild(0) : null;
                    case AccessibleNavigation.LastChild:
                        return GetChildCount() > 0 ? GetChild(GetChildCount() - 1) : null;
                    case AccessibleNavigation.Down:
                    case AccessibleNavigation.Next:
                        return rowIndex >= first && rowIndex < last ? root.GetRowObject(rowIndex + 1) : null;
                    case AccessibleNavigation.Up:
                    case AccessibleNavigation.Previous:
                        if (rowIndex > first && rowIndex <= last) return root.GetRowObject(rowIndex - 1);
                        if (rowIndex == first) return root.GetHeader();
                        return null;
                    default:
                        return null;
                }
            }
        }
    }
}
