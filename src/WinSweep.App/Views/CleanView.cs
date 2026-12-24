using WinSweep.App.Controls;
using WinSweep.App.Dialogs;
using WinSweep.App.Theme;
using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Views;

/// <summary>Main clean page: headers, disk selection, hero/scan/results states, and the scan/clean workflows.</summary>
public sealed class CleanView : UserControl
{
    private readonly AppServices _services;
    private readonly TableLayoutPanel _root;
    private readonly Panel _header;
    private readonly Label _title;
    private readonly Label _subtitle;
    private readonly ModernButton _headerScanButton;
    private readonly AdminBanner _adminBanner;
    private readonly Panel _driveBar;
    private readonly Label _driveLabel;
    private readonly FlowLayoutPanel _driveFlow;
    private readonly List<DriveChip> _driveChips = new();
    private readonly Panel _host;
    private readonly HeroPanel _hero;
    private readonly ScanningPanel _scanPanel;
    private ResultsView? _results;
    private readonly CleaningPreferences _cleaningPreferences;
    private readonly ToolTip _driveTips = new();

    private ScanReport? _lastReport;
    private CancellationTokenSource? _scanCts;
    private bool _scanning;
    private bool _cleaning;

    public bool IsCleaning => _cleaning;
    public bool IsScanning => _scanning;

    private ResultsView Results
    {
        get
        {
            if (_results != null) return _results;
            var results = new ResultsView(_services.IsAdmin, _cleaningPreferences) { Dock = DockStyle.Fill, Visible = false, BackColor = Palette.Bg };
            results.CleanRequested += (_, _) => StartClean();
            _host.Controls.Add(results);
            _results = results;
            return results;
        }
    }

