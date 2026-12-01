namespace WinMacTouchpad;

internal sealed class ExposePicker : Form
{
    private readonly FlowLayoutPanel tiles = new()
    {
        AutoScroll = true,
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.LeftToRight,
        Padding = new Padding(12),
    };
    private readonly List<Tile> items = [];
    private readonly ToolTip titles = new();
    private readonly Action<ExposeWindow> choose;
    private readonly int columns;
    private bool choosing;

    internal ExposePicker(IReadOnlyList<ExposeWindow> windows, Rectangle workArea, Action<ExposeWindow> choose)
    {
        this.choose = choose;
        Text = "Окна приложения";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;

        var widthBudget = Math.Max(220, Math.Min(330 * Math.Min(windows.Count, 3) + 36, Math.Min(924, workArea.Width - 48)));
        columns = Math.Min(windows.Count, Math.Clamp(widthBudget / 280, 1, 3));
        var width = (widthBudget - tiles.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth) / columns - 12;
        var height = width * 2 / 3 + 34;
        var rows = (windows.Count + columns - 1) / columns;
        ClientSize = new Size(widthBudget, Math.Min(rows * (height + 12) + tiles.Padding.Vertical, Math.Max(140, workArea.Height - 64)));
        Location = new Point(workArea.Left + (workArea.Width - Width) / 2, workArea.Top + (workArea.Height - Height) / 2);

        Controls.Add(tiles);
        tiles.SuspendLayout();
        foreach (var window in windows)
        {
            var title = window.IsMinimized ? $"Свёрнуто · {window.Title}" : window.Title;
            var button = new Button
            {
                Text = title,
                AccessibleName = title,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.BottomCenter,
                UseMnemonic = false,
                Size = new Size(width, height),
                Margin = new Padding(6),
                Padding = new Padding(8, 8, 8, 5),
            };
            button.Click += (_, _) => SelectWindow(window);
            titles.SetToolTip(button, title);
            items.Add(new Tile(window, button));
            tiles.Controls.Add(button);
        }
        tiles.ResumeLayout();
        tiles.Scroll += (_, _) => PositionThumbnails();
        tiles.SizeChanged += (_, _) => PositionThumbnails();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (var item in items)
        {
            item.Thumbnail = ExposeThumbnail.TryCreate(Handle, item.Window.Handle);
        }

        items[0].Button.Focus();
        PositionThumbnails();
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
            var area = RectangleToClient(item.Button.RectangleToScreen(item.Button.ClientRectangle));
            area.Inflate(-10, -10);
            area.Height -= 23;
            item.Thumbnail?.Place(area, viewport.Contains(area));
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

        var current = items.FindIndex(item => item.Button.Focused);
        var target = items[Math.Clamp(current + step, 0, items.Count - 1)].Button;
        target.Focus();
        tiles.ScrollControlIntoView(target);
        PositionThumbnails();
        return true;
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
    }

    private sealed class Tile(ExposeWindow window, Button button)
    {
        internal ExposeWindow Window { get; } = window;
        internal Button Button { get; } = button;
        internal ExposeThumbnail? Thumbnail { get; set; }
    }
}
