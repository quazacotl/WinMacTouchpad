using System.Drawing.Drawing2D;

namespace WinMacTouchpad;

internal sealed class ExposeTile : Button
{
    private readonly ExposeWindow window;
    private readonly Font statusFont;
    private readonly int inset;
    private readonly int previewHeight;
    private readonly int titleHeight;
    private readonly int statusHeight;
    private readonly int radius;
    private bool hovered;

    internal ExposeTile(ExposeWindow window, int width, int previewHeight, int dpi, Font titleFont, Font statusFont)
    {
        this.window = window;
        this.statusFont = statusFont;
        this.previewHeight = previewHeight;
        inset = Dip(12, dpi);
        radius = Dip(9, dpi);
        titleHeight = titleFont.Height * 2 + Dip(3, dpi);
        statusHeight = statusFont.Height + Dip(5, dpi);
        Font = titleFont;
        Size = new Size(width, previewHeight + 3 * inset + titleHeight + statusHeight);
        Margin = new Padding(0, 0, inset, inset);
        Text = window.Title;
        AccessibleName = window.IsMinimized ? UiText.MinimizedWindow(window.Title) : window.Title;
        UseMnemonic = false;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    private Rectangle PreviewFrame => new(inset, inset, Width - 2 * inset, previewHeight);
    internal Rectangle ThumbnailBounds => Rectangle.Inflate(PreviewFrame, -1, -1);
    internal Rectangle TitleBounds => new(inset, PreviewFrame.Bottom + inset, Width - 2 * inset, titleHeight);
    internal Rectangle StatusBounds => new(inset, TitleBounds.Bottom, Width - 2 * inset, statusHeight);

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.Clear(ExposeColors.Surface);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = RoundedRectangle(new Rectangle(1, 1, Width - 3, Height - 3), radius);
        using var fill = new SolidBrush(Focused || hovered ? ExposeColors.Hover : ExposeColors.Card);
        using var border = new Pen(Focused ? ExposeColors.Focus : ExposeColors.Border, Focused ? 2 : 1);
        graphics.FillPath(fill, shape);
        graphics.DrawPath(border, shape);
        using var well = new SolidBrush(ExposeColors.Preview);
        graphics.FillRectangle(well, PreviewFrame);

        using var titleBrush = new SolidBrush(ExposeColors.Text);
        using var titleFormat = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.LineLimit };
        graphics.DrawString(window.Title, Font, titleBrush, TitleBounds, titleFormat);
        if (window.IsMinimized)
        {
            TextRenderer.DrawText(graphics, UiText.Minimized, statusFont, StatusBounds, ExposeColors.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hovered = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    internal static int Dip(int value, int dpi) => (value * dpi + 48) / 96;

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal static class ExposeColors
{
    internal static readonly Color Surface = Pick("#21252B", SystemColors.Window);
    internal static readonly Color Card = Pick("#2B323A", SystemColors.Window);
    internal static readonly Color Hover = Pick("#343D48", SystemColors.Window);
    internal static readonly Color Preview = Pick("#171B20", SystemColors.Control);
    internal static readonly Color Border = Pick("#414B57", SystemColors.WindowText);
    internal static readonly Color Focus = Pick("#80BDFF", SystemColors.Highlight);
    internal static readonly Color Text = Pick("#F2F5F8", SystemColors.WindowText);
    internal static readonly Color Muted = Pick("#B6C1CE", SystemColors.WindowText);

    private static Color Pick(string value, Color highContrast) =>
        SystemInformation.HighContrast ? highContrast : ColorTranslator.FromHtml(value);
}
