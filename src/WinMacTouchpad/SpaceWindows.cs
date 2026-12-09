using System.Runtime.InteropServices;
using System.Text;
using static WinMacTouchpad.WindowSetsNative;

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
    private const int EdgeTolerance = 2;

    internal static IReadOnlyList<SpaceWindow> Find(nint monitor)
    {
        if (!TryGetMonitorBounds(monitor, out var bounds))
        {
            return [];
        }

        var shell = GetShellWindow();
        var className = new StringBuilder(128);
        var matches = new List<SpaceWindow>();
        EnumWindows((window, _) =>
        {
            if (Classify(window, shell, monitor, bounds, className) is { } candidate)
            {
                matches.Add(candidate);
            }

            return true;
        }, 0);
        return matches;
    }

    private static SpaceWindow? Classify(nint window, nint shell, nint monitor, NativeRect bounds, StringBuilder className)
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

        if (IsWindowCloaked(window))
        {
            return null;
        }

        if (GetClassNameW(window, className, className.Capacity) == 0)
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

    private static bool IsDedicated(nint window, int style, NativeRect bounds)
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

    private static bool TryGetFrame(nint window, out NativeRect frame) =>
        TryGetExtendedFrameBounds(window, out frame) || GetWindowRect(window, out frame);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(nint window);

}
