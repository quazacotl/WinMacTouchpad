using Microsoft.Win32;
using WinMacTouchpad;

const string runPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
const string valueName = "WinMacTouchpad";
const string executable = @"C:\Program Files\WinMacTouchpad\WinMacTouchpad.exe";
const string oldExecutable = @"""C:\Old Location\WinMacTouchpad.exe""";
const string currentCommand = @"""C:\Program Files\WinMacTouchpad\WinMacTouchpad.exe""";

var scratchPath = $@"Software\WinMacTouchpad.StartupTest.{Guid.NewGuid():N}";
try
{
    using var scratch = Registry.CurrentUser.CreateSubKey(scratchPath);
    Expect(StartupRegistration.Read(scratch, executable) == StartupRegistrationState.Missing,
        "Отсутствующая запись автозапуска.");

    using var run = scratch.CreateSubKey(runPath);
    run.SetValue(valueName, oldExecutable);
    run.SetValue("AnotherApp", "untouched");
    Expect(StartupRegistration.Read(scratch, executable) == StartupRegistrationState.OtherCommand,
        "Старый путь не считается регистрацией текущей копии.");

    StartupRegistration.SetRegistered(scratch, executable, registered: true);
    Expect((string?)run.GetValue(valueName) == currentCommand, "Старый путь заменён командой с текущим EXE.");
    Expect(StartupRegistration.Read(scratch, executable.ToLowerInvariant()) == StartupRegistrationState.Current,
        "Регистр букв не меняет распознавание пути Windows.");

    StartupRegistration.SetRegistered(scratch, executable, registered: false);
    Expect(StartupRegistration.Read(scratch, executable) == StartupRegistrationState.Missing,
        "Удалена только регистрация WinMacTouchpad.");
    Expect((string?)run.GetValue("AnotherApp") == "untouched", "Чужая запись автозапуска сохранена.");
}
finally
{
    Registry.CurrentUser.DeleteSubKeyTree(scratchPath, throwOnMissingSubKey: false);
}

Console.WriteLine("Проверки регистрации автозапуска пройдены в отдельном разделе реестра.");

static void Expect(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
