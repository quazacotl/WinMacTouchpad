using System.ComponentModel;
using System.Runtime.InteropServices;
using static WinMacTouchpad.Input.TouchpadNative;

namespace WinMacTouchpad.Input;

internal sealed class TouchpadInput : NativeWindow, IDisposable
{
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<RawInputHeader>();
    private static readonly uint DeviceSize = (uint)Marshal.SizeOf<RawInputDevice>();
    private static readonly int PayloadOffset = (int)HeaderSize + Marshal.SizeOf<RawHidHeader>();

    private readonly Action<SwipeDirection> onSwipe;
    private readonly Func<bool> isOverviewOpen;
    private readonly Dictionary<nint, TouchpadDevice?> devices = [];
    private nint buffer;
    private uint capacity;
    private bool disposed;

    internal TouchpadInput(Action<SwipeDirection> onSwipe, Func<bool> isOverviewOpen)
    {
        this.onSwipe = onSwipe;
        this.isOverviewOpen = isOverviewOpen;
        CreateHandle(new CreateParams { Caption = "WinMacTouchpad.RawInput", Parent = new nint(-3) });
        if (Register(Handle, RidevInputSink | RidevDevNotify))
            return;

        var error = Marshal.GetLastWin32Error();
        DestroyHandle();
        throw new Win32Exception(error, "Не удалось зарегистрировать фоновый ввод тачпада.");
    }

    internal bool HasReceivedReports { get; private set; }
    internal bool HasSeenFourContacts { get; private set; }

    protected override void WndProc(ref Message message)
    {
        List<SwipeDirection>? actions = null;
        if (message.Msg == WmInput && !disposed)
            actions = ReadReports(message.LParam);
        else if (message.Msg == WmInputDeviceChange && devices.Remove(message.LParam, out var device))
            device?.Dispose();

        // DefWindowProc frees the original WM_INPUT message data for foreground input.
        base.WndProc(ref message);

        if (actions is not null)
        {
            foreach (var direction in actions)
            {
                if (disposed)
                    break;
                onSwipe(direction);
            }
        }
    }

    private List<SwipeDirection>? ReadReports(nint rawInput)
    {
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

        List<SwipeDirection>? actions = null;
        var overviewOpen = isOverviewOpen();
        var report = buffer + PayloadOffset;
        for (var index = 0; index < payload.ReportCount; index++, report += (int)payload.ReportSize)
        {
            var direction = device.Read(report, payload.ReportSize, overviewOpen);
            HasSeenFourContacts |= device.HasSeenFourContacts;
            if (direction != SwipeDirection.None)
                (actions ??= []).Add(direction);
        }

        return actions;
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
        Register(0, RidevRemove);
        DestroyHandle();
        foreach (var device in devices.Values)
            device?.Dispose();
        devices.Clear();

        if (buffer != 0)
            Marshal.FreeHGlobal(buffer);
    }
}
