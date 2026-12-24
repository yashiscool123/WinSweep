using WinSweep.App.Controls;
using WinSweep.App.Dialogs;
using WinSweep.App.Theme;
using WinSweep.Core.Models;
using WinSweep.Core.Updates;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Views;

/// <summary>Read-only viewer for the flat TSV rule database, with folder and restore actions.</summary>
public sealed class RulesView : UserControl
{
    private readonly AppServices _services;
    private readonly RulesUpdateCoordinator _rulesUpdates;
    private readonly Label _title, _subtitle, _infoLabel, _footer;
    private readonly Label _rulesVersionLabel, _rulesStatusLabel;
    private readonly ModernButton _openFolderButton, _restoreButton, _rulesCheckButton;
    private readonly CheckBox _rulesAutoCheck;
    private readonly Panel _header;
    private readonly Panel _updateBar;
    private readonly Panel _toolbar;
    private bool _syncingRules;
    private readonly SegmentControl _segment;
    private readonly CardPanel _gridCard;
    private readonly BufferedGrid _grid;
    private readonly Label _emptyLabel;
    private RuleSet _rules = new();

    public RulesView(AppServices services, RulesUpdateCoordinator rulesUpdates)
    {
        _services = services;
        _rulesUpdates = rulesUpdates;
        BackColor = Palette.Bg;
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Bg,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(Palette.S(this, 28), Palette.S(this, 18), Palette.S(this, 28), Palette.S(this, 20)),
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Header.
        _header = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = Padding.Empty };
        _title = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.Text, Font = UiFont.H1, Text = "Rule database", AutoEllipsis = true };
        _subtitle = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.TextMuted, Font = UiFont.Body, Text = "Plain TSV files you can edit. Changes load on the next scan.", AutoEllipsis = true };
        _openFolderButton = new ModernButton { Text = "Open rules folder", Style = ModernButtonStyle.Secondary, Icon = IconKind.Folder, Width = 178, Height = 42, BackColor = Palette.Bg };
        _restoreButton = new ModernButton { Text = "Restore defaults", Style = ModernButtonStyle.Ghost, Icon = IconKind.Restart, Width = 156, Height = 42, BackColor = Palette.Bg };
        _openFolderButton.Click += (_, _) => ShellActions.ShowInExplorer(_services.RulesDir);
        _restoreButton.Click += (_, _) => RestoreDefaults();
        _header.Controls.AddRange(new Control[] { _title, _subtitle, _openFolderButton, _restoreButton });
        _header.Resize += (_, _) => LayoutHeader();

        // Separate rules database update bar.
        _updateBar = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = Padding.Empty };
        _rulesVersionLabel = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.Text, Font = UiFont.BodyBold, Text = "Rules database", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        _rulesStatusLabel = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.TextMuted, Font = UiFont.Small, Text = _rulesUpdates.StatusText, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        _rulesAutoCheck = new CheckBox
        {
            Text = "Update rules automatically",
            AutoSize = false,
            BackColor = Palette.Bg,
            ForeColor = Palette.Text,
            Font = UiFont.Body,
            FlatStyle = FlatStyle.Standard,
            UseMnemonic = false
        };
        _rulesCheckButton = new ModernButton { Text = "Check for rules updates", Style = ModernButtonStyle.Secondary, Icon = IconKind.Download, Width = 196, Height = 36, BackColor = Palette.Bg };
        _rulesCheckButton.Click += RulesCheckButton_Click;
        _rulesAutoCheck.CheckedChanged += (_, _) =>
        {
            if (!_syncingRules) _rulesUpdates.AutoUpdateRules = _rulesAutoCheck.Checked;
        };
        _updateBar.Controls.AddRange(new Control[] { _rulesVersionLabel, _rulesStatusLabel, _rulesAutoCheck, _rulesCheckButton });
        _updateBar.Resize += (_, _) => LayoutUpdateBar();

        // Toolbar.
        _toolbar = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = Padding.Empty };
        _segment = new SegmentControl { BackColor = Palette.Bg, Items = new[] { "File rules", "Browser rules", "Registry rules" } };
        _infoLabel = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.TextMuted, Font = UiFont.Small, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        _segment.SelectedIndexChanged += (_, _) => RebuildGrid();
        _toolbar.Controls.Add(_segment);
        _toolbar.Controls.Add(_infoLabel);
        _toolbar.Resize += (_, _) => LayoutToolbar();

        // Grid.
        _gridCard = new CardPanel { Dock = DockStyle.Fill, FillColor = Palette.Surface, BackColor = Palette.Bg, BorderColor = Palette.Border, Radius = 12, Padding = new Padding(1), Margin = Padding.Empty };
        _grid = new BufferedGrid { Dock = DockStyle.Fill };
        GridTheme.Apply(_grid, 40);
        _grid.Resize += (_, _) =>
        {
            if (_grid.Width > 4 && _grid.Height > 4) _grid.Region = GridTheme.RoundedRegion(_grid, 11);
        };
        _grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var value = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value as string;
            e.ToolTipText = value ?? "";
        };
        _emptyLabel = new Label
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Surface,
            ForeColor = Palette.TextMuted,
            Font = UiFont.Body,
            TextAlign = ContentAlignment.MiddleCenter,
            Text = "No rules are loaded.\r\nOpen the rules folder and check the bundled rule files.",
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
            Text = $"{AppPaths.RulesDir}  ·  Edit with any text editor. Blank lines and lines starting with # are ignored.",
            AutoEllipsis = true
        };

        root.Controls.Add(_header, 0, 0);
        root.Controls.Add(_updateBar, 0, 1);
        root.Controls.Add(_toolbar, 0, 2);
        root.Controls.Add(_gridCard, 0, 3);
        root.Controls.Add(_footer, 0, 4);
        Controls.Add(root);

        _rulesUpdates.StateChanged += SyncRulesUpdate;
        SyncRulesUpdate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutHeader();
        LayoutUpdateBar();
        LayoutToolbar();
        if (Visible) RefreshData();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated)
        {
            _rulesUpdates.RefreshVersion();
            RefreshData();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _rulesUpdates.StateChanged -= SyncRulesUpdate;
        base.Dispose(disposing);
    }

    private void LayoutUpdateBar()
    {
        if (_updateBar == null || _rulesCheckButton == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _updateBar.ClientSize.Width;
        int h = _updateBar.ClientSize.Height;
        int y = Math.Max(0, (h - S(30)) / 2);
        int versionW = S(190), autoW = S(190), buttonW = S(196), gap = S(10);
        _rulesVersionLabel.SetBounds(0, y, versionW, S(30));
        _rulesAutoCheck.SetBounds(versionW + gap, y, autoW, S(30));
        _rulesCheckButton.Size = new Size(buttonW, S(36));
        _rulesCheckButton.Location = new Point(Math.Max(0, w - buttonW), Math.Max(0, (h - S(36)) / 2));
        int statusX = versionW + autoW + gap * 2;
        _rulesStatusLabel.SetBounds(statusX, y, Math.Max(20, w - statusX - buttonW - gap), S(30));
    }

    private void SyncRulesUpdate()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(SyncRulesUpdate)); } catch { }
            return;
        }
        _syncingRules = true;
        try
        {
            _rulesVersionLabel.Text = $"Rules database v{_rulesUpdates.CurrentVersion}";
            _rulesStatusLabel.Text = _rulesUpdates.StatusText;
            _rulesStatusLabel.ForeColor = _rulesUpdates.HasError ? Palette.Amber : (_rulesUpdates.UpdateAvailable || _rulesUpdates.IsBusy) ? Palette.Accent : Palette.TextMuted;
            _rulesCheckButton.Enabled = !_rulesUpdates.IsBusy;
            _rulesCheckButton.Text = _rulesUpdates.IsBusy ? "Checking rules…" : "Check for rules updates";
            _rulesAutoCheck.Enabled = !_rulesUpdates.IsBusy;
            _rulesAutoCheck.Checked = _rulesUpdates.AutoUpdateRules;
        }
        finally
        {
            _syncingRules = false;
        }
        LayoutUpdateBar();
    }

    private async void RulesCheckButton_Click(object? sender, EventArgs e)
    {
        if (_rulesUpdates.IsBusy) return;
        await _rulesUpdates.CheckAsync(manual: true);
        if (!_rulesUpdates.HasError && !_rulesUpdates.UpdateAvailable && !_rulesUpdates.RestartInitiated && IsHandleCreated)
        {
            MessageBox.Show(FindForm(),
                $"The rules database is up to date.\n\nYou have rules version {_rulesUpdates.CurrentVersion}.",
                "Rules database update", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void LayoutHeader()
    {
        if (_header == null || _openFolderButton == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _header.ClientSize.Width;
        int openW = S(178), restoreW = S(156), gap = S(8);
        _openFolderButton.Size = new Size(openW, S(42));
        _restoreButton.Size = new Size(restoreW, S(42));
        _openFolderButton.Location = new Point(Math.Max(0, w - openW), S(8));
        _restoreButton.Location = new Point(Math.Max(0, w - openW - gap - restoreW), S(8));
        int textW = Math.Max(100, w - openW - restoreW - gap - S(20));
        _title.SetBounds(0, 0, textW, S(36));
        _subtitle.SetBounds(S(2), S(39), textW, S(24));
    }

    private void LayoutToolbar()
    {
        if (_toolbar == null || _segment == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _toolbar.ClientSize.Width;
        int h = _toolbar.ClientSize.Height;
        int segW = S(390);
        _segment.SetBounds(0, Math.Max(0, (h - S(36)) / 2), segW, S(36));
        _infoLabel.SetBounds(segW + S(14), 0, Math.Max(20, w - segW - S(14)), h);
    }

    public void RefreshData()
    {
        try
        {
            _rules = _services.Scanner.LoadRules();
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Could not load rules: " + ex.Message);
            _rules = new RuleSet();
        }

        string info = $"Rules v{_rulesUpdates.CurrentVersion}  ·  {_rules.PathRules.Count} file rules  ·  {_rules.BrowserRules.Count} browser rules  ·  {_rules.RegistryRules.Count} registry rules  ·  {_rules.LeftoverRules.Count} leftover rules  ·  {_rules.AiKeywords.Count} AI keywords  ·  {_rules.Aliases.Count} aliases";
        if (_rules.Warnings.Count > 0) info += $"  ·  {_rules.Warnings.Count} warning(s): {_rules.Warnings[0]}";
        _infoLabel.Text = info;
        _infoLabel.ForeColor = _rules.Warnings.Count > 0 ? Palette.Amber : Palette.TextMuted;
        RebuildGrid();
    }

    private void RebuildGrid()
    {
        int tab = _segment.SelectedIndex;
        bool registryTab = tab == 2;
        bool browserTab = tab == 1;
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        _grid.Columns.Clear();

        int S(int px) => Palette.S(this, px);
        var cellPad = new Padding(S(4), 0, S(4), 0);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "RULE", Width = S(182), Resizable = DataGridViewTriState.False, DefaultCellStyle = { ForeColor = Palette.Text, SelectionForeColor = Palette.Text, Font = UiFont.SmallBold, Padding = cellPad } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = browserTab ? "BROWSER" : "CATEGORY", Width = S(152), Resizable = DataGridViewTriState.False, DefaultCellStyle = { ForeColor = Palette.TextMuted, SelectionForeColor = Palette.TextMuted, Padding = cellPad } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "TYPE", Width = S(116), Resizable = DataGridViewTriState.False, DefaultCellStyle = { ForeColor = Palette.TextMuted, SelectionForeColor = Palette.TextMuted, Padding = cellPad } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "RISK", Width = S(64), Resizable = DataGridViewTriState.False, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleCenter, Padding = cellPad } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DEFAULT", Width = S(62), Resizable = DataGridViewTriState.False, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleCenter, Padding = cellPad } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = registryTab ? "REGISTRY PATH" : "TARGET", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 46, MinimumWidth = S(130), DefaultCellStyle = { ForeColor = Palette.TextMuted, SelectionForeColor = Palette.TextMuted, Padding = cellPad } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DESCRIPTION", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 54, MinimumWidth = S(140), DefaultCellStyle = { ForeColor = Palette.TextMuted, SelectionForeColor = Palette.TextMuted, Padding = cellPad } });

        void StyleRow(DataGridViewRow row, RiskLevel risk, bool defaultOn)
        {
            row.Height = S(40);
            row.Cells[3].Style.ForeColor = Palette.RiskColor(risk);
            row.Cells[3].Style.SelectionForeColor = Palette.RiskColor(risk);
            row.Cells[3].Style.Font = UiFont.SmallBold;
            row.Cells[4].Style.ForeColor = defaultOn ? Palette.Text : Palette.TextDim;
            row.Cells[4].Style.SelectionForeColor = row.Cells[4].Style.ForeColor;
        }

        if (!registryTab)
        {
            var rules = browserTab ? _rules.BrowserRules : _rules.PathRules;
            foreach (var rule in rules)
            {
                int idx = _grid.Rows.Add(rule.Name, browserTab ? rule.Browser : rule.Category, rule.TypeLabel, rule.RiskLabel, rule.DefaultOn ? "On" : "Off", rule.Target, rule.Description);
                StyleRow(_grid.Rows[idx], rule.Risk, rule.DefaultOn);
            }
        }
        else
        {
            foreach (var rule in _rules.RegistryRules)
            {
                int idx = _grid.Rows.Add(rule.Name, rule.Category, rule.TypeLabel, rule.RiskLabel, rule.DefaultOn ? "On" : "Off", rule.Path, rule.Description);
                StyleRow(_grid.Rows[idx], rule.Risk, rule.DefaultOn);
            }
        }

        _grid.ResumeLayout();
        try { _grid.ClearSelection(); _grid.CurrentCell = null; } catch { }

        bool empty = _grid.Rows.Count == 0;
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

    private void RestoreDefaults()
    {
        using var confirm = new ConfirmDialog(
            "Restore default rules",
            "Replace your rule files with the defaults?",
            "This copies the bundled rule database over the files in your WinSweep rules folder. Any edits you made to those files are replaced.",
            new[]
            {
                "File rules: cleanup-rules.tsv",
                "Browser database: browser-rules.tsv",
                "Registry rules: registry-rules.tsv",
                "Leftover knowledge base: leftover-rules.tsv",
                "Aliases and AI keywords are restored too"
            },
            "Backup and cleanup logs are not touched.",
            "Restore defaults",
            danger: false,
            cancelText: "Cancel");
        if (confirm.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            AppPaths.RestoreDefaultRules(_services.BundledRulesDir);
            RefreshData();
        }
        catch (Exception ex)
        {
            MessageBox.Show(FindForm(), "The default rules could not be restored.\n\n" + ex.Message, "Restore failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
