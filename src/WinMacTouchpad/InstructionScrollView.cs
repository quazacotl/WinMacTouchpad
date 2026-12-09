namespace WinMacTouchpad;

internal sealed class InstructionScrollView : Control
{
    private readonly string text;
    private readonly Font bodyFont = new("Segoe UI", 11.5f);
    private int offset;
    private int contentHeight;
    private int dragOffset;
    private const int TrackWidth = 12;
    private const TextFormatFlags TextFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

    internal InstructionScrollView(string text)
    {
        this.text = text;
        Dock = DockStyle.Fill;
        BackColor = TrayAppearance.Surface;
        ForeColor = TrayAppearance.Text;
        AccessibleName = "Инструкция WinMacTouchpad";
        AccessibleDescription = text;
        TabStop = true;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    private int MaximumOffset => Math.Max(0, contentHeight - ClientSize.Height);
    private int TextWidth => Math.Max(1, ClientSize.Width - TrackWidth - 10);

    private Rectangle Thumb
    {
        get
        {
            var height = Math.Min(ClientSize.Height, Math.Max(24, ClientSize.Height * ClientSize.Height / Math.Max(1, contentHeight)));
            var top = MaximumOffset == 0 ? 0 : (ClientSize.Height - height) * offset / MaximumOffset;
            return new Rectangle(ClientSize.Width - TrackWidth + 3, top, 6, height);
        }
    }

    protected override void OnResize(EventArgs args)
    {
        base.OnResize(args);
        MeasureContent();
    }

    protected override void OnDpiChangedAfterParent(EventArgs args)
    {
        base.OnDpiChangedAfterParent(args);
        MeasureContent();
    }

    private void MeasureContent()
    {
        if (ClientSize.Height == 0)
            return;

        using var graphics = CreateGraphics();
        contentHeight = TextRenderer.MeasureText(graphics, text, bodyFont, new Size(TextWidth, int.MaxValue), TextFlags).Height + 8;
        ScrollTo(offset);
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        TextRenderer.DrawText(args.Graphics, text, bodyFont, new Rectangle(0, -offset, TextWidth, contentHeight), ForeColor,
            TextFlags | TextFormatFlags.PreserveGraphicsClipping);
        if (MaximumOffset > 0)
        {
            using var track = new SolidBrush(Color.FromArgb(39, 48, 61));
            args.Graphics.FillRectangle(track, ClientSize.Width - TrackWidth, 0, TrackWidth, ClientSize.Height);
            using var thumb = new SolidBrush(Color.FromArgb(105, 132, 160));
            args.Graphics.FillRectangle(thumb, Thumb);
        }

        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(args.Graphics, ClientRectangle, TrayAppearance.Muted, BackColor);
    }

    protected override void OnGotFocus(EventArgs args)
    {
        base.OnGotFocus(args);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs args)
    {
        base.OnLostFocus(args);
        Invalidate();
    }

    protected override void OnChangeUICues(UICuesEventArgs args)
    {
        base.OnChangeUICues(args);
        if (args.ChangeFocus)
            Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs args)
    {
        base.OnMouseWheel(args);
        ScrollTo(offset - args.Delta * 54 / 120);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs args)
    {
        base.OnKeyDown(args);
        ScrollTo(args.KeyCode switch
        {
            Keys.Up => offset - 30,
            Keys.Down => offset + 30,
            Keys.PageUp => offset - ClientSize.Height,
            Keys.PageDown => offset + ClientSize.Height,
            Keys.Home => 0,
            Keys.End => MaximumOffset,
            _ => offset
        });
    }

    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        if (args.Button != MouseButtons.Left)
            return;

        Focus();
        if (MaximumOffset == 0 || args.X < ClientSize.Width - TrackWidth)
            return;

        dragOffset = Thumb.Contains(args.Location) ? args.Y - Thumb.Top : Thumb.Height / 2;
        Capture = true;
        ScrollFromThumb(args.Y);
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        if (Capture && args.Button == MouseButtons.Left)
            ScrollFromThumb(args.Y);
    }

    protected override void OnMouseUp(MouseEventArgs args)
    {
        base.OnMouseUp(args);
        Capture = false;
    }

    private void ScrollFromThumb(int y) =>
        ScrollTo((y - dragOffset) * MaximumOffset / Math.Max(1, ClientSize.Height - Thumb.Height));

    private void ScrollTo(int position)
    {
        offset = Math.Clamp(position, 0, MaximumOffset);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            bodyFont.Dispose();
        base.Dispose(disposing);
    }
}
