using System.Runtime.InteropServices;
using static WinMacTouchpad.ExposeTile;

namespace WinMacTouchpad;

internal sealed class ExposePicker : Form
{
    private readonly Panel tiles = new() { Dock = DockStyle.Fill };
    private readonly List<Tile> items = [];
    private readonly ToolTip titles = new();
    private readonly Action<ExposeWindow> choose;
    private readonly Font headerFont;
    private readonly Font titleFont;
    private readonly Font statusFont;
    private readonly int columns;
    private bool choosing;

    internal ExposePicker(IReadOnlyList<ExposeWindow> windows, Rectangle workArea, int dpi, Action<ExposeWindow> choose)
    {
        this.choose = choose;
        Text = "Окна приложения";
        AccessibleName = Text;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = ExposeColors.Surface;
        ForeColor = ExposeColors.Text;
        DoubleBuffered = true;
        headerFont = new Font("Segoe UI", Dip(20, dpi), FontStyle.Bold, GraphicsUnit.Pixel);
        titleFont = new Font("Segoe UI", Dip(15, dpi), FontStyle.Regular, GraphicsUnit.Pixel);
        statusFont = new Font("Segoe UI", Dip(12, dpi), FontStyle.Regular, GraphicsUnit.Pixel);

        var gap = Dip(12, dpi);
        var margin = Dip(18, dpi);
        var headerHeight = Dip(52, dpi);
        var footerHeight = Dip(34, dpi);
        var widthBudget = Math.Max(Dip(142, dpi), workArea.Width - 2 * margin);
        columns = Math.Min(windows.Count, Math.Clamp((widthBudget - 2 * margin) / Dip(268, dpi), 1, 3));
        var scrollbarWidth = Math.Max(SystemInformation.VerticalScrollBarWidth, Dip(24, dpi));
        var width = Math.Min(Dip(320, dpi), (widthBudget - 2 * margin - scrollbarWidth - gap * (columns - 1)) / columns);
        var previewHeight = Math.Clamp(width * 9 / 16, Dip(70, dpi), Dip(172, dpi));

        foreach (var window in windows)
        {
            var button = new ExposeTile(window, width, previewHeight, dpi, titleFont, statusFont);
            button.Click += (_, _) => SelectWindow(window);
            button.Enter += (_, _) =>
            {
                tiles.ScrollControlIntoView(button);
                PositionThumbnails();
            };
            titles.SetToolTip(button, window.IsMinimized ? $"Свёрнутое окно: {window.Title}" : window.Title);
            button.Location = new Point(margin + (items.Count % columns) * (width + gap),
                (items.Count / columns) * (button.Height + gap));
            items.Add(new Tile(window, button));
            tiles.Controls.Add(button);
        }

        var rows = (windows.Count + columns - 1) / columns;
        var gridHeight = rows * (items[0].Button.Height + gap);
        var maxHeight = Math.Max(headerHeight + footerHeight + Dip(102, dpi), workArea.Height - 2 * margin);
        var needsScroll = gridHeight + headerHeight + footerHeight > maxHeight;
        ClientSize = new Size(columns * (width + gap) - gap + 2 * margin +
            (needsScroll ? scrollbarWidth : 0),
            Math.Min(gridHeight + headerHeight + footerHeight, maxHeight));
        Location = new Point(workArea.Left + (workArea.Width - Width) / 2, workArea.Top + (workArea.Height - Height) / 2);

        tiles.AutoScroll = needsScroll;
        tiles.AutoScrollMinSize = new Size(0, gridHeight);
        tiles.BackColor = ExposeColors.Surface;
        tiles.Scroll += (_, _) => PositionThumbnails();
        tiles.SizeChanged += (_, _) => PositionThumbnails();

        Controls.Add(tiles);
        Controls.Add(CreateHeader(margin, headerHeight, dpi));
        Controls.Add(new Label
        {
            Dock = DockStyle.Bottom,
            Height = footerHeight,
            Padding = new Padding(margin, 0, margin, Dip(4, dpi)),
            Font = statusFont,
            ForeColor = ExposeColors.Muted,
            Text = "Стрелки — выбор     Enter — открыть     Esc — закрыть",
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
        });
    }

