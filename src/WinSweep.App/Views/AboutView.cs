using System.Drawing.Drawing2D;
using WinSweep.App.Controls;
using WinSweep.App.Theme;
using WinSweep.Core.Updates;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Views;

/// <summary>About page: version, update controls, links, developer credits and the exclusive copyright license.</summary>
public sealed class AboutView : UserControl
{
    private readonly UpdateCoordinator _updates;
    private readonly Panel _header;
    private readonly Label _title, _subtitle;
    private readonly FlowLayoutPanel _flow;
    private readonly InfoCard _appCard, _linksCard, _creditsCard, _licenseCard;
    private readonly ModernButton _checkButton, _installButton, _downloadButton;
    private readonly ModernButton _websiteButton, _repoButton, _privacyButton;
    private readonly ModernButton _profileButton, _projectButton;
    private readonly CheckBox _autoCheck;
    private readonly Label _statusLabel;
    private bool _syncing;

    public AboutView(UpdateCoordinator updates)
    {
        _updates = updates;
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
        _title = new Label { AutoSize = false, BackColor = Palette.Bg, ForeColor = Palette.Text, Font = UiFont.H1, Text = "About", AutoEllipsis = true, UseMnemonic = false };
        _subtitle = new Label
        {
            AutoSize = false,
            BackColor = Palette.Bg,
            ForeColor = Palette.TextMuted,
            Font = UiFont.Body,
            Text = $"WinSweep AI Cleaner v{AppPaths.VersionLabel} · Developer: YS · Exclusive copyright of YS",
            AutoEllipsis = true,
            UseMnemonic = false
        };
        _header.Controls.Add(_title);
        _header.Controls.Add(_subtitle);
        _header.Resize += (_, _) => LayoutHeader();

        // Scrollable card stack.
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

        // App and update card.
        _appCard = new InfoCard
        {
            AccessibleName = $"WinSweep AI Cleaner version {AppPaths.VersionLabel}",
            AccessibleDescription = "Windows AI cleaner. Local cleanup. No telemetry. Made by YS."
        };
        _statusLabel = new Label
        {
            AutoSize = false,
            BackColor = Palette.Surface,
            ForeColor = Palette.TextMuted,
            Font = UiFont.Small,
            AutoEllipsis = true,
            UseMnemonic = false,
            Text = _updates.StatusText
        };
        _autoCheck = new CheckBox
        {
            Text = "Install updates automatically (installed app only)",
            AutoSize = false,
            BackColor = Palette.Surface,
            ForeColor = Palette.Text,
            Font = UiFont.Body,
            FlatStyle = FlatStyle.Standard,
            UseMnemonic = false
        };
        _checkButton = MakeButton("Check for updates", ModernButtonStyle.Secondary, IconKind.Restart, 172);
        _installButton = MakeButton("Install update", ModernButtonStyle.Primary, IconKind.Download, 158);
        _installButton.Visible = false;
        _downloadButton = MakeButton("Website", ModernButtonStyle.Ghost, IconKind.External, 128);
        _checkButton.Click += CheckButton_Click;
        _installButton.Click += InstallButton_Click;
        _downloadButton.Click += (_, _) => ShellActions.OpenUrl(AppPaths.WebsiteUrl);
        _autoCheck.CheckedChanged += (_, _) =>
        {
            if (!_syncing) _updates.AutoUpdate = _autoCheck.Checked;
        };
        _appCard.Controls.Add(_autoCheck);
        _appCard.Controls.Add(_statusLabel);
        _appCard.Controls.Add(_checkButton);
        _appCard.Controls.Add(_installButton);
        _appCard.Controls.Add(_downloadButton);
        _appCard.Painter = PaintAppCard;
        _appCard.Resize += (_, _) => LayoutAppCard();

        // Links card.
        _linksCard = new InfoCard
        {
            AccessibleName = "Links",
            AccessibleDescription = "Official website, source code and privacy policy."
        };
        _websiteButton = MakeButton("winsweep.vercel.app", ModernButtonStyle.Secondary, IconKind.External, 190);
        _repoButton = MakeButton("GitHub project", ModernButtonStyle.Ghost, IconKind.Code, 164);
        _privacyButton = MakeButton("Privacy policy", ModernButtonStyle.Ghost, IconKind.Shield, 150);
        _websiteButton.Click += (_, _) => ShellActions.OpenUrl(AppPaths.WebsiteUrl);
        _repoButton.Click += (_, _) => ShellActions.OpenUrl(AppPaths.GitHubRepoUrl);
        _privacyButton.Click += (_, _) => ShellActions.OpenUrl(AppPaths.PrivacyUrl);
        _linksCard.Controls.AddRange(new Control[] { _websiteButton, _repoButton, _privacyButton });
        _linksCard.Painter = PaintLinksCard;
        _linksCard.Resize += (_, _) => LayoutLinksCard();

        // Credits card.
        _creditsCard = new InfoCard
        {
            AccessibleName = "About and credits",
            AccessibleDescription = "WinSweep AI Cleaner is designed, developed and maintained by YS. Built with .NET 11 WinForms and a plain-text rule database. Developer: YS. GitHub profile: https://www.github.com/yashiscool123. Project: https://github.com/yashiscool123/WinSweep."
        };
        _profileButton = MakeButton("YS on GitHub", ModernButtonStyle.Secondary, IconKind.External, 158);
        _projectButton = MakeButton("WinSweep project", ModernButtonStyle.Ghost, IconKind.External, 172);
        _profileButton.Click += (_, _) => ShellActions.OpenUrl(AppPaths.GitHubProfileUrl);
        _projectButton.Click += (_, _) => ShellActions.OpenUrl(AppPaths.GitHubRepoUrl);
        _creditsCard.Controls.AddRange(new Control[] { _profileButton, _projectButton });
        _creditsCard.Painter = PaintCreditsCard;
        _creditsCard.Resize += (_, _) => LayoutCreditsCard();

        // License card.
        _licenseCard = new InfoCard
        {
            AccessibleName = "Exclusive copyright license",
            AccessibleDescription = "Copyright 2026 YS. All rights reserved. WinSweep AI Cleaner and winsweep.vercel.app are the exclusive property of YS (https://www.github.com/yashiscool123). No part may be copied, modified, distributed or sold without written permission from YS. You may download and use the official WinSweep releases for personal use."
        };
        _licenseCard.Painter = PaintLicenseCard;

        _flow.Controls.Add(_appCard);
        _flow.Controls.Add(_linksCard);
        _flow.Controls.Add(_creditsCard);
        _flow.Controls.Add(_licenseCard);
        _flow.Resize += (_, _) => LayoutCards();

        root.Controls.Add(_header, 0, 0);
        root.Controls.Add(_flow, 0, 1);
        Controls.Add(root);

        _updates.StateChanged += SyncFromCoordinator;
        SyncFromCoordinator();
    }

