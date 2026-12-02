using System.Runtime.InteropServices;
using System.Text;
using static WinMacTouchpad.WindowSetsNative;

namespace WinMacTouchpad;

internal static class TaskView
{
    private static readonly Lazy<string?> WindowTitle = new(LoadWindowTitle);

    internal static nint FindForegroundWindow()
    {
        // XAML-окно обзора может уже получить фокус во время анимации открытия.
        var foreground = GetForegroundWindow();
        if (foreground == 0 || GetWindowThreadProcessId(foreground, out var owner) == 0 ||
            GetWindowThreadProcessId(GetShellWindow(), out var shell) == 0 || owner != shell)
            return 0;

        var text = new StringBuilder(256);
        if (GetClassNameW(foreground, text, text.Capacity) == 0)
            return 0;

        var windowClass = text.ToString();
        if (windowClass == "MultitaskingViewFrame")
            return foreground;

        // Explorer использует общий класс XAML для нескольких панелей.
        if (windowClass != "XamlExplorerHostIslandWindow" || WindowTitle.Value is not { } title)
            return 0;

        text.Clear();
        return GetWindowTextW(foreground, text, text.Capacity) > 0 && text.ToString() == title ? foreground : 0;
    }

    private static string? LoadWindowTitle()
    {
        var title = new StringBuilder(256);
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        const int taskViewTitle = 900;
        return SHLoadIndirectString($"@{explorer},-{taskViewTitle}", title, (uint)title.Capacity, 0) == 0
            ? title.ToString()
            : null;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHLoadIndirectString(string source, StringBuilder output, uint length, nint reserved);
}
