using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace WinMacTouchpad.Input;

internal readonly record struct WindowsGestureStatus(IReadOnlyList<string> Conflicts, IReadOnlyList<string> Unverified);

internal static class WindowsGestureSettings
{
    private const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
    private const int CustomSwipes = 0xffff;
    private static readonly (string Key, string Label)[] Directions =
        [("Left", "←"), ("Right", "→"), ("Up", "↑"), ("Down", "↓")];

    [SupportedOSPlatform("windows")]
    internal static WindowsGestureStatus Read()
    {
        try
        {
            using var settings = Registry.CurrentUser.OpenSubKey(RegistryPath, writable: false);
            return Inspect(name => settings?.GetValue(name) is int value ? value : null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return Inspect(_ => null);
        }
    }

    internal static WindowsGestureStatus Inspect(Func<string, int?> read)
    {
        var conflicts = new List<string>();
        var unverified = new List<string>();
        InspectSwipes("ThreeFinger", "тремя пальцами", read, conflicts, unverified);
        InspectSwipes("FourFinger", "четырьмя пальцами", read, conflicts, unverified);
        return new(conflicts, unverified);
    }

    private static void InspectSwipes(string prefix, string fingers, Func<string, int?> read,
        List<string> conflicts, List<string> unverified)
    {
        var label = $"свайпы {fingers}";
        switch (read(prefix + "SlideEnabled"))
        {
            case 0:
                // Windows хранит прежние назначения даже после отключения группы.
                return;
            case 1 or 2 or 3:
                conflicts.Add(label);
                return;
            case CustomSwipes:
                break;
            default:
                unverified.Add(label);
                return;
        }

        // Для отдельных действий Windows не документирует значения назначения.
        var unknown = new List<string>();
        foreach (var (key, direction) in Directions)
        {
            if (read(prefix + key) is not 0)
                unknown.Add(direction);
        }

        if (unknown.Count > 0)
            unverified.Add($"{label} {string.Concat(unknown)}");
    }
}
