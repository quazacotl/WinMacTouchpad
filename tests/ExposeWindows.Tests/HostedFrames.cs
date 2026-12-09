using System.ComponentModel;
using System.Runtime.InteropServices;
using WinMacTouchpad;

internal static partial class Program
{
    private static void CheckHostedFrames(nint desktopWindow, HashSet<nint> desktopWindows)
    {
        using var first = new HostedFrame("WinMacTouchpad.Tests.First");
        using var second = new HostedFrame("WinMacTouchpad.Tests.First");
        using var other = new HostedFrame("WinMacTouchpad.Tests.Other");
        using var unknown = new HostedFrame();
        using var unknownPeer = new HostedFrame();

        HashSet<nint> FindHandles(nint anchor) => ExposeWindows.FindFor(anchor, _ => true)
            .Select(window => window.Handle).ToHashSet();

        Require(FindHandles(first.Handle).SetEquals([first.Handle, second.Handle]),
            "Размещённые в одном процессе окна группируются по идентификатору приложения.");
        Require(FindHandles(other.Handle).SetEquals([other.Handle]),
            "Другое приложение в том же процессе остаётся отдельной группой.");
        Require(FindHandles(unknown.Handle).SetEquals([unknown.Handle]),
            "Размещённое окно без идентификатора остаётся единственным даже при наличии других таких окон.");
        var frames = new[] { first.Handle, second.Handle, other.Handle, unknown.Handle, unknownPeer.Handle };
        var desktop = FindHandles(desktopWindow);
        Require(!desktop.Overlaps(frames),
            "Размещённые окна не входят в группу обычного окна по общему процессу.");
        Require(desktopWindows.IsSubsetOf(desktop), "Группировка обычных окон сохранена.");
    }

    private sealed class HostedFrame : IDisposable
    {
        private const string ClassName = "ApplicationFrameWindow";
        private const int OverlappedWindow = 0x00CF0000;
        private const ushort WideString = 31;
        private static readonly WindowProcedure Procedure = DefWindowProcW;
        private static readonly nint Instance = GetModuleHandleW(null);
        private static readonly Guid StoreId = typeof(IPropertyStore).GUID;
        private static readonly PropertyKey AppIdKey = new() { Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
        private readonly bool hasAppId;

        static HostedFrame()
        {
            var windowClass = new WindowClass { Name = ClassName, Procedure = Procedure, Instance = Instance };
            if (RegisterClassW(ref windowClass) == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        internal HostedFrame(string? appId = null)
        {
            Handle = CreateWindowExW(0, ClassName, "Размещённое окно", OverlappedWindow,
                100, 100, 220, 160, 0, 0, Instance, 0);
            if (Handle == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            hasAppId = appId is not null;
            try
            {
                if (appId is not null)
                    SetAppId(Handle, appId);
                WindowSetsNative.ShowWindowAsync(Handle, WindowSetsNative.ShowNoActivate);
                Application.DoEvents();
            }
            catch
            {
                DestroyWindow(Handle);
                throw;
            }
        }

        internal nint Handle { get; }

        public void Dispose()
        {
            try
            {
                if (hasAppId)
                    SetAppId(Handle, null);
            }
            finally
            {
                DestroyWindow(Handle);
            }
        }

        private static void SetAppId(nint window, string? appId)
        {
            Marshal.ThrowExceptionForHR(SHGetPropertyStoreForWindow(window, in StoreId, out var store));
            var value = appId is null ? default : new PropertyVariant
            {
                Type = WideString,
                Pointer = Marshal.StringToCoTaskMemUni(appId),
            };
            try
            {
                Marshal.ThrowExceptionForHR(store.SetValue(in AppIdKey, in value));
            }
            finally
            {
                Marshal.FreeCoTaskMem(value.Pointer);
                Marshal.ReleaseComObject(store);
            }
        }

        private delegate nint WindowProcedure(nint window, uint message, nint wParam, nint lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClass
        {
            public uint Style;
            public WindowProcedure Procedure;
            public int ClassExtra, WindowExtra;
            public nint Instance, Icon, Cursor, BackgroundBrush;
            public string? MenuName;
            public string Name;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid Format;
            public uint Id;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyVariant
        {
            public ushort Type, Reserved1, Reserved2, Reserved3;
            public nint Pointer, ExtraStorage;
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(in PropertyKey key, out PropertyVariant value);
            [PreserveSig] int SetValue(in PropertyKey key, in PropertyVariant value);
        }

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetPropertyStoreForWindow(nint window, in Guid interfaceId, out IPropertyStore store);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern nint GetModuleHandleW(string? name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern ushort RegisterClassW(ref WindowClass windowClass);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern nint CreateWindowExW(uint exStyle, string className, string title, int style, int x, int y,
            int width, int height, nint parent, nint menu, nint instance, nint parameter);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern nint DefWindowProcW(nint window, uint message, nint wParam, nint lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyWindow(nint window);
    }
}