    private ModernButton MakeButton(string text, ModernButtonStyle style, IconKind icon, int width)
    {
        return new ModernButton
        {
            Text = text,
            Style = style,
            Icon = icon,
            Width = width,
            Height = 36,
            BackColor = Palette.Surface,
            CornerRadius = 9,
            Font = UiFont.SmallBold,
            UseMnemonic = false
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutHeader();
        LayoutCards();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) SyncFromCoordinator();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _updates.StateChanged -= SyncFromCoordinator;
        }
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
        int width = Math.Max(S(520), _flow.ClientSize.Width - S(14));
        var margin = new Padding(0, 0, 0, S(12));
        _appCard.Size = new Size(width, S(218));
        _linksCard.Size = new Size(width, S(126));
        _creditsCard.Size = new Size(width, S(198));
        _licenseCard.Size = new Size(width, S(198));
        _appCard.Margin = margin;
        _linksCard.Margin = margin;
        _creditsCard.Margin = margin;
        _licenseCard.Margin = margin;
        LayoutAppCard();
        LayoutLinksCard();
        LayoutCreditsCard();
    }

    private void LayoutAppCard()
    {
        if (_appCard == null || _autoCheck == null) return;
        int S(int px) => Palette.S(this, px);
        int w = _appCard.ClientSize.Width;
        if (w < S(100)) return;
        int pad = S(26);
        _autoCheck.SetBounds(pad, S(104), Math.Max(S(80), w - pad * 2), S(24));
        _statusLabel.SetBounds(pad, S(134), Math.Max(S(80), w - pad * 2), S(22));
        int y = S(166);
        int x = pad;
        _checkButton.Size = new Size(S(172), S(36));
        _checkButton.Location = new Point(x, y);
        x += _checkButton.Width + S(8);
        if (_installButton.Visible)
        {
            _installButton.Size = new Size(S(158), S(36));
            _installButton.Location = new Point(x, y);
            x += _installButton.Width + S(8);
        }
        _downloadButton.Size = new Size(S(128), S(36));
        _downloadButton.Location = new Point(x, y);
    }

    private void LayoutLinksCard()
    {
        if (_linksCard == null || _websiteButton == null) return;
        int S(int px) => Palette.S(this, px);
        int y = S(74), x = S(26), gap = S(8);
        _websiteButton.Size = new Size(S(190), S(36));
        _websiteButton.Location = new Point(x, y); x += _websiteButton.Width + gap;
        _repoButton.Size = new Size(S(164), S(36));
        _repoButton.Location = new Point(x, y); x += _repoButton.Width + gap;
        _privacyButton.Size = new Size(S(150), S(36));
        _privacyButton.Location = new Point(x, y);
    }

    private void LayoutCreditsCard()
    {
        if (_creditsCard == null || _profileButton == null) return;
        int S(int px) => Palette.S(this, px);
        int y = S(148), x = S(26), gap = S(8);
        _profileButton.Size = new Size(S(158), S(36));
        _profileButton.Location = new Point(x, y); x += _profileButton.Width + gap;
        _projectButton.Size = new Size(S(172), S(36));
        _projectButton.Location = new Point(x, y);
    }

    private static void DrawText(Graphics g, string text, Font font, Color color, int x, int y, int w, int h,
        TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix)
    {
        if (w <= 0 || h <= 0) return;
        TextRenderer.DrawText(g, text, font, new Rectangle(x, y, w, h), color, flags);
    }

    private void PaintAppCard(Graphics g, Func<int, int> S)
    {
        var logo = new RectangleF(S(26), S(24), S(58), S(58));
        using (var path = Palette.RoundRect(logo, S(17)))
        using (var brush = new LinearGradientBrush(logo, Palette.Accent, Palette.Blue, 45f))
            g.FillPath(brush, path);
        AppIcons.Draw(g, IconKind.Sparkle, new RectangleF(logo.X + S(16), logo.Y + S(16), S(26), S(26)), Color.White, 2f);

        int textX = S(100);
        int textW = Math.Max(S(80), Width - textX - S(26));
        DrawText(g, "WinSweep AI Cleaner", UiFont.H2, Palette.Text, textX, S(20), textW, S(28),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        var badge = $"VERSION {AppPaths.VersionLabel}";
        var measure = TextRenderer.MeasureText(g, badge, UiFont.TinyBold, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var pill = new RectangleF(textX, S(52), measure.Width + S(20), S(22));
        using (var path = Palette.RoundRect(pill, S(11)))
        using (var fill = new SolidBrush(Palette.Blend(Palette.Surface, Palette.Accent, 0.14))) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(pill, S(11)))
        using (var pen = new Pen(Palette.Blend(Palette.Surface, Palette.Accent, 0.45), 1f)) g.DrawPath(pen, path);
        TextRenderer.DrawText(g, badge, UiFont.TinyBold, Rectangle.Round(pill), Palette.Accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        DrawText(g, "Windows AI cleaner · Local cleanup · No telemetry · Made by YS", UiFont.Small, Palette.TextMuted,
            textX, S(79), textW, S(20),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void PaintLinksCard(Graphics g, Func<int, int> S)
    {
        DrawText(g, "Links", UiFont.H3, Palette.Text, S(26), S(18), Width - S(52), S(24),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        DrawText(g, "Official website, source code and privacy policy.", UiFont.Small, Palette.TextMuted, S(26), S(45), Width - S(52), S(20),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void PaintCreditsCard(Graphics g, Func<int, int> S)
    {
        int pad = S(26);
        int w = Math.Max(S(80), Width - pad * 2);
        DrawText(g, "About & credits", UiFont.H3, Palette.Text, pad, S(18), w, S(24),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        DrawText(g, "WinSweep AI Cleaner is designed, developed and maintained by YS. It is built with .NET 11 WinForms and works with a plain-text rule database.",
            UiFont.Small, Palette.TextMuted, pad, S(46), w, S(48));
        DrawText(g, "Developer: YS  ·  GitHub profile: https://www.github.com/yashiscool123",
            UiFont.SmallBold, Palette.Text, pad, S(100), w, S(20),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        DrawText(g, "Project: https://github.com/yashiscool123/WinSweep",
            UiFont.Small, Palette.Accent, pad, S(122), w, S(20),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void PaintLicenseCard(Graphics g, Func<int, int> S)
    {
        int pad = S(26);
        int w = Math.Max(S(80), Width - pad * 2);
        var badge = "EXCLUSIVE COPYRIGHT LICENSE";
        var measure = TextRenderer.MeasureText(g, badge, UiFont.TinyBold, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var pill = new RectangleF(pad, S(18), measure.Width + S(20), S(22));
        using (var path = Palette.RoundRect(pill, S(8)))
        using (var fill = new SolidBrush(Palette.Blend(Palette.Surface, Palette.Amber, 0.14))) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(pill, S(8)))
        using (var pen = new Pen(Palette.Blend(Palette.Surface, Palette.Amber, 0.45), 1f)) g.DrawPath(pen, path);
        TextRenderer.DrawText(g, badge, UiFont.TinyBold, Rectangle.Round(pill), Palette.Amber,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        DrawText(g, "Copyright © 2026 YS. All rights reserved.", UiFont.H3, Palette.Text, pad, S(50), w, S(24),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        DrawText(g, "WinSweep AI Cleaner and winsweep.vercel.app are the exclusive property of YS (https://www.github.com/yashiscool123). No part may be copied, modified, distributed or sold without written permission from YS. You may download and use the official WinSweep releases for personal use.",
            UiFont.Small, Palette.TextMuted, pad, S(80), w, S(96));
    }

    private void SyncFromCoordinator()
    {
        if (!IsHandleCreated)
        {
            _statusLabel.Text = _updates.StatusText;
            _statusLabel.ForeColor = _updates.HasError ? Palette.Amber : _updates.UpdateAvailable ? Palette.Accent : Palette.TextMuted;
            _installButton.Visible = _updates.UpdateAvailable && _updates.CanInstallAutomatically && !_updates.IsBusy;
            return;
        }
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(SyncFromCoordinator)); } catch { }
            return;
        }
        _syncing = true;
        try
        {
            _autoCheck.Enabled = !_updates.IsBusy;
            _autoCheck.Checked = _updates.AutoUpdate;
            _checkButton.Enabled = !_updates.IsBusy;
            _installButton.Visible = _updates.UpdateAvailable && _updates.CanInstallAutomatically && !_updates.IsBusy;
            _downloadButton.Text = _updates.UpdateAvailable ? "Download" : "Website";
            _statusLabel.Text = _updates.StatusText;
            _statusLabel.ForeColor = _updates.HasError ? Palette.Amber : _updates.UpdateAvailable ? Palette.Accent : Palette.TextMuted;
        }
        finally
        {
            _syncing = false;
        }
        LayoutAppCard();
    }

    private async void CheckButton_Click(object? sender, EventArgs e)
    {
        if (_updates.IsBusy) return;
        await _updates.CheckAsync(manual: true);
        if (!_updates.UpdateAvailable && !_updates.HasError && IsHandleCreated)
        {
            MessageBox.Show(FindForm(),
                $"WinSweep is up to date.\n\nYou have version {AppPaths.VersionLabel}.",
                "Check for updates", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private async void InstallButton_Click(object? sender, EventArgs e)
    {
        if (_updates.IsBusy) return;
        await _updates.InstallLatestAsync();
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
