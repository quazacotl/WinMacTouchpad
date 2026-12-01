using System.Runtime.InteropServices;

namespace WinMacTouchpad.Input;

internal static class TouchpadNative
{
    internal const ushort Digitizers = 0x0D;
    internal const ushort Touchpad = 0x05;
    internal const ushort GenericDesktop = 0x01;
    internal const int WmInput = 0x00FF;
    internal const int WmInputDeviceChange = 0x00FE;
    internal const uint RidInput = 0x10000003;
    internal const uint RidiPreparsedData = 0x20000005;
    internal const uint RidevRemove = 0x00000001;
    internal const uint RidevInputSink = 0x00000100;
    internal const uint RidevDevNotify = 0x00002000;
    internal const uint RimTypeHid = 2;
    internal const int InputReport = 0;
    internal const int HidSuccess = 0x00110000;

    [StructLayout(LayoutKind.Sequential)]
    internal struct RawInputDevice
    {
        internal ushort UsagePage;
        internal ushort Usage;
        internal uint Flags;
        internal nint Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RawInputHeader
    {
        internal uint Type;
        internal uint Size;
        internal nint Device;
        internal nuint WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RawHidHeader
    {
        internal uint ReportSize;
        internal uint ReportCount;
    }

    // Only the fields consumed here are named. Sizes and offsets follow hidpi.h.
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal struct HidCaps
    {
        [FieldOffset(0)] internal ushort Usage;
        [FieldOffset(2)] internal ushort UsagePage;
        [FieldOffset(4)] internal ushort InputReportByteLength;
        [FieldOffset(48)] internal ushort NumberInputValueCaps;
    }

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    internal struct HidValueCaps
    {
        [FieldOffset(0)] internal ushort UsagePage;
        [FieldOffset(2)] internal byte ReportId;
        [FieldOffset(6)] internal ushort LinkCollection;
        [FieldOffset(12)] internal byte IsRange;
        [FieldOffset(18)] internal ushort BitSize;
        [FieldOffset(40)] internal int LogicalMin;
        [FieldOffset(44)] internal int LogicalMax;
        [FieldOffset(56)] internal ushort UsageOrMinimum;
        [FieldOffset(58)] internal ushort UsageMaximum;

        internal bool HasUsage(ushort page, ushort usage) =>
            UsagePage == page && (IsRange == 0
                ? usage == UsageOrMinimum
                : usage >= UsageOrMinimum && usage <= UsageMaximum);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterRawInputDevices(in RawInputDevice device, uint count, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetRawInputData(nint rawInput, uint command, nint data, ref uint size, uint headerSize);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    internal static extern uint GetRawInputDeviceInfoW(nint device, uint command, nint data, ref uint size);

    [DllImport("hid.dll")]
    internal static extern int HidP_GetCaps(nint preparsedData, out HidCaps capabilities);

    [DllImport("hid.dll")]
    internal static extern int HidP_GetValueCaps(int reportType, [Out] HidValueCaps[] valueCaps,
        ref ushort valueCapsLength, nint preparsedData);

    [DllImport("hid.dll")]
    internal static extern uint HidP_MaxUsageListLength(int reportType, ushort usagePage, nint preparsedData);

    [DllImport("hid.dll")]
    internal static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort linkCollection,
        [Out] ushort[] usageList, ref uint usageLength, nint preparsedData, nint report, uint reportLength);

    [DllImport("hid.dll")]
    internal static extern int HidP_GetUsageValue(int reportType, ushort usagePage, ushort linkCollection,
        ushort usage, out uint value, nint preparsedData, nint report, uint reportLength);
}