    public CleanView(AppServices services)
    {
        _services = services;
        _cleaningPreferences = CleaningSelectionStore.Load();
        BackColor = Palette.Bg;
        DoubleBuffered = true;

        _root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Bg,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(Palette.S(this, 28), Palette.S(this, 18), Palette.S(this, 28), Palette.S(this, 20)),
            Margin = Padding.Empty
        };
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, _services.IsAdmin ? 0 : 48));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Header.
        _header = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = Padding.Empty };
        _title = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.Text, Font = UiFont.H1, Text = "Smart Clean", AutoEllipsis = true };
        _subtitle = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.TextMuted, Font = UiFont.Body, Text = "Find junk across local disks. You choose what to remove.", AutoEllipsis = true };
        _headerScanButton = new ModernButton
        {
            Text = "Scan again",
            Style = ModernButtonStyle.Secondary,
            Icon = IconKind.Scan,
            Width = 166,
            Height = 42,
            BackColor = Palette.Bg,
            CornerRadius = 10,
            Visible = false
        };
        _headerScanButton.Click += (_, _) => StartScan();
        _header.Controls.Add(_title);
        _header.Controls.Add(_subtitle);
        _header.Controls.Add(_headerScanButton);
        _header.Resize += (_, _) => LayoutHeader();

        // Standard-mode notice.
        _adminBanner = new AdminBanner { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Visible = !_services.IsAdmin };
        _adminBanner.RestartRequested += (_, _) => _services.RequestElevation();

        // Disk selector row.
        _driveBar = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = new Padding(0, 0, 0, 10) };
        _driveLabel = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.TextDim, Font = UiFont.TinyBold, Text = "LOCAL DISKS", TextAlign = ContentAlignment.MiddleLeft };
        _driveFlow = new FlowLayoutPanel
        {
            AutoSize = false,
            BackColor = Palette.Bg,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _driveBar.Controls.Add(_driveLabel);
        _driveBar.Controls.Add(_driveFlow);
        _driveBar.Resize += (_, _) => LayoutDriveBar();

        // Content host: hero, progress overlay and results.
        _host = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = Padding.Empty };
        _hero = new HeroPanel { Dock = DockStyle.Fill };
        _scanPanel = new ScanningPanel { Dock = DockStyle.Fill, Visible = false };
        _hero.ScanRequested += (_, _) => StartScan();
        _scanPanel.CancelRequested += (_, _) => CancelScan();
        _host.Controls.Add(_hero);
        _host.Controls.Add(_scanPanel);

        _root.Controls.Add(_header, 0, 0);
        _root.Controls.Add(_adminBanner, 0, 1);
        _root.Controls.Add(_driveBar, 0, 2);
        _root.Controls.Add(_host, 0, 3);
        Controls.Add(_root);

        _driveTips.AutoPopDelay = 8000;
        _driveTips.InitialDelay = 300;
        _driveTips.ShowAlways = true;

        Resize += (_, _) => { LayoutHeader(); LayoutDriveBar(); };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutHeader();
        LayoutDriveBar();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && !_scanning && !_cleaning) RefreshDrives();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _scanCts?.Cancel(); } catch { }
        }
        base.Dispose(disposing);
    }

    private void LayoutHeader()
    {
        if (_header == null || _headerScanButton == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _header.ClientSize.Width;
        int bw = S(166);
        _headerScanButton.Size = new Size(bw, S(42));
        _headerScanButton.Location = new Point(Math.Max(0, w - bw), S(8));
        int textW = Math.Max(100, w - bw - S(16));
        _title.SetBounds(0, 0, textW, S(36));
        _subtitle.SetBounds(S(2), S(39), textW, S(24));
    }

    private void LayoutDriveBar()
    {
        if (_driveBar == null || _driveFlow == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _driveBar.ClientSize.Width;
        int h = _driveBar.ClientSize.Height;
        int labelW = S(84);
        _driveLabel.SetBounds(0, 0, S(78), h);
        int flowW = Math.Max(80, w - labelW);
        int chipH = S(46);
        _driveFlow.SetBounds(labelW, Math.Max(0, (h - chipH) / 2), flowW, chipH);
        int count = _driveChips.Count;
        if (count == 0) return;
        int gap = S(8);
        int chipW = Math.Min(S(176), Math.Max(S(112), (flowW - gap * (count - 1)) / count));
        foreach (var chip in _driveChips)
        {
            chip.Size = new Size(chipW, chipH);
            chip.Margin = new Padding(0, 0, gap, 0);
        }
    }

    public void RefreshDrives()
    {
        var drives = DriveUtil.GetFixedDrives();

        _driveFlow.SuspendLayout();
        foreach (var chip in _driveChips)
        {
            _driveFlow.Controls.Remove(chip);
            chip.Dispose();
        }
        _driveChips.Clear();
        _driveTips.RemoveAll();

        foreach (var drive in drives)
        {
            // New disks start checked. A disk the user unchecked stays unchecked after a restart.
            bool isChecked = CleaningSelectionStore.GetDriveChecked(_cleaningPreferences, drive.RootPath, defaultChecked: true);
            var chip = new DriveChip
            {
                Drive = drive,
                Checked = isChecked,
                BackColor = Palette.Bg,
                Margin = new Padding(0, 0, Palette.S(this, 8), 0),
                Enabled = !_scanning && !_cleaning
            };
            chip.CheckedChanged += DriveChip_CheckedChanged;
            _driveTips.SetToolTip(chip, $"{drive.RootPath} — {drive.Label}\n{ByteFormatter.Format(drive.FreeBytes)} free of {ByteFormatter.Format(drive.TotalBytes)}");
            _driveFlow.Controls.Add(chip);
            _driveChips.Add(chip);
        }

        _driveFlow.ResumeLayout();
        LayoutDriveBar();
    }

    private void DriveChip_CheckedChanged(object? sender, EventArgs e)
    {
        if (_scanning || _cleaning) return;
        CleaningSelectionStore.SetDrives(_cleaningPreferences, _driveChips.Select(c => (c.Drive.RootPath, c.Checked)));
        SaveCleaningPreferences();
    }

    private void SaveCleaningPreferences()
    {
        try { CleaningSelectionStore.Save(_cleaningPreferences); }
        catch (Exception ex) { AppPaths.WriteLog("Could not save cleaning preferences: " + ex.Message); }
    }

    private void ShowState(Control panel)
    {
        _hero.Visible = ReferenceEquals(panel, _hero);
        _scanPanel.Visible = ReferenceEquals(panel, _scanPanel);
        if (_results != null) _results.Visible = ReferenceEquals(panel, _results);
        UpdateHeaderScan();
    }

    private void RestorePreviousState()
    {
        ShowState(_lastReport != null ? Results : (Control)_hero);
    }

    private void UpdateHeaderScan()
    {
        _headerScanButton.Visible = !_scanning && !_cleaning && _results != null && _results.Visible;
        _headerScanButton.Enabled = !_scanning && !_cleaning;
    }

    private void SetBusy(bool busy)
    {
        foreach (var chip in _driveChips) chip.Enabled = !busy;
        _results?.SetBusy(busy);
        _headerScanButton.Enabled = !busy;
        UpdateHeaderScan();
    }

    private async void StartScan()
    {
        if (_scanning || _cleaning) return;
        // Refresh first so a drive connected after startup is listed and checked. Known drives keep their state.
        RefreshDrives();
        var drives = _driveChips.Where(c => c.Checked).Select(c => c.Drive.RootPath).ToList();
        if (drives.Count == 0)
        {
            MessageBox.Show(FindForm(), "Select at least one local disk below, then scan again.", "No disk selected", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _scanning = true;
        var cts = new CancellationTokenSource();
        _scanCts = cts;
        SetBusy(true);
        _scanPanel.Configure(
            "Scanning your PC",
            "Checking selected disks…",
            0,
            "Files in use are skipped. Nothing is removed during a scan.",
            canCancel: true,
            accent: Palette.Accent,
            icon: IconKind.Scan,
            cancelText: "Cancel scan");
        ShowState(_scanPanel);

        var progress = new Progress<ScanProgress>(p =>
        {
            if (_scanning) _scanPanel.UpdateProgress(p.Detail, p.Fraction);
        });

        try
        {
            var report = await Task.Run(() => _services.Scanner.Scan(drives, progress, cts.Token));
            if (cts.IsCancellationRequested)
            {
                _scanning = false;
                RestorePreviousState();
                return;
            }
            _lastReport = report;
            Results.SetReport(report);
            _scanning = false;
            ShowState(Results);
            MemoryTrim.ScheduleAfterIdle();
        }
        catch (OperationCanceledException)
        {
            _scanning = false;
            RestorePreviousState();
        }
        catch (Exception ex)
        {
            _scanning = false;
            AppPaths.WriteLog("Scan failed: " + ex);
            MessageBox.Show(FindForm(), "WinSweep could not finish the scan.\n\n" + ex.Message, "Scan failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            RestorePreviousState();
        }
        finally
        {
            _scanning = false;
            if (ReferenceEquals(_scanCts, cts)) _scanCts = null;
            cts.Dispose();
            SetBusy(false);
        }
    }

    private void CancelScan()
    {
        if (!_scanning) return;
        try { _scanCts?.Cancel(); } catch { }
        _scanPanel.SetCancelling();
    }

    private async void StartClean()
    {
        if (_scanning || _cleaning || _lastReport == null) return;
        var selected = _lastReport.Items.Where(i => i.Selected).ToList();
        if (selected.Count == 0) return;

        // System items need elevation. Ask before running so nothing fails halfway through.
        if (!_services.IsAdmin && selected.Any(i => i.NeedsAdmin))
        {
            int adminCount = selected.Count(i => i.NeedsAdmin);
            using var ask = new ConfirmDialog(
                "Administrator rights needed",
                "Restart WinSweep as administrator?",
                $"{adminCount} selected {(adminCount == 1 ? "item needs" : "items need")} administrator rights. Windows temp and update files, driver packages and all-user registry keys cannot be cleaned in standard mode.",
                new[]
                {
                    "Nothing is removed in standard mode.",
                    "Windows asks for permission (UAC) when WinSweep restarts.",
                    "After the restart, scan again and select what you want to clean."
                },
                "Recommended selects only user-level items that clean without a restart. To clean system items, restart as administrator.",
                "Restart as administrator",
                danger: false,
                cancelText: "Not now");
            if (ask.ShowDialog(FindForm()) == DialogResult.OK)
                _services.RequestElevation();
            return;
        }

        long bytes = selected.Sum(i => i.Bytes);
        int registryItems = selected.Count(i => i.Kind is ItemKind.RegistryKey or ItemKind.RegistryValues);
        long registryEntries = selected.Where(i => i.Kind is ItemKind.RegistryKey or ItemKind.RegistryValues)
            .Sum(i => i.Kind == ItemKind.RegistryKey ? 1 : Math.Max(i.EntryCount, i.ValueNames?.Count ?? 0));
        int drivers = selected.Count(i => i.Kind == ItemKind.DriverPackage);
        int dism = selected.Count(i => i.Kind == ItemKind.Dism);

        var details = new List<string>
        {
            $"{selected.Count} selected {(selected.Count == 1 ? "item" : "items")}"
        };
        if (bytes > 0) details.Add($"{ByteFormatter.Format(bytes)} of files in caches, temporary files, logs and old installers");
        if (registryItems > 0) details.Add($"{registryEntries:N0} registry {(registryEntries == 1 ? "entry" : "entries")} — exported to a .reg backup before removal");
        if (drivers > 0) details.Add($"{drivers} old driver {(drivers == 1 ? "package" : "packages")} — packages in use are skipped, nothing is forced");
        if (dism > 0) details.Add("Windows component cleanup (DISM) — can take several minutes");
        details.Add("File deletion is permanent and does not use the Recycle Bin");

        string note = dism > 0 ? "DISM can take several minutes. Keep WinSweep open while it runs." : "";
        using var confirm = new ConfirmDialog(
            "Confirm cleanup",
            $"Clean {selected.Count} selected {(selected.Count == 1 ? "item" : "items")}?",
            "Review the selection before cleaning. Registry keys are backed up first. Files are removed permanently and cannot be restored from the Recycle Bin.",
            details.ToArray(),
            note,
            "Clean now",
            danger: true);
        if (confirm.ShowDialog(FindForm()) != DialogResult.OK) return;

        _cleaning = true;
        SetBusy(true);
        _scanPanel.Configure(
            "Cleaning your PC",
            "Starting cleanup…",
            0,
            "Registry keys are backed up before any registry change.",
            canCancel: false,
            accent: Palette.Accent,
            icon: IconKind.Trash);
        ShowState(_scanPanel);

        var progress = new Progress<CleanProgress>(p =>
        {
            if (_cleaning)
            {
                double fraction = (p.ItemsDone + p.ItemPercent / 100.0) / Math.Max(1, p.ItemsTotal);
                _scanPanel.UpdateProgress(p.Detail, fraction);
            }
        });

        CleanResult result;
        try
        {
            result = await Task.Run(() => _services.Cleaner.Clean(selected, progress, CancellationToken.None, _services.IsAdmin));
        }
        catch (Exception ex)
        {
            _cleaning = false;
            AppPaths.WriteLog("Cleanup failed: " + ex);
            MessageBox.Show(FindForm(), "WinSweep could not finish the cleanup.\n\n" + ex.Message, "Cleanup failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            RestorePreviousState();
            SetBusy(false);
            return;
        }

        _lastReport = Results.ApplyCleanResult(result);
        _cleaning = false;
        ShowState(Results);
        SetBusy(false);
        RefreshDrives();
        MemoryTrim.ScheduleAfterIdle();

        using var summary = new ResultDialog(result, path => ShellActions.ShowInExplorer(path ?? _services.BackupsDir));
        summary.ShowDialog(FindForm());
    }
}
