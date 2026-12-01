using System.Runtime.InteropServices;

namespace WinMacTouchpad.Input;

internal enum TouchpadState
{
    Unknown,
    Inactive,
    Active
}

internal static class TouchpadStatus
{
    private const uint GetTouchpadParameters = 0x00AE;
    private const uint Version1 = 1;
    private const uint Present = 1u << 0;
    private const uint Enabled = 1u << 3;
    private const uint Active = 1u << 4;

    internal static TouchpadState Read()
    {
        var parameters = new ParametersV1 { Version = Version1 };
        return SystemParametersInfo(GetTouchpadParameters, (uint)Marshal.SizeOf<ParametersV1>(), ref parameters, 0)
            ? Decode(parameters.StatusFlags)
            : TouchpadState.Unknown;
    }

    internal static TouchpadState Decode(uint statusFlags)
    {
        const uint required = Present | Enabled | Active;
        return (statusFlags & required) == required ? TouchpadState.Active : TouchpadState.Inactive;
    }

    // TOUCHPAD_PARAMETERS_V1: нативные BOOL здесь упакованы в поля по 32 бита.
    [StructLayout(LayoutKind.Explicit, Size = 44)]
    private struct ParametersV1
    {
        [FieldOffset(0)] internal uint Version;
        [FieldOffset(12)] internal uint StatusFlags;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameterSize, ref ParametersV1 parameters, uint flags);
}
