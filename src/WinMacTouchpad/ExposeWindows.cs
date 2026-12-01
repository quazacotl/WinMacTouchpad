using System.Runtime.InteropServices;
using System.Text;
using static WinMacTouchpad.WindowSetsNative;

namespace WinMacTouchpad;

internal readonly record struct ExposeWindow(nint Handle, string Title, uint ProcessId, bool IsMinimized);

internal static class ExposeWindows
{
    private const uint Root = 2;
    private const uint RootOwner = 3;
    private const uint Owner = 4;
    private const int Style = -16;
    private const int ExtendedStyle = -20;
    private const int Child = 0x40000000;
    private const int AppWindow = 0x00040000;
    private const int ToolWindow = 0x00000080;
    private const int NoActivate = 0x08000000;
    private const int Cloaked = 14;
    private const int ShowRestore = 9;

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
        var className = new StringBuilder(128);
        if (!TryReadApplicationClass(anchor, shell, className) ||
            GetWindowThreadProcessId(anchor, out var processId) == 0)
        {
            return [];
        }

        // ApplicationFrameHost размещает окна нескольких приложений в одном процессе.
        var isolatedFrame = className.ToString() == "ApplicationFrameWindow";
        var titleBuffer = new StringBuilder(512);
        var matches = new List<ExposeWindow>();
        EnumWindows((window, _) =>
        {
            if ((!isolatedFrame || window == anchor) &&
                GetWindowThreadProcessId(window, out var ownerProcessId) != 0 &&
                ownerProcessId == processId &&
                TryDescribe(window, anchor, shell, className, titleBuffer, processId, out var candidate) &&
                isOnCurrentDesktop(window))
            {
                matches.Add(candidate);
            }

            return true;
        }, 0);

        return matches;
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

    private static bool TryDescribe(nint window, nint anchor, nint shell, StringBuilder className,
        StringBuilder titleBuffer, uint processId, out ExposeWindow candidate)
    {
        candidate = default;
        if (!IsWindowVisible(window) || (GetWindowLongW(window, Style) & Child) != 0)
        {
            return false;
        }

        var extendedStyle = GetWindowLongW(window, ExtendedStyle);
        var isAppWindow = (extendedStyle & AppWindow) != 0;
        if ((extendedStyle & (ToolWindow | NoActivate)) != 0 ||
            (GetWindow(window, Owner) != 0 && !isAppWindow) ||
            !TryReadApplicationClass(window, shell, className))
        {
            return false;
        }

        var isMinimized = IsIconic(window);
        if (!isMinimized && GetCloaked(window, Cloaked, out var cloaked, sizeof(uint)) == 0 && cloaked != 0)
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

        candidate = new ExposeWindow(window, title.Length == 0 ? "Без названия" : title, processId, isMinimized);
        return true;
    }

    private static bool TryReadApplicationClass(nint window, nint shell, StringBuilder className) =>
        window != shell &&
        GetClassNameW(window, className, className.Capacity) > 0 &&
        className.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "#32768" or "TaskListThumbnailWnd" or "MultitaskingViewFrame");

    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool EnumWindowProcedure(nint window, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowProcedure callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint window, StringBuilder className, int length);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetWindowTextW(nint window, StringBuilder title, int length);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetLastActivePopup(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute", ExactSpelling = true)]
    private static extern int GetCloaked(nint window, int attribute, out uint value, int size);
}
