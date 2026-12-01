using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using WinMacTouchpad.Input;
using Timer = System.Windows.Forms.Timer;

namespace WinMacTouchpad;

internal sealed class SpaceSlide : Form
{
    private const int MinimumSettleTime = 45;
    private const int SwitchTimeout = 240;
    private const int NativeMotionSettleTime = 210;
    private const int AnimatedSwitchTimeout = 500;
    private const int WarmFinishTime = 105;
    private const int HandoffTime = 55;
    private const int CancelTime = 85;
    private const double FullSizeProgress = 0.92;
    private const double MaxPreviewProgress = 0.97;
    private const string NotFullscreen = "NonRudeHWND";
    private readonly Timer timer = new() { Interval = 15 };
    private readonly Bitmap? current;
    private readonly int direction;
    private AnimationFrameClock? frameClock;
    private Bitmap? next;
    private ExposeThumbnail? liveCurrent;
    private ExposeThumbnail? liveNext;
    private Rectangle currentLiveFrame;
    private Rectangle nextLiveFrame;
    private Func<bool>? switchSettled;
    private long switchTime;
    private long firstSettledFrame;
    private long handoffStart;
    private bool nativeMotion;
    private double progress;
    private double finishFrom;
    private double finishTo;
    private int finishDuration;
    private long motionTime = Stopwatch.GetTimestamp();

