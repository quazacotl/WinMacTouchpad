using System.ComponentModel;
using System.Runtime.InteropServices;
using static WinMacTouchpad.Input.TouchpadNative;

namespace WinMacTouchpad.Input;

internal sealed class TouchpadInput : NativeWindow, IDisposable
{
    private const int DragTimeout = 1500;
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<RawInputHeader>();
    private static readonly uint DeviceSize = (uint)Marshal.SizeOf<RawInputDevice>();
    private static readonly int PayloadOffset = (int)HeaderSize + Marshal.SizeOf<RawHidHeader>();

    private readonly Action<SwipeDirection> onSwipe;
    private readonly Action<SpaceSwipeUpdate> onSpaceSwipe;
    internal const int SpaceSwipeTimeout = 1500;
    private readonly Func<bool> isOverviewOpen;
    private readonly Func<bool> animateSpaces;
    private readonly Dictionary<nint, TouchpadDevice?> devices = [];
    private readonly MouseDrag mouseDrag = new();
    private readonly System.Windows.Forms.Timer dragWatchdog = new() { Interval = 125 };
    private TouchpadDevice? dragDevice;
    private TouchpadDevice? spaceSwipeDevice;
    private long lastSpaceFrame;
    private long lastDragFrame;
    private nint buffer;
    private uint capacity;
    private bool disposed;

    internal TouchpadInput(Action<SwipeDirection> onSwipe, Func<bool> isOverviewOpen,
        Action<SpaceSwipeUpdate> onSpaceSwipe, Func<bool> animateSpaces)
    {
        this.onSwipe = onSwipe;
        this.onSpaceSwipe = onSpaceSwipe;
        this.isOverviewOpen = isOverviewOpen;
        this.animateSpaces = animateSpaces;
        dragWatchdog.Tick += (_, _) => CheckDrag();
        CreateHandle(new CreateParams { Caption = "WinMacTouchpad.RawInput", Parent = new nint(-3) });
        if (Register(Handle, RidevInputSink | RidevDevNotify))
            return;

        var error = Marshal.GetLastWin32Error();
        DestroyHandle();
        dragWatchdog.Dispose();
        throw new Win32Exception(error, "Не удалось зарегистрировать фоновый ввод тачпада.");
    }

    internal bool HasReceivedReports { get; private set; }
    internal bool HasSeenFourContacts { get; private set; }

    protected override void WndProc(ref Message message)
    {
        List<GestureFrame>? actions = null;
        TouchpadDevice? source = null;
        if (message.Msg == WmInput && !disposed)
        {
            ExpireSpaceSwipe();
            actions = ReadReports(message.LParam, out source);
        }
        else if (message.Msg == WmInputDeviceChange && devices.Remove(message.LParam, out var device))
        {
            if (device is not null)
            {
                if (device == dragDevice)
                    CancelDrag();
                if (device == spaceSwipeDevice)
                {
                    spaceSwipeDevice = null;
                    onSpaceSwipe(new(SpaceSwipePhase.Cancel, SwipeDirection.None, 0));
                }
            }
            device?.Dispose();
        }

        // DefWindowProc frees the original WM_INPUT message data for foreground input.
        base.WndProc(ref message);

        if (source is not null && actions is not null)
        {
            foreach (var action in actions)
            {
                if (disposed)
                    break;
                HandleDrag(source, action.Drag);
                if (action.Space.Phase != SpaceSwipePhase.None)
                    HandleSpaceSwipe(source, action.Space);
                if (action.Swipe != SwipeDirection.None && dragDevice is null)
                    onSwipe(action.Swipe);
            }
        }
    }

    private void HandleSpaceSwipe(TouchpadDevice source, SpaceSwipeUpdate update)
    {
        if (update.Phase == SpaceSwipePhase.Preview)
        {
            if (dragDevice is not null)
                return;
            spaceSwipeDevice ??= source;
        }

        if (spaceSwipeDevice != source)
            return;

        if (update.Phase != SpaceSwipePhase.Preview)
            spaceSwipeDevice = null;
        else
            lastSpaceFrame = Environment.TickCount64;
        onSpaceSwipe(update);
    }

