using System.Runtime.InteropServices;

namespace WinMacTouchpad.Input;

internal sealed class MouseDrag
{
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint RightDown = 0x0008;
    private const uint RightUp = 0x0010;
    private const int LeftButton = 0x01;
    private const int RightButton = 0x02;
    private const int MiddleButton = 0x04;
    private const double ScreenTravel = 1.25;
    private static readonly int InputSize = Marshal.SizeOf<NativeInput>();

    private uint releaseFlag;
    private double pixelsPerPadWidth;
    private double pixelsPerPadHeight;
    private double fractionX;
    private double fractionY;

    internal bool TryStart()
    {
        if (releaseFlag != 0 || GetAsyncKeyState(LeftButton) < 0 ||
            GetAsyncKeyState(RightButton) < 0 || GetAsyncKeyState(MiddleButton) < 0 ||
            !GetCursorPos(out var cursor))
            return false;

        var screen = Screen.FromPoint(cursor).Bounds;
        var swapped = SystemInformation.MouseButtonsSwapped;
        if (!Send(swapped ? RightDown : LeftDown))
            return false;

        releaseFlag = swapped ? RightUp : LeftUp;
        pixelsPerPadWidth = screen.Width * ScreenTravel;
        pixelsPerPadHeight = screen.Height * ScreenTravel;
        fractionX = fractionY = 0;
        return true;
    }

    internal bool TryMove(double dx, double dy)
    {
        fractionX += dx * pixelsPerPadWidth;
        fractionY += dy * pixelsPerPadHeight;
        var x = (int)fractionX;
        var y = (int)fractionY;
        fractionX -= x;
        fractionY -= y;
        // Перемещение в экранных координатах не зависит от ускорения мыши Windows.
        return (x == 0 && y == 0) ||
            (GetCursorPos(out var cursor) && SetCursorPos(cursor.X + x, cursor.Y + y));
    }

    internal bool TryRelease()
    {
        if (releaseFlag == 0)
            return true;
        if (!Send(releaseFlag))
            return false;

        releaseFlag = 0;
        return true;
    }

    private static bool Send(uint flags)
    {
        // INPUT_MOUSE = 0, MOUSEINPUT — самый большой вариант объединения INPUT.
        var input = new NativeInput { Mouse = new() { Flags = flags } };
        return SendInput(1, in input, InputSize) == 1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        internal uint Type;
        internal MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        internal int X;
        internal int Y;
        internal uint Data;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, in NativeInput input, int size);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);
}