    private SpaceSlide(Rectangle bounds, Bitmap? current, int direction, Bitmap? previousPreview)
    {
        this.current = current;
        this.direction = direction;
        if (previousPreview is not null)
            next = (Bitmap)previousPreview.Clone();
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(26, 29, 34);
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Bounds = bounds;
        timer.Tick += (_, _) => Tick();
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowSetsNative.SetPropW(Handle, NotFullscreen, 1);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            const int noActivate = 0x08000000;
            const int toolWindow = 0x00000080;
            const int transparent = 0x00000020;
            parameters.ExStyle |= noActivate | toolWindow | transparent;
            return parameters;
        }
    }

    protected override void WndProc(ref Message message)
    {
        const int hitTest = 0x0084;
        const int destroy = 0x0082;
        if (message.Msg == hitTest)
        {
            message.Result = -1;
            return;
        }

        if (message.Msg == destroy)
            WindowSetsNative.RemovePropW(message.HWnd, NotFullscreen);

        base.WndProc(ref message);
    }

    internal static SpaceSlide? TryShow(Rectangle bounds, int direction, Bitmap? previousPreview, double initialProgress = 0)
    {
        if (previousPreview?.Size != bounds.Size)
            previousPreview = null;

        var snapshot = CaptureScreen(bounds);
        if (snapshot is null)
            return null;

        SpaceSlide? slide = null;
        try
        {
            slide = new SpaceSlide(bounds, snapshot, direction, previousPreview);
            slide.Preview(initialProgress);
            slide.Show();
            slide.Update();
            return slide;
        }
        catch (Exception error) when (error is Win32Exception or ExternalException or ArgumentException)
        {
            if (slide is not null)
                slide.Dispose();
            else
                snapshot.Dispose();
            return null;
        }
    }

    internal static SpaceSlide? TryShowLive(Rectangle bounds, int direction, nint currentWindow, nint nextWindow, double progress)
    {
        var snapshot = currentWindow == 0 ? CaptureScreen(bounds) : null;
        if (currentWindow == 0 && snapshot is null)
            return null;

        SpaceSlide? slide = null;
        try
        {
            slide = new SpaceSlide(bounds, snapshot, direction, null);
            if (currentWindow != 0)
                slide.liveCurrent = ExposeThumbnail.TryCreate(slide.Handle, currentWindow);
            slide.liveNext = ExposeThumbnail.TryCreate(slide.Handle, nextWindow);
            var monitorFrame = Screen.FromRectangle(bounds).Bounds;
            monitorFrame.Offset(-bounds.X, -bounds.Y);
            slide.currentLiveFrame = slide.FrameFor(slide.liveCurrent, monitorFrame);
            slide.nextLiveFrame = slide.FrameFor(slide.liveNext, monitorFrame);
            slide.progress = Math.Min(progress, MaxPreviewProgress);
            if ((currentWindow != 0 && slide.liveCurrent is null) || slide.liveNext is null || !slide.PlaceLivePreviews())
            {
                slide.Dispose();
                return null;
            }
            slide.Show();
            slide.Update();
            return slide;
        }
        catch (Exception error) when (error is Win32Exception or ExternalException or ArgumentException)
        {
            if (slide is not null)
                slide.Dispose();
            else
                snapshot?.Dispose();
            return null;
        }
    }

    private static Bitmap? CaptureScreen(Rectangle bounds)
    {
        Bitmap? snapshot = null;
        try
        {
            snapshot = new Bitmap(bounds.Width, bounds.Height);
            using var graphics = Graphics.FromImage(snapshot);
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            return snapshot;
        }
        catch (Exception error) when (error is Win32Exception or ExternalException or ArgumentException)
        {
            snapshot?.Dispose();
            return null;
        }
    }

    internal Bitmap? CopyPreview() => (Bitmap?)current?.Clone();

    private bool HasNextPreview => next is not null || liveNext is not null;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (frameClock is null)
            timer.Start();
    }

    internal void Preview(double value)
    {
        if (finishDuration != 0 || switchSettled is not null)
            return;

        motionTime = Stopwatch.GetTimestamp();
        if (HasNextPreview)
            SetProgress(Math.Min(value, MaxPreviewProgress));
    }

    internal void Cancel()
    {
        Finish(0, CancelTime);
        if (!IsDisposed)
            StartFrameClock();
    }

    internal void Commit(Func<bool> settled)
    {
        switchSettled = settled;
        switchTime = Stopwatch.GetTimestamp();
        firstSettledFrame = 0;
        nativeMotion = IsNativeMotionEnabled();
        if (HasNextPreview)
            Finish(1, nativeMotion ? MinimumSettleTime + NativeMotionSettleTime + HandoffTime : WarmFinishTime);
        StartFrameClock();
    }

    private void StartFrameClock()
    {
        frameClock ??= AnimationFrameClock.TryStart(this, Tick);
        if (frameClock is not null)
            timer.Stop();
    }

    private void Finish(double destination, int duration)
    {
        if (progress == destination && switchSettled is null)
        {
            Close();
            return;
        }

        finishFrom = progress;
        finishTo = destination;
        finishDuration = duration;
        motionTime = Stopwatch.GetTimestamp();
    }

    private void Tick()
    {
        var elapsed = Stopwatch.GetElapsedTime(motionTime).TotalMilliseconds;
        if (switchSettled is { } settled)
        {
            var sinceSwitch = Stopwatch.GetElapsedTime(switchTime).TotalMilliseconds;
            if (sinceSwitch >= (nativeMotion ? AnimatedSwitchTimeout : SwitchTimeout))
            {
                Close();
                return;
            }
            if (HasSettledFrame(settled, sinceSwitch))
            {
                switchSettled = null;
                if (!HasNextPreview)
                {
                    AdvanceHandoff();
                    return;
                }
            }
            if (finishDuration == 0)
                return;
        }

        if (finishDuration == 0)
        {
            if (handoffStart != 0)
                AdvanceHandoff();
            else if (elapsed >= TouchpadInput.SpaceSwipeTimeout)
                Close();
            return;
        }

        var time = Math.Clamp(elapsed / finishDuration, 0, 1);
        if (finishTo == 1 && HasNextPreview)
        {
            AdvanceWarmFinish(time, elapsed);
            return;
        }

        var eased = 1 - Math.Pow(1 - time, 3);
        if (time == 1 && switchSettled is null)
        {
            Close();
            return;
        }
        SetProgress(finishFrom + (finishTo - finishFrom) * eased);
    }

    private void AdvanceWarmFinish(double time, double elapsed)
    {
        var remaining = 1 - time;
        // Линейная часть сохраняет движение у края, пока проступает настоящее окно.
        var distanceLeft = remaining * (0.2 + 0.8 * remaining * remaining);
        SetProgress(Math.Max(progress, 1 - (1 - finishFrom) * distanceLeft));
        if (switchSettled is not null || elapsed < finishDuration - HandoffTime)
            return;

        AdvanceHandoff();
    }

    private void AdvanceHandoff()
    {
        // Проявляем настоящие окна на месте после завершения перехода Windows.
        if (Opacity == 0)
        {
            Close();
            return;
        }
        if (handoffStart == 0)
            handoffStart = Stopwatch.GetTimestamp();
        var fade = Stopwatch.GetElapsedTime(handoffStart).TotalMilliseconds / HandoffTime;
        Opacity = Math.Max(0, 1 - fade);
    }

    private bool HasSettledFrame(Func<bool> settled, double sinceSwitch)
    {
        if (!settled())
        {
            firstSettledFrame = 0;
            return false;
        }

        if (!nativeMotion)
            return HasNextPreview || sinceSwitch >= MinimumSettleTime;

        // IsIconic меняется раньше, чем DWM заканчивает сворачивание на экране.
        if (firstSettledFrame == 0)
        {
            firstSettledFrame = Stopwatch.GetTimestamp();
            if (HasNextPreview)
                finishDuration = Math.Max(finishDuration, (int)Math.Ceiling(sinceSwitch) + NativeMotionSettleTime + HandoffTime);
        }
        return Stopwatch.GetElapsedTime(firstSettledFrame).TotalMilliseconds >= NativeMotionSettleTime;
    }

    private Rectangle CurrentBounds => new(direction * Offset(progress),
        0, ClientSize.Width, ClientSize.Height);

    private Rectangle NextBounds
    {
        get
        {
            var bounds = CurrentBounds;
            bounds.Offset(-direction * ClientSize.Width, 0);
            return bounds;
        }
    }

    private void SetProgress(double value)
    {
        var moved = Offset(progress) != Offset(value);
        progress = value;
        if (moved)
        {
            if (liveNext is not null)
                PlaceLivePreviews();
            if (current is not null)
                Invalidate();
        }
    }

    private int Offset(double value) => (int)Math.Round(ClientSize.Width * value);

    private Rectangle ScalePane(Rectangle area)
    {
        var amount = Math.Clamp(Math.Min(progress, FullSizeProgress - progress) / 0.25, 0, 1);
        var inset = amount * amount * (3 - 2 * amount) * 0.10;
        area.Inflate(-(int)Math.Round(area.Width * inset), -(int)Math.Round(area.Height * inset));
        return area;
    }

    private bool PlaceLivePreviews()
    {
        var outgoing = liveCurrent?.PlaceClipped(ScaleLiveFrame(currentLiveFrame, CurrentBounds.Location), ClientRectangle) ?? true;
        var incoming = liveNext?.PlaceClipped(ScaleLiveFrame(nextLiveFrame, NextBounds.Location), ClientRectangle) ?? true;
        return outgoing && incoming;
    }

    private Rectangle FrameFor(ExposeThumbnail? preview, Rectangle monitorFrame) =>
        preview?.SourceSize == monitorFrame.Size ? monitorFrame : ClientRectangle;

    private Rectangle ScaleLiveFrame(Rectangle frame, Point offset)
    {
        frame.Offset(offset);
        return ScalePane(frame);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (HasNextPreview)
            e.Graphics.Clear(BackColor);
        if (current is not null)
            DrawPane(current, HasNextPreview ? ScalePane(CurrentBounds) : CurrentBounds);
        if (next is not null)
            DrawPane(next, ScalePane(NextBounds));

        void DrawPane(Bitmap bitmap, Rectangle bounds)
        {
            if (bitmap.Size == bounds.Size)
                e.Graphics.DrawImageUnscaled(bitmap, bounds.Location);
            else
                e.Graphics.DrawImage(bitmap, bounds, 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            frameClock?.Dispose();
            timer.Dispose();
            next?.Dispose();
            liveCurrent?.Dispose();
            liveNext?.Dispose();
            current?.Dispose();
        }
        base.Dispose(disposing);
    }

    private static bool IsNativeMotionEnabled()
    {
        const uint getAnimation = 0x0048;
        var info = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>() };
        return !SystemParametersInfoW(getAnimation, info.Size, ref info, 0) || info.Minimize != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AnimationInfo
    {
        internal uint Size;
        internal int Minimize;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoW(uint action, uint size, ref AnimationInfo value, uint flags);

}
