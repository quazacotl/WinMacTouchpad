using System.Runtime.InteropServices;
using System.Text;
using static WinMacTouchpad.WindowSetsNative;

namespace WinMacTouchpad;

internal readonly record struct ExposeWindow(nint Handle, string Title, uint ProcessId, bool IsMinimized);

internal static class ExposeWindows
{
    private const string ApplicationFrameClass = "ApplicationFrameWindow";
    private const uint Root = 2;
    private const uint RootOwner = 3;
    private const uint Owner = 4;
    private const int Style = -16;
    private const int ExtendedStyle = -20;
    private const int Child = 0x40000000;
    private const int AppWindow = 0x00040000;
    private const int ToolWindow = 0x00000080;
    private const int NoActivate = 0x08000000;
    private const int ShowRestore = 9;
    private const ushort WideStringVariant = 31;
    private static readonly Guid PropertyStoreId = typeof(IPropertyStore).GUID;
    private static readonly PropertyKey AppUserModelIdKey = new()
    {
        Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
        Id = 5,
    };

    internal static IReadOnlyList<ExposeWindow> FindFor(nint foreground, Func<nint, bool> isOnCurrentDesktop)
    {
        var root = GetAncestor(foreground, Root);
        if (root == 0)
        {
            return [];
        }

        // Открытый диалог относится к окнам своего видимого владельца.
        var rootOwner = GetAncestor(root, RootOwner);
        var anchor = rootOwner != 0 && IsWindowVisible(rootOwner) ? rootOwner : root;
        var shell = GetShellWindow();
        var classBuffer = new StringBuilder(128);
        var anchorClass = ReadApplicationClass(anchor, shell, classBuffer);
        if (anchorClass is null ||
            GetWindowThreadProcessId(anchor, out var processId) == 0)
        {
            return [];
        }

        // ApplicationFrameHost размещает окна нескольких приложений в одном процессе.
        var hosted = anchorClass == ApplicationFrameClass;
        var appId = hosted ? ReadFrameAppId(anchor) : null;
        var titleBuffer = new StringBuilder(512);
        var matches = new List<ExposeWindow>();
        EnumWindows((window, _) =>
        {
            if ((!hosted || appId is not null || window == anchor) &&
                GetWindowThreadProcessId(window, out var ownerProcessId) != 0 &&
                (hosted || ownerProcessId == processId) &&
                IsWindowVisible(window) &&
                ReadApplicationClass(window, shell, classBuffer) is { } className &&
                BelongsToApplication(window, anchor, className, hosted, appId) &&
                TryDescribe(window, anchor, titleBuffer, ownerProcessId, out var candidate) &&
                isOnCurrentDesktop(window))
            {
                matches.Add(candidate);
            }

            return true;
        }, 0);

        return matches;
    }

    private static bool BelongsToApplication(nint window, nint anchor, string className, bool hosted, string? appId)
    {
        if (window == anchor)
            return true;

        var candidateHosted = className == ApplicationFrameClass;
        return candidateHosted == hosted && (!hosted || string.Equals(appId, ReadFrameAppId(window), StringComparison.Ordinal));
    }

    private static string? ReadFrameAppId(nint window)
    {
        if (SHGetPropertyStoreForWindow(window, in PropertyStoreId, out var store) < 0 || store is null)
            return null;

        PropertyVariant property = default;
        try
        {
            var result = store.GetValue(in AppUserModelIdKey, out property);
            var appId = result >= 0 && property.Type == WideStringVariant ? Marshal.PtrToStringUni(property.Pointer) : null;
            return string.IsNullOrWhiteSpace(appId) ? null : appId;
        }
        finally
        {
            PropVariantClear(ref property);
            Marshal.ReleaseComObject(store);
        }
    }

    internal static bool TryActivate(ExposeWindow window)
    {
        if (window.Handle == 0 || !IsWindowVisible(window.Handle) ||
            GetWindowThreadProcessId(window.Handle, out var processId) == 0 || processId != window.ProcessId)
        {
            return false;
        }

        var restoreRequested = IsIconic(window.Handle);
        if (restoreRequested && !ShowWindowAsync(window.Handle, ShowRestore))
        {
            return false;
        }

        if (!IsWindowEnabled(window.Handle))
        {
            var popup = GetLastActivePopup(window.Handle);
            if (popup != 0 && popup != window.Handle && IsWindowVisible(popup) &&
                IsWindowEnabled(popup) && GetWindowThreadProcessId(popup, out var popupProcessId) != 0 &&
                popupProcessId == processId)
            {
                return SetForegroundWindow(popup) || restoreRequested;
            }
        }

        return SetForegroundWindow(window.Handle) || restoreRequested;
    }

    private static bool TryDescribe(nint window, nint anchor, StringBuilder titleBuffer, uint processId, out ExposeWindow candidate)
    {
        candidate = default;
        if ((GetWindowLongW(window, Style) & Child) != 0)
        {
            return false;
        }

        var extendedStyle = GetWindowLongW(window, ExtendedStyle);
        var isAppWindow = (extendedStyle & AppWindow) != 0;
        if ((extendedStyle & (ToolWindow | NoActivate)) != 0 ||
            (GetWindow(window, Owner) != 0 && !isAppWindow))
        {
            return false;
        }

        var isMinimized = IsIconic(window);
        if (!isMinimized && IsWindowCloaked(window))
        {
            return false;
        }

        var title = GetWindowTextW(window, titleBuffer, titleBuffer.Capacity) > 0
            ? titleBuffer.ToString().Replace('\r', ' ').Replace('\n', ' ').Trim()
            : string.Empty;
        if (title.Length == 0 && window != anchor && !isAppWindow)
        {
            return false;
        }

        candidate = new ExposeWindow(window, title.Length == 0 ? UiText.Untitled : title, processId, isMinimized);
        return true;
    }

    private static string? ReadApplicationClass(nint window, nint shell, StringBuilder classBuffer)
    {
        if (window == shell || GetClassNameW(window, classBuffer, classBuffer.Capacity) <= 0)
            return null;

        var className = classBuffer.ToString();
        return className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "#32768" or "TaskListThumbnailWnd" or "MultitaskingViewFrame" ? null : className;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        internal Guid Format;
        internal uint Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyVariant
    {
        internal ushort Type, Reserved1, Reserved2, Reserved3;
        // Размер объединения PROPVARIANT включает два машинных слова.
        internal nint Pointer, ExtraStorage;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out PropertyVariant value);
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetPropertyStoreForWindow(nint window, in Guid interfaceId, out IPropertyStore? store);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int PropVariantClear(ref PropertyVariant value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetLastActivePopup(nint window);
}
