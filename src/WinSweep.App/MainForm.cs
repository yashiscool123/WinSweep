using System.Drawing.Drawing2D;
using WinSweep.App.Controls;
using WinSweep.App.Theme;
using WinSweep.App.Views;
using WinSweep.Core.Cleaning;
using WinSweep.Core.Scanning;
using WinSweep.Core.Updates;
using WinSweep.Core.Utilities;

namespace WinSweep.App;

public sealed class MainForm : Form
{
    private readonly AppServices _services;
    private readonly Panel _sidebar;
    private readonly Panel _host;
    private readonly NavButton _navClean, _navBackups, _navRules, _navAbout;
    private readonly CleanView _cleanView;
    private readonly UpdateCoordinator _updates;
    private AboutView? _aboutView;
    private BackupsView? _backupsView;
    private RulesView? _rulesView;
    private bool _autoUpdateExit;

    public MainForm()
    {
        _services = new AppServices
        {
            BundledRulesDir = Path.Combine(AppContext.BaseDirectory, "rules"),
            RulesDir = AppPaths.RulesDir,
            BackupsDir = AppPaths.BackupsDir,
            DataDir = AppPaths.DataDir,
            Scanner = new ScanEngine(AppPaths.RulesDir),
            Cleaner = new CleanEngine(AppPaths.BackupsDir),
            IsAdmin = PathUtil.IsAdmin(),
            RequestElevation = RequestElevation
        };

        Text = $"{AppPaths.DisplayName} v{AppPaths.VersionLabel}";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        ClientSize = new Size(1280, 840);
        MinimumSize = new Size(1080, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Palette.Bg;
        ForeColor = Palette.Text;
        Font = UiFont.Body;
        DoubleBuffered = true;
        KeyPreview = true;
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                var icon = Icon.ExtractAssociatedIcon(exe);
                if (icon != null) Icon = icon;
            }
        }
        catch
        {
            // The default icon is used if extraction fails.
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Bg,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 224));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _sidebar = new SidebarPanel { Dock = DockStyle.Fill, BackColor = Palette.Sidebar, Margin = Padding.Empty };
        var brand = new BrandBlock { Dock = DockStyle.Top, Height = 96, BackColor = Palette.Sidebar };
        var toolsLabel = new Label
        {
            Text = "TOOLS",
            AutoSize = false,
            BackColor = Palette.Sidebar,
            ForeColor = Palette.TextDim,
            Font = UiFont.TinyBold,
            Location = new Point(26, 104),
            Size = new Size(160, 18),
            TextAlign = ContentAlignment.MiddleLeft
        };
        _navClean = MakeNav("Smart Clean", IconKind.Sparkle, 128);
        _navBackups = MakeNav("Backups & logs", IconKind.Clock, 178);
        _navRules = MakeNav("Rule database", IconKind.Sliders, 228);
        _navAbout = MakeNav("About", IconKind.Shield, 278);
        _navClean.Click += (_, _) => SwitchView(0);
        _navBackups.Click += (_, _) => SwitchView(1);
        _navRules.Click += (_, _) => SwitchView(2);
        _navAbout.Click += (_, _) => SwitchView(3);
        var footer = new SidebarFooter { Dock = DockStyle.Bottom, Height = 126, BackColor = Palette.Sidebar, IsAdmin = _services.IsAdmin };
        _sidebar.Controls.Add(brand);
        _sidebar.Controls.Add(toolsLabel);
        _sidebar.Controls.Add(_navClean);
        _sidebar.Controls.Add(_navBackups);
        _sidebar.Controls.Add(_navRules);
        _sidebar.Controls.Add(_navAbout);
        _sidebar.Controls.Add(footer);
        toolsLabel.BringToFront();
        _navClean.BringToFront();
        _navBackups.BringToFront();
        _navRules.BringToFront();
        _navAbout.BringToFront();

        _host = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = Padding.Empty };
        _cleanView = new CleanView(_services) { Dock = DockStyle.Fill };
        _updates = new UpdateCoordinator(ExitForUpdate, CanAutoUpdateNow);
        _host.Controls.Add(_cleanView);

        root.Controls.Add(_sidebar, 0, 0);
        root.Controls.Add(_host, 1, 0);
        Controls.Add(root);

        SwitchView(0);
    }

    private NavButton MakeNav(string text, IconKind icon, int y)
    {
        return new NavButton
        {
            Text = text,
            Icon = icon,
            BackColor = Palette.Sidebar,
            Location = new Point(12, y),
            Size = new Size(200, 44),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
    }

    public void SwitchView(int index)
    {
        bool created = false;
        if (index == 1 && _backupsView == null)
        {
            _backupsView = new BackupsView(_services) { Dock = DockStyle.Fill, Visible = false };
            _host.Controls.Add(_backupsView);
            created = true;
        }
        else if (index == 2 && _rulesView == null)
        {
            _rulesView = new RulesView(_services) { Dock = DockStyle.Fill, Visible = false };
            _host.Controls.Add(_rulesView);
            created = true;
        }
        else if (index == 3 && _aboutView == null)
        {
            _aboutView = new AboutView(_updates) { Dock = DockStyle.Fill, Visible = false };
            _host.Controls.Add(_aboutView);
            created = true;
        }

        _cleanView.Visible = index == 0;
        if (_backupsView != null) _backupsView.Visible = index == 1;
        if (_rulesView != null) _rulesView.Visible = index == 2;
        if (_aboutView != null) _aboutView.Visible = index == 3;
        _navClean.Active = index == 0;
        _navBackups.Active = index == 1;
        _navRules.Active = index == 2;
        _navAbout.Active = index == 3;
        if (created) MemoryTrim.ScheduleAfterIdle();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.UseDarkTitleBar(this);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        NativeMethods.UseDarkTitleBar(this);
        _cleanView.RefreshDrives();
        BeginInvoke(MemoryTrim.ScheduleAfterIdle);
        BeginInvoke(new Action(CheckUpdatesOnStartup));
    }

    private async void CheckUpdatesOnStartup()
    {
        try
        {
            var removed = UpdateService.CleanupDownloadedInstallers();
            if (removed > 0)
                AppPaths.WriteLog($"Removed {removed} downloaded update file(s) after restart.");
            await _updates.CheckAsync(manual: false);
            if (!_updates.UpdateAvailable || _updates.InstallInitiated) return;
            var version = _updates.Latest?.Version ?? "new";
            if (_updates.AutoUpdate && _updates.CanInstallAutomatically && CanAutoUpdateNow())
            {
                await _updates.InstallLatestAsync();
                return;
            }
            if (_updates.Settings.LastNotifiedVersion == version) return;
            _updates.MarkNotified(version);
            var answer = MessageBox.Show(this,
                $"WinSweep {version} is available. You have v{AppPaths.VersionLabel}.\n\nOpen the update page?",
                AppPaths.DisplayName + " update", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
            if (answer == DialogResult.Yes)
                ShellActions.OpenUrl(AppPaths.WebsiteUrl);
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Startup update check failed: " + ex);
        }
    }

    private bool CanAutoUpdateNow() => !_autoUpdateExit && !_cleanView.IsCleaning && !_cleanView.IsScanning;

    private void ExitForUpdate()
    {
        _autoUpdateExit = true;
        Application.Exit();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_cleanView.IsCleaning && !_autoUpdateExit)
        {
            e.Cancel = true;
            MessageBox.Show(this, "A cleanup is in progress. Wait for it to finish before closing WinSweep.", "Cleanup in progress", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        base.OnFormClosing(e);
    }

    private void RequestElevation()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" };
            if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var dll = Path.Combine(AppContext.BaseDirectory, "WinSweep.dll");
                if (File.Exists(dll)) psi.Arguments = $"\"{dll}\"";
            }
            System.Diagnostics.Process.Start(psi);
            Application.Exit();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // The user declined the UAC prompt (ERROR_CANCELLED).
        }
        catch (Exception ex)
        {
            AppPaths.WriteLog("Elevation restart failed: " + ex);
            MessageBox.Show(this, "WinSweep could not restart as administrator.\n\n" + ex.Message, AppPaths.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private sealed class SidebarPanel : Panel
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(Palette.Border, 1f);
            e.Graphics.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
    }

    private sealed class BrandBlock : Control
    {
        private static readonly Font BrandFont = new(UiFont.Family, 14f, FontStyle.Bold);

        public BrandBlock()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Palette.Prepare(g);
            if (Width < 40 || Height < 40) return;
            int S(int px) => Palette.S(this, px);

            var logo = new RectangleF(S(20), S(24), S(40), S(40));
            using (var path = Palette.RoundRect(logo, S(12)))
            using (var brush = new LinearGradientBrush(logo, Palette.Accent, Palette.Blue, 45f))
                g.FillPath(brush, path);
            AppIcons.Draw(g, IconKind.Sparkle, RectangleF.Inflate(logo, -S(11), -S(11)), Color.White, 2f);

            var titleRect = new Rectangle(S(72), S(20), Math.Max(20, Width - S(78)), S(28));
            TextRenderer.DrawText(g, "WinSweep", BrandFont, titleRect, Palette.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            var subRect = new Rectangle(S(73), S(47), Math.Max(20, Width - S(80)), S(16));
            TextRenderer.DrawText(g, "AI CLEANER FOR WINDOWS", UiFont.TinyBold, subRect, Palette.TextDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    private sealed class SidebarFooter : Control
    {
        public bool IsAdmin { get; set; }

        public SidebarFooter()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Palette.Prepare(g);
            if (Width < 60 || Height < 40) return;
            int S(int px) => Palette.S(this, px);

            using (var line = new Pen(Palette.Border, 1f))
                g.DrawLine(line, S(20), 0, Width - S(20), 0);

            var dotColor = IsAdmin ? Palette.Green : Palette.Amber;
            float dot = S(8);
            using (var glow = new SolidBrush(Palette.WithAlpha(dotColor, 46)))
                g.FillEllipse(glow, S(20) - dot, S(24) - dot, dot * 3, dot * 3);
            using (var db = new SolidBrush(dotColor))
                g.FillEllipse(db, S(24), S(20), dot, dot);

            TextRenderer.DrawText(g, IsAdmin ? "Administrator" : "Standard mode", UiFont.BodyBold, new Rectangle(S(40), S(13), Width - S(48), S(22)), Palette.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, IsAdmin ? "Full cleanup available" : "Restart to clean system items", UiFont.Small, new Rectangle(S(24), S(36), Width - S(32), S(20)), Palette.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "Local cleanup · No telemetry", UiFont.Small, new Rectangle(S(24), S(66), Width - S(32), S(20)), Palette.TextDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, $"WinSweep v{AppPaths.VersionLabel}", UiFont.SmallBold, new Rectangle(S(24), S(88), Width - S(32), S(20)), Palette.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }
}
