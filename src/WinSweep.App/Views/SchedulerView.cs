using WinSweep.App.Controls;
using WinSweep.App.Dialogs;
using WinSweep.App.Theme;
using WinSweep.Core.Scheduling;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Views;

/// <summary>Scheduler page: opt-in idle or interval cleanup, tray background mode and the Windows service option.</summary>
public sealed class SchedulerView : UserControl
{
    private readonly SchedulerCoordinator _scheduler;
    private readonly Panel _header;
    private readonly Label _title, _subtitle;
    private readonly FlowLayoutPanel _flow;
    private readonly InfoCard _scheduleCard, _backgroundCard, _infoCard;

    private readonly CheckBox _enableCheck, _batteryCheck, _trayCheck, _startupCheck, _serviceCheck;
    private readonly Label _triggerLabel, _intervalLabel, _idleLabel, _serviceStatus, _runStatus, _lastRunLabel, _infoText;
    private readonly SegmentControl _trigger;
    private readonly NumericUpDown _interval, _idle;
    private readonly ModernButton _runNowButton;
    private bool _syncing;
    private string? _serviceAction;

    public SchedulerView(AppServices services)
    {
        _scheduler = services.Scheduler;
        BackColor = Palette.Bg;
        DoubleBuffered = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Bg,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(Palette.S(this, 28), Palette.S(this, 18), Palette.S(this, 28), Palette.S(this, 20)),
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Header.
        _header = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Bg, Margin = Padding.Empty };
        _title = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.Text, Font = UiFont.H1, Text = "Scheduler", AutoEllipsis = true, UseMnemonic = false };
        _subtitle = new Label
        {
            AutoSize = false,
            BackColor = Palette.Bg,
            ForeColor = Palette.TextMuted,
            Font = UiFont.Body,
            Text = "Clean the pre-marked items in the background when the PC is idle or on a schedule. Off by default.",
            AutoEllipsis = true,
            UseMnemonic = false
        };
        _header.Controls.Add(_title);
        _header.Controls.Add(_subtitle);
        _header.Resize += (_, _) => LayoutHeader();

        // Scrollable cards.
        _flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Palette.Bg,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Margin = Padding.Empty,
            Padding = new Padding(0, 0, Palette.S(this, 8), 0)
        };

        // Schedule card.
        _scheduleCard = new InfoCard
        {
            AccessibleName = "Schedule",
            AccessibleDescription = "Turn scheduled cleanup on and choose when it runs."
        };
        _enableCheck = MakeCheck("Enable scheduled cleanup");
        _enableCheck.AccessibleName = "Enable scheduled cleanup";
        _enableCheck.CheckedChanged += EnableCheck_CheckedChanged;
        _triggerLabel = MakeLabel("Trigger", UiFont.Small, Palette.TextMuted);
        _trigger = new SegmentControl
        {
            BackColor = Palette.Surface,
            Items = new[] { "When idle", "On a schedule", "Either" },
            AccessibleName = "Scheduler trigger"
        };
        _trigger.SelectedIndexChanged += Trigger_SelectedIndexChanged;
        _intervalLabel = MakeLabel("Repeat every (minutes)", UiFont.Body, Palette.Text);
        _idleLabel = MakeLabel("Idle for (minutes)", UiFont.Body, Palette.Text);
        _interval = MakeNumber(SchedulerSettings.MinIntervalMinutes, SchedulerSettings.MaxIntervalMinutes, 60, 15, "Repeat every (minutes)");
        _idle = MakeNumber(SchedulerSettings.MinIdleMinutes, SchedulerSettings.MaxIdleMinutes, 15, 5, "Idle for (minutes)");
        _interval.ValueChanged += Interval_ValueChanged;
        _idle.ValueChanged += Idle_ValueChanged;
        _batteryCheck = MakeCheck("Run on battery power");
        _batteryCheck.AccessibleName = "Run on battery power";
        _batteryCheck.CheckedChanged += (_, _) => { if (!_syncing) _scheduler.Update(s => s.RunOnBattery = _batteryCheck.Checked); };
        _scheduleCard.Controls.AddRange(new Control[]
        {
            _enableCheck, _triggerLabel, _trigger, _intervalLabel, _interval, _idleLabel, _idle, _batteryCheck
        });
        _scheduleCard.Painter = PaintScheduleCard;
        _scheduleCard.Resize += (_, _) => LayoutScheduleCard();

        // Background and service card.
        _backgroundCard = new InfoCard
        {
            AccessibleName = "Background and Windows service",
            AccessibleDescription = "Tray icon options, sign-in start and the Windows service option."
        };
        _trayCheck = MakeCheck("Keep WinSweep in the tray when I close the window");
        _trayCheck.AccessibleName = "Keep WinSweep in the tray when I close the window";
        _trayCheck.CheckedChanged += (_, _) => { if (!_syncing) _scheduler.Update(s => s.RunInBackground = _trayCheck.Checked); };
        _startupCheck = MakeCheck("Start WinSweep in the tray when I sign in");
        _startupCheck.AccessibleName = "Start WinSweep in the tray when I sign in";
        _startupCheck.CheckedChanged += (_, _) => { if (!_syncing) _scheduler.Update(s => s.StartWithWindows = _startupCheck.Checked); };
        _serviceCheck = MakeCheck("Use the Windows service (needs administrator rights)");
        _serviceCheck.AccessibleName = "Use the Windows service";
        _serviceCheck.AccessibleDescription = "Install the WinSweepScheduler service. It cleans file and folder items while WinSweep is closed.";
        _serviceCheck.Click += ServiceCheck_Click;
        _serviceStatus = MakeLabel("", UiFont.Small, Palette.TextMuted);
        _serviceStatus.AccessibleName = "Windows service status";
        _runNowButton = new ModernButton
        {
            Text = "Run clean now",
            Style = ModernButtonStyle.Secondary,
            Icon = IconKind.Sparkle,
            Width = 150,
            Height = 36,
            BackColor = Palette.Surface,
            CornerRadius = 9,
            Font = UiFont.SmallBold,
            UseMnemonic = false,
            AccessibleName = "Run clean now"
        };
        _runNowButton.Click += RunNowButton_Click;
        _runStatus = MakeLabel("", UiFont.Small, Palette.TextMuted);
        _lastRunLabel = MakeLabel("", UiFont.Small, Palette.Text);
        _lastRunLabel.AccessibleName = "Last scheduler run";
        _backgroundCard.Controls.AddRange(new Control[]
        {
            _trayCheck, _startupCheck, _serviceCheck, _serviceStatus, _runNowButton, _runStatus, _lastRunLabel
        });
        _backgroundCard.Painter = PaintBackgroundCard;
        _backgroundCard.Resize += (_, _) => LayoutBackgroundCard();

        // What gets cleaned card.
        _infoCard = new InfoCard
        {
            AccessibleName = "What the scheduler cleans",
            AccessibleDescription = "A scheduled run cleans only the pre-marked Safe entries that are on by default."
        };
        _infoText = MakeLabel(
            "Each run scans local disks, then cleans only the pre-marked entries: Safe rules that are on by default, such as caches, temp files and old logs. " +
            "Sign-in, license and key entries, history, app leftovers, old drivers, installers and other off-by-default items are never cleaned. " +
            "Registry entries are backed up to a .reg file first. In standard mode, items that need administrator rights are skipped. " +
            "The Windows service runs when WinSweep is closed. It cleans file and folder items only and uses the repeat interval, because a service cannot see idle time.",
            UiFont.Small, Palette.TextMuted);
        _infoText.AccessibleName = "What the scheduler cleans";
        _infoCard.Controls.Add(_infoText);
        _infoCard.Painter = PaintInfoCard;
        _infoCard.Resize += (_, _) => LayoutInfoCard();

        _flow.Controls.Add(_scheduleCard);
        _flow.Controls.Add(_backgroundCard);
        _flow.Controls.Add(_infoCard);
        _flow.Resize += (_, _) => LayoutCards();

        root.Controls.Add(_header, 0, 0);
        root.Controls.Add(_flow, 0, 1);
        Controls.Add(root);

        _scheduler.StateChanged += SyncFromCoordinator;
        SyncFromCoordinator();
    }

    private static CheckBox MakeCheck(string text) => new()
    {
        Text = text,
        AutoSize = false,
        BackColor = Palette.Surface,
        ForeColor = Palette.Text,
        Font = UiFont.Body,
        FlatStyle = FlatStyle.Standard,
        UseMnemonic = false
    };

    private static Label MakeLabel(string text, Font font, Color color) => new()
    {
        Text = text,
        AutoSize = false,
        BackColor = Palette.Surface,
        ForeColor = color,
        Font = font,
        UseMnemonic = false
    };

    private static NumericUpDown MakeNumber(int min, int max, int value, int increment, string accessibleName) => new()
    {
        Minimum = min,
        Maximum = max,
        Value = Math.Clamp(value, min, max),
        Increment = increment,
        BackColor = Palette.Surface,
        ForeColor = Palette.Text,
        BorderStyle = BorderStyle.FixedSingle,
        Font = UiFont.Body,
        TextAlign = HorizontalAlignment.Left,
        AccessibleName = accessibleName
    };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutHeader();
        LayoutCards();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated)
        {
            _scheduler.RefreshServiceStatus();
            SyncFromCoordinator();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _scheduler.StateChanged -= SyncFromCoordinator;
        base.Dispose(disposing);
    }

    private void LayoutHeader()
    {
        if (_header == null || _title == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _header.ClientSize.Width;
        _title.SetBounds(0, 0, Math.Max(100, w), S(36));
        _subtitle.SetBounds(S(2), S(39), Math.Max(100, w), S(24));
    }

    private void LayoutCards()
    {
        if (_flow == null) return;
        int S(int px) => Palette.S(this, px);
        int width = Math.Max(S(560), _flow.ClientSize.Width - S(14));
        var margin = new Padding(0, 0, 0, S(12));
        _scheduleCard.Size = new Size(width, S(292));
        _backgroundCard.Size = new Size(width, S(320));
        _infoCard.Size = new Size(width, S(212));
        _scheduleCard.Margin = margin;
        _backgroundCard.Margin = margin;
        _infoCard.Margin = margin;
        LayoutScheduleCard();
        LayoutBackgroundCard();
        LayoutInfoCard();
    }

    private void LayoutScheduleCard()
    {
        if (_scheduleCard == null || _enableCheck == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _scheduleCard.ClientSize.Width;
        if (w < S(200)) return;
        int pad = S(26);
        int inner = Math.Max(S(120), w - pad * 2);
        _enableCheck.SetBounds(pad, S(74), inner, S(24));
        _triggerLabel.SetBounds(pad, S(102), inner, S(18));
        _trigger.SetBounds(pad, S(124), Math.Min(inner, S(420)), S(36));
        int boxX = pad + S(224);
        _intervalLabel.SetBounds(pad, S(174), S(214), S(28));
        _interval.SetBounds(boxX, S(174), S(96), S(28));
        _idleLabel.SetBounds(pad, S(208), S(214), S(28));
        _idle.SetBounds(boxX, S(208), S(96), S(28));
        _batteryCheck.SetBounds(pad, S(246), inner, S(24));
    }

    private void LayoutBackgroundCard()
    {
        if (_backgroundCard == null || _trayCheck == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _backgroundCard.ClientSize.Width;
        if (w < S(200)) return;
        int pad = S(26);
        int inner = Math.Max(S(120), w - pad * 2);
        _trayCheck.SetBounds(pad, S(74), inner, S(24));
        _startupCheck.SetBounds(pad, S(104), inner, S(24));
        _serviceCheck.SetBounds(pad, S(134), inner, S(24));
        _serviceStatus.SetBounds(pad + S(2), S(164), inner - S(4), S(36));
        _runNowButton.SetBounds(pad, S(212), S(150), S(36));
        _runStatus.SetBounds(pad + S(162), S(212), Math.Max(S(80), inner - S(162)), S(36));
        _lastRunLabel.SetBounds(pad + S(2), S(260), inner - S(4), S(44));
    }

    private void LayoutInfoCard()
    {
        if (_infoCard == null || _infoText == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _infoCard.ClientSize.Width;
        if (w < S(200)) return;
        int pad = S(26);
        _infoText.SetBounds(pad, S(52), Math.Max(S(120), w - pad * 2), S(148));
    }

    private static void DrawText(Graphics g, string text, Font font, Color color, int x, int y, int w, int h,
        TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix)
    {
        if (w <= 0 || h <= 0) return;
        TextRenderer.DrawText(g, text, font, new Rectangle(x, y, w, h), color, flags);
    }

    private void PaintScheduleCard(Graphics g, Func<int, int> S)
    {
        DrawText(g, "Schedule", UiFont.H3, Palette.Text, S(26), S(18), Width - S(52), S(24),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        DrawText(g, "The first scheduled run starts one interval after you turn the scheduler on.", UiFont.Small, Palette.TextMuted, S(26), S(46), Width - S(52), S(20),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void PaintBackgroundCard(Graphics g, Func<int, int> S)
    {
        DrawText(g, "Background & Windows service", UiFont.H3, Palette.Text, S(26), S(18), Width - S(52), S(24),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        DrawText(g, "The tray keeps the scheduler active while WinSweep is closed.", UiFont.Small, Palette.TextMuted, S(26), S(46), Width - S(52), S(20),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void PaintInfoCard(Graphics g, Func<int, int> S)
    {
        DrawText(g, "What the scheduler cleans", UiFont.H3, Palette.Text, S(26), S(18), Width - S(52), S(24),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    private void EnableCheck_CheckedChanged(object? sender, EventArgs e)
    {
        if (_syncing) return;
        bool on = _enableCheck.Checked;
        _scheduler.Update(s =>
        {
            if (on && !s.Enabled)
            {
                s.Enabled = true;
                if (!s.RunInBackground) s.RunInBackground = true;
            }
            else if (!on)
            {
                s.Enabled = false;
            }
        });
    }

    private void Trigger_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_syncing) return;
        var trigger = (SchedulerTrigger)Math.Clamp(_trigger.SelectedIndex, 0, 2);
        if (trigger == _scheduler.Settings.Trigger) return;
        _scheduler.Update(s => s.Trigger = trigger);
    }

    private void Interval_ValueChanged(object? sender, EventArgs e)
    {
        if (_syncing) return;
        int value = (int)_interval.Value;
        if (value == _scheduler.Settings.IntervalMinutes) return;
        _scheduler.Update(s => s.IntervalMinutes = value);
    }

    private void Idle_ValueChanged(object? sender, EventArgs e)
    {
        if (_syncing) return;
        int value = (int)_idle.Value;
        if (value == _scheduler.Settings.IdleMinutes) return;
        _scheduler.Update(s => s.IdleMinutes = value);
    }

    private async void RunNowButton_Click(object? sender, EventArgs e)
    {
        if (_scheduler.IsRunning || _scheduler.IsServiceBusy) return;
        await _scheduler.RunNowAsync();
        SyncFromCoordinator();
    }

    private async void ServiceCheck_Click(object? sender, EventArgs e)
    {
        if (_syncing || _scheduler.IsServiceBusy) return;
        bool want = _serviceCheck.Checked;
        _serviceCheck.Checked = !want; // Reverted until the action succeeds.

        if (want)
        {
            using var confirm = new ConfirmDialog(
                "Install Windows service",
                "Install the WinSweep Scheduler service?",
                "The service runs scheduled cleanup for your account while WinSweep is closed. It needs administrator rights and starts with Windows. It cleans file and folder items only and uses the repeat interval, because a service cannot see idle time.",
                new[]
                {
                    "Windows asks for permission (UAC) to install the service.",
                    "The service runs as LocalSystem and reads the scheduler settings for your account.",
                    "The scheduler must be on for the service to clean.",
                    "The tray app does not run its own timer while the service is running.",
                    "You can remove the service from this page at any time."
                },
                "",
                "Install service",
                danger: false,
                cancelText: "Cancel");
            if (confirm.ShowDialog(FindForm()) != DialogResult.OK) { SyncFromCoordinator(); return; }
            _serviceAction = "install";
            SyncFromCoordinator();
            var (ok, message) = await _scheduler.InstallServiceAsync();
            _serviceAction = null;
            SyncFromCoordinator();
            if (!ok)
                MessageBox.Show(FindForm(), message, "Windows service", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else
        {
            using var confirm = new ConfirmDialog(
                "Remove Windows service",
                "Remove the WinSweep Scheduler service?",
                "The service stops and is removed from Windows. WinSweep in the tray keeps working with the same scheduler settings.",
                new[]
                {
                    "Windows asks for permission (UAC) to remove the service.",
                    "Scheduled cleanup still runs while WinSweep is open or in the tray."
                },
                "",
                "Remove service",
                danger: false,
                cancelText: "Cancel");
            if (confirm.ShowDialog(FindForm()) != DialogResult.OK) { SyncFromCoordinator(); return; }
            _serviceAction = "remove";
            SyncFromCoordinator();
            var (ok, message) = await _scheduler.RemoveServiceAsync();
            _serviceAction = null;
            SyncFromCoordinator();
            if (!ok)
                MessageBox.Show(FindForm(), message, "Windows service", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SyncFromCoordinator()
    {
        if (IsDisposed) return;
        if (!IsHandleCreated)
        {
            var initial = _scheduler.Settings;
            _enableCheck.Checked = initial.Enabled;
            _trigger.SelectedIndex = (int)initial.Trigger;
            return;
        }
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(SyncFromCoordinator)); } catch { }
            return;
        }

        var s = _scheduler.Settings;
        bool busy = _scheduler.IsServiceBusy;
        _syncing = true;
        try
        {
            _enableCheck.Checked = s.Enabled;
            _trigger.SelectedIndex = (int)s.Trigger;
            _interval.Value = Math.Clamp(s.IntervalMinutes, (int)_interval.Minimum, (int)_interval.Maximum);
            _idle.Value = Math.Clamp(s.IdleMinutes, (int)_idle.Minimum, (int)_idle.Maximum);
            _batteryCheck.Checked = s.RunOnBattery;
            _trayCheck.Checked = s.RunInBackground;
            _startupCheck.Checked = s.StartWithWindows;
            _serviceCheck.Checked = s.UseWindowsService;

            _enableCheck.Enabled = !busy;
            _trigger.Enabled = !busy;
            _interval.Enabled = !busy;
            _idle.Enabled = !busy;
            _batteryCheck.Enabled = !busy;
            _trayCheck.Enabled = !busy;
            _startupCheck.Enabled = !busy;
            _serviceCheck.Enabled = !busy;
            _runNowButton.Enabled = !busy && !_scheduler.IsRunning;
            _runNowButton.Text = _scheduler.IsRunning ? "Cleaning…" : "Run clean now";

            _serviceStatus.Text = _serviceAction switch
            {
                "install" => "Installing the Windows service… Confirm the Windows permission prompt.",
                "remove" => "Removing the Windows service… Confirm the Windows permission prompt.",
                _ => _scheduler.ServiceStatusText
            };
            _serviceStatus.ForeColor = s.UseWindowsService && _scheduler.ServiceStatus == WindowsServiceState.Running && _serviceAction == null
                ? Palette.Accent
                : Palette.TextMuted;
            _runStatus.Text = _scheduler.IsRunning
                ? "Cleaning pre-marked items in the background…"
                : "Runs the same clean as the scheduler, without waiting for the trigger.";
            _lastRunLabel.Text = _scheduler.LastRunText;
        }
        finally
        {
            _syncing = false;
        }
    }

    private sealed class InfoCard : CardPanel
    {
        public Action<Graphics, Func<int, int>>? Painter { get; set; }

        public InfoCard()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            DoubleBuffered = true;
            FillColor = Palette.Surface;
            BorderColor = Palette.Border;
            BackColor = Palette.Bg;
            Radius = 14;
            AccessibleRole = AccessibleRole.Grouping;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Painter != null && Width > 20 && Height > 20)
            {
                Palette.Prepare(e.Graphics);
                Painter(e.Graphics, px => Palette.S(this, px));
            }
        }
    }
}