    private Panel CreateHeader(int margin, int height, int dpi)
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = height };
        var closeSize = Dip(32, dpi);
        var close = new Button
        {
            Text = "×",
            AccessibleName = "Закрыть обзор",
            Font = headerFont,
            FlatStyle = FlatStyle.Flat,
            BackColor = ExposeColors.Surface,
            ForeColor = ExposeColors.Muted,
            Cursor = Cursors.Hand,
            Size = new Size(closeSize, closeSize),
            TabIndex = 1,
        };
        close.FlatAppearance.BorderSize = 0;
        close.FlatAppearance.MouseOverBackColor = ExposeColors.Hover;
        close.Click += (_, _) => Close();
        panel.Controls.Add(new Label
        {
            Text = Text,
            Font = headerFont,
            ForeColor = ExposeColors.Text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(margin, 0, margin + closeSize, 0),
        });
        panel.Controls.Add(close);
        close.BringToFront();
        panel.SizeChanged += (_, _) => close.Location = new Point(panel.ClientSize.Width - margin - closeSize, (height - closeSize) / 2);
        return panel;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        const uint windowCornerPreference = 33;
        var round = 2;
        DwmSetWindowAttribute(Handle, windowCornerPreference, in round, sizeof(int));
        const uint windowBorderColor = 34;
        var border = ColorTranslator.ToWin32(ExposeColors.Border);
        DwmSetWindowAttribute(Handle, windowBorderColor, in border, sizeof(int));
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (var item in items)
        {
            item.Thumbnail = ExposeThumbnail.TryCreate(Handle, item.Window.Handle);
        }

        PositionThumbnails();
    }

    internal bool TryTakeKeyboardFocus()
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return false;
        }

        var handle = Handle;
        if (WindowSetsNative.GetForegroundWindow() != handle)
        {
            WindowSetsNative.SetForegroundWindow(handle);
        }

        if (WindowSetsNative.GetForegroundWindow() != handle)
        {
            return false;
        }

        FocusInitialTile();
        return true;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        FocusInitialTile();
    }

    private void FocusInitialTile()
    {
        if (!items.Any(item => item.Button.Focused))
        {
            items[0].Button.Focus();
        }
    }

    private void PositionThumbnails()
    {
        if (!IsHandleCreated || IsDisposed)
        {
            return;
        }

        var viewport = RectangleToClient(tiles.RectangleToScreen(tiles.ClientRectangle));
        foreach (var item in items)
        {
            if (item.Thumbnail is not null)
            {
                var area = RectangleToClient(item.Button.RectangleToScreen(item.Button.ThumbnailBounds));
                item.Thumbnail.Place(area, viewport.Contains(area));
            }
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }

        var step = keyData switch
        {
            Keys.Left => -1,
            Keys.Right => 1,
            Keys.Up => -columns,
            Keys.Down => columns,
            _ => 0,
        };
        if (step == 0)
        {
            return base.ProcessCmdKey(ref msg, keyData);
        }

        MoveSelection(step);
        return true;
    }

    internal void MoveSelection(int step)
    {
        var current = items.FindIndex(item => item.Button.Focused);
        items[Math.Clamp(current + step, 0, items.Count - 1)].Button.Focus();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!choosing && Visible)
        {
            Close();
        }
    }

    private void SelectWindow(ExposeWindow window)
    {
        choosing = true;
        try
        {
            choose(window);
        }
        finally
        {
            Close();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var item in items)
            {
                item.Thumbnail?.Dispose();
            }
            titles.Dispose();
        }

        base.Dispose(disposing);
        if (disposing)
        {
            headerFont.Dispose();
            titleFont.Dispose();
            statusFont.Dispose();
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, uint attribute, in int value, uint size);

    private sealed class Tile(ExposeWindow window, ExposeTile button)
    {
        internal ExposeWindow Window { get; } = window;
        internal ExposeTile Button { get; } = button;
        internal ExposeThumbnail? Thumbnail { get; set; }
    }
}
