using System.Runtime.InteropServices;

namespace WinMacTouchpad;

internal sealed class ExposeThumbnail : IDisposable
{
    private readonly Size sourceSize;
    private nint thumbnail;

    internal Size SourceSize => sourceSize;

    private ExposeThumbnail(nint thumbnail, Size sourceSize)
    {
        this.thumbnail = thumbnail;
        this.sourceSize = sourceSize;
    }

    internal static ExposeThumbnail? TryCreate(nint destination, nint source)
    {
        if (DwmRegisterThumbnail(destination, source, out var thumbnail) != 0)
        {
            return null;
        }

        if (DwmQueryThumbnailSourceSize(thumbnail, out var size) != 0 || size.Width <= 0 || size.Height <= 0)
        {
            DwmUnregisterThumbnail(thumbnail);
            return null;
        }

        return new ExposeThumbnail(thumbnail, size);
    }

    internal void Place(Rectangle area, bool visible)
    {
        const uint destination = 0x01;
        const uint opacity = 0x04;
        const uint visibility = 0x08;
        var properties = new ThumbnailProperties { Flags = visibility, Visible = visible };
        if (visible && area.Width > 0 && area.Height > 0)
        {
            var scale = Math.Min((double)area.Width / sourceSize.Width, (double)area.Height / sourceSize.Height);
            var width = Math.Max(1, (int)(sourceSize.Width * scale));
            var height = Math.Max(1, (int)(sourceSize.Height * scale));
            var left = area.Left + (area.Width - width) / 2;
            var top = area.Top + (area.Height - height) / 2;
            properties.Flags |= destination | opacity;
            properties.Destination = new Rect(left, top, left + width, top + height);
            properties.Opacity = 255;
        }

        DwmUpdateThumbnailProperties(thumbnail, in properties);
    }

    internal bool PlaceClipped(Rectangle area, Rectangle viewport)
    {
        const uint destination = 0x01;
        const uint visibility = 0x08;
        var visible = Rectangle.Intersect(area, viewport);
        var properties = new ThumbnailProperties { Flags = visibility, Visible = visible.Width > 0 && visible.Height > 0 };
        if (properties.Visible)
        {
            // DWM обрезает превью по границе окна. Явная обрезка источника может включить невидимую рамку.
            properties.Flags |= destination;
            properties.Destination = new Rect(area.Left, area.Top, area.Right, area.Bottom);
        }

        return DwmUpdateThumbnailProperties(thumbnail, in properties) == 0;
    }

    public void Dispose()
    {
        if (thumbnail != 0)
        {
            DwmUnregisterThumbnail(thumbnail);
            thumbnail = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Rect(int Left, int Top, int Right, int Bottom);

    [StructLayout(LayoutKind.Sequential)]
    private struct ThumbnailProperties
    {
        internal uint Flags;
        internal Rect Destination;
        internal Rect Source;
        internal byte Opacity;
        [MarshalAs(UnmanagedType.Bool)] internal bool Visible;
        [MarshalAs(UnmanagedType.Bool)] internal bool SourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmRegisterThumbnail(nint destination, nint source, out nint thumbnail);

    [DllImport("dwmapi.dll")]
    private static extern int DwmQueryThumbnailSourceSize(nint thumbnail, out Size size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmUpdateThumbnailProperties(nint thumbnail, in ThumbnailProperties properties);

    [DllImport("dwmapi.dll")]
    private static extern int DwmUnregisterThumbnail(nint thumbnail);
}
