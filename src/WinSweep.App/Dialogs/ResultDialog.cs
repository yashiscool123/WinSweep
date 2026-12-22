using WinSweep.App.Controls;
using WinSweep.App.Theme;
using WinSweep.Core.Models;
using WinSweep.Core.Utilities;

namespace WinSweep.App.Dialogs;

/// <summary>Summary dialog shown after a cleanup run.</summary>
public sealed class ResultDialog : Form
{
    private const int DialogWidth = 640;
    private const int OuterPad = 30;

    private readonly CleanResult _result;
    private readonly Action<string?> _openBackupFolder;
    private readonly List<(string Label, string Value, Color Color)> _rows = new();
    private readonly List<string> _errorLines = new();
    private readonly string _headline;
    private readonly string _body;
    private readonly string _mainLine;
    private readonly string _subLine;
    private readonly string _moreErrors;
    private readonly Color _accent;
    private readonly ModernButton _openButton;
    private readonly ModernButton _doneButton;
    private int _bodyHeight;
    private int _errorBlockHeight;
    private int _cardHeight;

    public ResultDialog(CleanResult result, Action<string?> openBackupFolder, string cancelText = "Done")
    {
        _result = result;
        _openBackupFolder = openBackupFolder;

        bool hasIssues = result.Canceled || result.ItemsFailed > 0;
        _accent = result.Canceled || result.ItemsFailed > 0 ? Palette.Amber : Palette.Accent;
        _headline = result.Canceled ? "Cleanup stopped early" : result.ItemsFailed > 0 ? "Cleanup finished with some issues" : "Cleanup complete";
        _body = result.Canceled
            ? "The run stopped before every selected item was processed. The cleanup log shows what happened."
            : result.ItemsFailed > 0
                ? "Most selected items were processed. Some items could not be fully removed; see the notes below."
                : result.RegistryValuesRemoved + result.RegistryKeysRemoved > 0
                    ? "The selected items were removed. A registry backup was saved before any registry change."
                    : "The selected items were removed and the cleanup log was saved.";

        long registryEntries = result.RegistryKeysRemoved + result.RegistryValuesRemoved;
        if (result.BytesFreed > 0)
        {
            _mainLine = $"{ByteFormatter.Format(result.BytesFreed)} reclaimed";
            _subLine = registryEntries > 0
                ? $"{result.FilesDeleted:N0} files removed · {registryEntries:N0} registry entries removed"
                : $"{result.FilesDeleted:N0} files removed";
        }
        else if (registryEntries > 0)
        {
            _mainLine = $"{registryEntries:N0} registry {(registryEntries == 1 ? "entry" : "entries")} removed";
            _subLine = "Files were already gone, skipped, or none were selected.";
        }
        else if (result.FilesDeleted > 0)
        {
            _mainLine = $"{result.FilesDeleted:N0} tiny files removed";
            _subLine = "The removed files total less than 1 KB.";
        }
        else
        {
            _mainLine = "Nothing was removed";
            _subLine = "Selected items were already gone or could not be removed.";
        }

        // Summary rows.
        var cleanedParts = new List<string> { $"{result.ItemsCleaned} cleaned" };
        if (result.ItemsPartial > 0) cleanedParts.Add($"{result.ItemsPartial} partial");
        if (result.ItemsFailed > 0) cleanedParts.Add($"{result.ItemsFailed} failed");
        if (result.ItemsSkipped > 0) cleanedParts.Add($"{result.ItemsSkipped} already gone");
        _rows.Add(("Items processed", string.Join(" · ", cleanedParts), Palette.Text));

        if (result.FilesDeleted > 0 || result.FilesSkipped > 0)
            _rows.Add(("Files removed", result.FilesDeleted.ToString("N0"), Palette.Text));
        if (result.FilesSkipped > 0)
            _rows.Add(("Files skipped (in use or protected)", result.FilesSkipped.ToString("N0"), Palette.Amber));
        if (result.RegistryKeysRemoved > 0)
            _rows.Add(("Registry keys removed", result.RegistryKeysRemoved.ToString("N0"), Palette.Text));
        if (result.RegistryValuesRemoved > 0)
            _rows.Add(("Registry values removed", result.RegistryValuesRemoved.ToString("N0"), Palette.Text));
        if (result.RegistryBackupPath != null)
            _rows.Add(("Registry backup", Path.GetFileName(result.RegistryBackupPath), Palette.Accent));
        if (result.ManifestPath != null)
            _rows.Add(("Cleanup log", Path.GetFileName(result.ManifestPath), Palette.TextMuted));
        if (result.SystemDriveFreeBefore.HasValue && result.SystemDriveFreeAfter.HasValue)
        {
            long delta = result.SystemDriveFreeAfter.Value - result.SystemDriveFreeBefore.Value;
            if (delta != 0)
                _rows.Add(("System drive free space change", ByteFormatter.FormatSigned(delta), delta > 0 ? Palette.Green : Palette.TextMuted));
        }
        _rows.Add(("Time taken", FormatDuration(result.Duration), Palette.Text));

        // Errors or warnings (at most two lines).
        var errors = new List<string>(result.Errors);
        if (errors.Count == 0)
            errors.AddRange(result.ItemResults.Where(i => i.Outcome is ItemOutcome.Failed or ItemOutcome.NotBackedUp or ItemOutcome.Partial)
                .Select(i => $"{i.Name}: {i.Message}"));
        _errorLines = errors.Take(2).Select(Shorten).ToList();
        int more = Math.Max(0, errors.Count - _errorLines.Count);
        _moreErrors = more > 0 ? $"+{more} more in the cleanup log" : "";

        // Logical layout measurement (96 DPI). The form scales automatically on higher DPI displays.
        int textWidth = DialogWidth - OuterPad - (OuterPad + 60);
        _bodyHeight = Math.Max(20, TextRenderer.MeasureText(_body, UiFont.Body, new Size(textWidth, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height);
        _cardHeight = 20 + _rows.Count * 28;
        int errorHeight = 0;
        if (_errorLines.Count > 0)
        {
            errorHeight = 24;
            foreach (var line in _errorLines)
                errorHeight += Math.Max(18, TextRenderer.MeasureText(line, UiFont.Small, new Size(DialogWidth - OuterPad * 2, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + 3);
            if (_moreErrors.Length > 0) errorHeight += 20;
        }
        _errorBlockHeight = errorHeight;

        int top = 26;
        int cardY = top + 48 + 12 + _bodyHeight + 20 + 40 + 28 + 26;
        int buttonsTop = cardY + _cardHeight + (_errorBlockHeight > 0 ? 14 + _errorBlockHeight : 0) + 22;
        ClientSize = new Size(DialogWidth, buttonsTop + 42 + 24);

        Text = "Cleanup summary";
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

        _openButton = new ModernButton { Text = "Open backup folder", Style = ModernButtonStyle.Secondary, Icon = IconKind.Folder, Width = 186, Height = 42, BackColor = Palette.Bg };
        _doneButton = new ModernButton { Text = cancelText, Style = ModernButtonStyle.Primary, Icon = IconKind.Check, Width = 118, Height = 42, BackColor = Palette.Bg, DialogResult = DialogResult.OK };
        _openButton.Visible = true;
        _openButton.Click += (_, _) => _openBackupFolder(_result.RegistryBackupPath ?? _result.ManifestPath);
        Controls.Add(_openButton);
        Controls.Add(_doneButton);
        AcceptButton = _doneButton;
        CancelButton = _doneButton;
        Resize += (_, _) => LayoutButtons();
        Load += (_, _) => { LayoutButtons(); if (hasIssues) NativeMethods.UseDarkTitleBar(this); };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.UseDarkTitleBar(this);
    }

    private void LayoutButtons()
    {
        _doneButton.Size = new Size(Palette.S(this, 118), Palette.S(this, 42));
        _openButton.Size = new Size(Palette.S(this, 186), Palette.S(this, 42));
        int y = ClientSize.Height - Palette.S(this, 42 + 24);
        _doneButton.Location = new Point(ClientSize.Width - Palette.S(this, OuterPad + 118), y);
        _openButton.Location = new Point(Palette.S(this, OuterPad), y);
    }

    private static string Shorten(string text)
    {
        text = string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()));
        if (text.Length > 420) text = text[..420] + "…";
        return text;
    }

    public static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalSeconds < 60) return $"{duration.TotalSeconds:0.0} s";
        return $"{(int)duration.TotalMinutes} min {duration.Seconds} s";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Palette.Bg);
        Palette.Prepare(g);
        int S(int px) => Palette.S(this, px);

