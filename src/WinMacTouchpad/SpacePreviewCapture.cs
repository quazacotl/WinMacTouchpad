using System.ComponentModel;
using System.Runtime.InteropServices;
using static WinMacTouchpad.WindowSetsNative;

namespace WinMacTouchpad;

internal static class SpacePreviewCapture
{
    private const int ExtendedStyleIndex = -20;
    private const int Layered = 0x00080000;

    internal static Bitmap? TryCaptureWindow(Rectangle bounds, nint window)
    {
        if (!FillsVisibleArea(window, bounds))
            return null;

        var image = CaptureScreen(bounds);
        // Пока GDI копирует пиксели, поверх окна может появиться другое окно.
        if (image is null || FillsVisibleArea(window, bounds))
            return image;

        image.Dispose();
        return null;
    }

    internal static Bitmap? CaptureScreen(Rectangle bounds)
    {
        Bitmap? image = null;
        try
        {
            image = new Bitmap(bounds.Width, bounds.Height);
            using var graphics = Graphics.FromImage(image);
            graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
            return image;
        }
        catch (Exception error) when (error is Win32Exception or ExternalException or ArgumentException)
        {
            image?.Dispose();
            return null;
        }
    }

    private static bool FillsVisibleArea(nint window, Rectangle bounds)
    {
        if (window == 0 || !IsWindowVisible(window) || IsIconic(window) || IsWindowCloaked(window) ||
            (GetWindowLongW(window, ExtendedStyleIndex) & Layered) != 0 ||
            !TryGetExtendedFrameBounds(window, out var frame) ||
            !ToRectangle(frame).Contains(bounds) || !HasDefaultRegion(window))
            return false;

        // Окна под источником его не закрывают. Проверяем также окна без фокуса, включая всплывающие.
        const uint aboveInZOrder = 3;
        var visited = new HashSet<nint> { window };
        for (var above = GetWindow(window, aboveInZOrder); above != 0; above = GetWindow(above, aboveInZOrder))
        {
            if (!visited.Add(above))
                return false;
            if (IsWindowVisible(above) && !IsIconic(above) && !IsWindowCloaked(above) &&
                (!GetWindowRect(above, out var rectangle) || ToRectangle(rectangle).IntersectsWith(bounds)) &&
                !IsFullyTransparent(above))
                return false;
        }

        return true;
    }

    private static bool IsFullyTransparent(nint window)
    {
        const uint useGlobalAlpha = 0x00000002;
        return (GetWindowLongW(window, ExtendedStyleIndex) & Layered) != 0 &&
            GetLayeredWindowAttributes(window, out _, out var opacity, out var flags) &&
            (flags & useGlobalAlpha) != 0 && opacity == 0;
    }

    private static bool HasDefaultRegion(nint window)
    {
        var region = CreateRectRgn(0, 0, 0, 0);
        if (region == 0)
            return false;

        try
        {
            // У обычного прямоугольного окна нет явно заданного региона.
            return GetWindowRgn(window, region) == 0;
        }
        finally
        {
            DeleteObject(region);
        }
    }

    private static Rectangle ToRectangle(NativeRect rectangle) =>
        Rectangle.FromLTRB(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowRgn(nint window, nint region);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLayeredWindowAttributes(nint window, out uint colorKey, out byte opacity, out uint flags);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern nint CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint handle);
}
