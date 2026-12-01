using System.Runtime.InteropServices;
using System.Text;

namespace WinMacTouchpad;

internal readonly record struct SpaceWindow(nint Handle, bool IsDedicated);

internal static class SpaceWindows
{
    private const int StyleIndex = -16;
    private const int ExtendedStyleIndex = -20;
    private const int Caption = 0x00C00000;
    private const int ResizeFrame = 0x00040000;
    private const int MinimizeBox = 0x00020000;
    private const int Child = 0x40000000;
    private const int Topmost = 0x00000008;
    private const int ToolWindow = 0x00000080;
    private const int NoActivate = 0x08000000;
    private const uint Owner = 4;
    private const int ExtendedFrameBounds = 9;
    private const int Cloaked = 14;
    private const int EdgeTolerance = 2;

    internal static IReadOnlyList<SpaceWindow> Find(nint monitor)
    {
        if (monitor == 0)
        {
            return [];
        }

        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(monitor, ref info))
        {
            return [];
        }

        var shell = GetShellWindow();
        var className = new StringBuilder(128);
        var matches = new List<SpaceWindow>();
        EnumWindows((window, _) =>
        {
            if (Classify(window, shell, monitor, info.Bounds, className) is { } candidate)
            {
                matches.Add(candidate);
            }

            return true;
        }, 0);
        return matches;
    }

    private static SpaceWindow? Classify(nint window, nint shell, nint monitor, Rect bounds, StringBuilder className)
    {
        if (window == shell || !IsWindowVisible(window) || IsIconic(window) ||
            MonitorFromWindow(window, 0) != monitor || GetWindow(window, Owner) != 0)
        {
            return null;
        }

        var style = GetWindowLongW(window, StyleIndex);
        var extendedStyle = GetWindowLongW(window, ExtendedStyleIndex);
        if ((style & Child) != 0 || (extendedStyle & (ToolWindow | NoActivate)) != 0)
        {
            return null;
        }

        if (GetCloaked(window, Cloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return null;
        }

        if (GetWindowClass(window, className, className.Capacity) == 0)
        {
            return null;
        }

        if (className.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "#32768")
        {
            return null;
        }

        if (IsDedicated(window, style, bounds))
        {
            return new SpaceWindow(window, IsDedicated: true);
        }

        // Не сворачиваем закреплённые окна и окна, чьи видимые края заходят за границы монитора.
        if ((extendedStyle & Topmost) != 0 || (style & MinimizeBox) == 0 ||
            !TryGetFrame(window, out var frame) ||
            frame.Left < bounds.Left - EdgeTolerance || frame.Top < bounds.Top - EdgeTolerance ||
            frame.Right > bounds.Right + EdgeTolerance || frame.Bottom > bounds.Bottom + EdgeTolerance)
        {
            return null;
        }

        return new SpaceWindow(window, IsDedicated: false);
    }

    private static bool IsDedicated(nint window, int style, Rect bounds)
    {
        if (IsZoomed(window))
        {
            return true;
        }

        // Для окон без состояния Maximized проверяем полноэкранный режим по рамке и границам.
        if ((style & (Caption | ResizeFrame)) != 0)
        {
            return false;
        }

        if (!TryGetFrame(window, out var frame))
        {
            return false;
        }

        return Math.Abs(frame.Left - bounds.Left) <= EdgeTolerance &&
               Math.Abs(frame.Top - bounds.Top) <= EdgeTolerance &&
               Math.Abs(frame.Right - bounds.Right) <= EdgeTolerance &&
               Math.Abs(frame.Bottom - bounds.Bottom) <= EdgeTolerance;
    }

    private static bool TryGetFrame(nint window, out Rect frame) =>
        GetFrameBounds(window, ExtendedFrameBounds, out frame, Marshal.SizeOf<Rect>()) == 0 ||
        GetWindowRect(window, out frame);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal int Size;
        internal Rect Bounds;
        internal Rect WorkArea;
        internal int Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool EnumWindowProcedure(nint window, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowProcedure callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint command);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetWindowClass(nint window, StringBuilder className, int length);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute", ExactSpelling = true)]
    private static extern int GetCloaked(nint window, int attribute, out int value, int size);

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute", ExactSpelling = true)]
    private static extern int GetFrameBounds(nint window, int attribute, out Rect value, int size);
}