        int pad = S(OuterPad);
        int top = S(26);
        var tile = new RectangleF(pad, top, S(46), S(46));
        using (var p = Palette.RoundRect(tile, S(13)))
        using (var b = new SolidBrush(Palette.Blend(Palette.Bg, _accent, 0.18))) g.FillPath(b, p);
        AppIcons.Draw(g, _result.Canceled || _result.ItemsFailed > 0 ? IconKind.Alert : IconKind.Check, RectangleF.Inflate(tile, -S(12), -S(12)), _accent, 2f);

        int tx = pad + S(60);
        int tw = ClientSize.Width - tx - pad;
        TextRenderer.DrawText(g, _headline, UiFont.H2, new Rectangle(tx, top, tw, S(28)), Palette.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _body, UiFont.Body, new Rectangle(tx, top + S(31), tw, S(_bodyHeight + 4)), Palette.TextMuted,
            TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Top);

        // Main result line.
        int mainY = top + S(48 + 12 + _bodyHeight + 20);
        TextRenderer.DrawText(g, _mainLine, UiFont.H1, new Rectangle(pad, mainY, ClientSize.Width - pad * 2, S(38)), Palette.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _subLine, UiFont.Body, new Rectangle(pad, mainY + S(40), ClientSize.Width - pad * 2, S(24)), Palette.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        // Summary card.
        int cardY = mainY + S(40 + 28 + 26);
        var card = new RectangleF(pad - S(2), cardY, ClientSize.Width - (pad - S(2)) * 2, S(_cardHeight));
        using (var path = Palette.RoundRect(card, S(13)))
        using (var fill = new SolidBrush(Palette.Surface)) g.FillPath(fill, path);
        using (var path = Palette.RoundRect(card, S(13)))
        using (var border = new Pen(Palette.Border, 1f)) g.DrawPath(border, path);

        int rowY = (int)card.Y + S(12);
        foreach (var row in _rows)
        {
            var labelRect = new Rectangle((int)card.X + S(18), rowY, (int)card.Width - S(36), S(26));
            TextRenderer.DrawText(g, row.Label, UiFont.Small, labelRect, Palette.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            var valueRect = new Rectangle((int)card.X + S(18), rowY, (int)card.Width - S(36), S(26));
            TextRenderer.DrawText(g, row.Value, UiFont.SmallBold, valueRect, row.Color,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            rowY += S(28);
        }

        // Issues block.
        if (_errorLines.Count > 0)
        {
            int y = (int)card.Bottom + S(14);
            TextRenderer.DrawText(g, "Needs attention", UiFont.SmallBold, new Rectangle(pad, y, ClientSize.Width - pad * 2, S(20)), _accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            y += S(24);
            foreach (var line in _errorLines)
            {
                int h = Math.Max(18, TextRenderer.MeasureText(line, UiFont.Small, new Size(ClientSize.Width - pad * 2, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + 3);
                TextRenderer.DrawText(g, line, UiFont.Small, new Rectangle(pad, y, ClientSize.Width - pad * 2, S(h + 2)), Palette.TextMuted,
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Top);
                y += S(h);
            }
            if (_moreErrors.Length > 0)
            {
                TextRenderer.DrawText(g, _moreErrors, UiFont.Small, new Rectangle(pad, y, ClientSize.Width - pad * 2, S(18)), Palette.TextDim,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }
    }
}
