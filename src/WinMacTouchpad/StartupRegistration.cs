using Microsoft.Win32;

namespace WinMacTouchpad;

internal enum StartupRegistrationState
{
    Missing,
    Current,
    OtherCommand,
}

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WinMacTouchpad";

    internal static StartupRegistrationState Read(RegistryKey root, string executablePath)
    {
        using var key = root.OpenSubKey(RunKey);
        var value = key?.GetValue(ValueName);
        if (value is null)
            return StartupRegistrationState.Missing;

        return value is string command && string.Equals(command, CommandFor(executablePath), StringComparison.OrdinalIgnoreCase)
            ? StartupRegistrationState.Current
            : StartupRegistrationState.OtherCommand;
    }

    internal static void SetRegistered(RegistryKey root, string executablePath, bool registered)
    {
        if (registered)
        {
            using var key = root.CreateSubKey(RunKey);
            key.SetValue(ValueName, CommandFor(executablePath), RegistryValueKind.String);
            return;
        }

        using var existingKey = root.OpenSubKey(RunKey, writable: true);
        existingKey?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    private static string CommandFor(string executablePath) => $"\"{executablePath}\"";
}