    private void ExpireSpaceSwipe()
    {
        if (spaceSwipeDevice is null || Environment.TickCount64 - lastSpaceFrame < SpaceSwipeTimeout)
            return;

        spaceSwipeDevice.DiscardFrame();
        spaceSwipeDevice = null;
        onSpaceSwipe(new(SpaceSwipePhase.Cancel, SwipeDirection.None, 0));
    }

    private List<GestureFrame>? ReadReports(nint rawInput, out TouchpadDevice? source)
    {
        source = null;
        uint size = 0;
        if (GetRawInputData(rawInput, RidInput, 0, ref size, HeaderSize) != 0 ||
            size < PayloadOffset || size > 1_048_576)
            return null;

        if (size > capacity)
        {
            buffer = buffer == 0 ? Marshal.AllocHGlobal((int)size) : Marshal.ReAllocHGlobal(buffer, (nint)size);
            capacity = size;
        }

        var read = GetRawInputData(rawInput, RidInput, buffer, ref size, HeaderSize);
        if (read == uint.MaxValue || read < PayloadOffset || read > capacity)
            return null;

        var header = Marshal.PtrToStructure<RawInputHeader>(buffer);
        if (header.Type != RimTypeHid || header.Device == 0)
            return null;

        var payload = Marshal.PtrToStructure<RawHidHeader>(buffer + (int)HeaderSize);
        if (payload.ReportSize == 0 || payload.ReportCount == 0 ||
            (ulong)payload.ReportSize * payload.ReportCount > read - (uint)PayloadOffset)
            return null;

        HasReceivedReports = true;
        if (!devices.TryGetValue(header.Device, out var device))
        {
            device = TouchpadDevice.TryCreate(header.Device);
            devices.Add(header.Device, device);
        }

        if (device is null)
            return null;

        source = device;
        List<GestureFrame>? actions = null;
        var overviewOpen = isOverviewOpen();
        var animate = animateSpaces();
        var report = buffer + PayloadOffset;
        for (var index = 0; index < payload.ReportCount; index++, report += (int)payload.ReportSize)
        {
            var action = device.Read(report, payload.ReportSize, overviewOpen, animate);
            HasSeenFourContacts |= device.HasSeenFourContacts;
            if (action != default)
                (actions ??= []).Add(action);
        }

        return actions;
    }

    private void HandleDrag(TouchpadDevice source, DragUpdate update)
    {
        if (update.Phase == DragPhase.None)
            return;

        if (update.Phase == DragPhase.Start)
        {
            if (dragDevice is not null || spaceSwipeDevice is not null || isOverviewOpen() ||
                TouchpadStatus.Read() != TouchpadState.Active || !mouseDrag.TryStart())
                return;

            dragDevice = source;
            dragWatchdog.Start();
        }

        if (dragDevice != source)
            return;

        if (update.Phase == DragPhase.End)
        {
            ReleaseDrag();
            return;
        }

        lastDragFrame = Environment.TickCount64;
        if (!mouseDrag.TryMove(update.Dx, update.Dy))
            CancelDrag();
    }

    private void CheckDrag()
    {
        if (dragDevice is null)
            ReleaseDrag();
        else if (Environment.TickCount64 - lastDragFrame >= DragTimeout ||
                 isOverviewOpen() || TouchpadStatus.Read() != TouchpadState.Active)
            CancelDrag();
    }

    internal void CancelDrag()
    {
        dragDevice?.DiscardFrame();
        ReleaseDrag();
    }

    private void ReleaseDrag()
    {
        dragDevice = null;
        if (mouseDrag.TryRelease())
            dragWatchdog.Stop();
    }

    private static bool Register(nint target, uint flags)
    {
        var device = new RawInputDevice
        {
            UsagePage = Digitizers,
            Usage = Touchpad,
            Flags = flags,
            Target = target
        };

        return RegisterRawInputDevices(in device, 1, DeviceSize);
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        CancelDrag();
        dragWatchdog.Dispose();
        Register(0, RidevRemove);
        DestroyHandle();
        foreach (var device in devices.Values)
            device?.Dispose();
        devices.Clear();

        if (buffer != 0)
            Marshal.FreeHGlobal(buffer);
    }
}
