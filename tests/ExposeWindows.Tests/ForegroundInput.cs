using System.Runtime.InteropServices;
using WinMacTouchpad;

internal static partial class Program
{
    private static void CheckForegroundInput()
    {
        using var hotkeys = new GlobalHotkeys();
        var foreground = WindowSetsNative.GetForegroundWindow();
        Require(foreground != 0, "Для проверки нужно активное окно Windows.");
        Require(RegisterHotKey(0, (int)Keys.F24, 0, (uint)Keys.F24), "Тест должен занять F24.");
        try
        {
            Require(RequestFocus(hotkeys, foreground, acceptFocus: true) == (true, false),
                "Запрос передаёт фокус, даже когда F24 занята.");
            Require(RequestFocus(hotkeys, foreground, acceptFocus: false) == (true, true),
                "Отказ окна принять фокус завершает запрос с ошибкой.");

            Require(RegisterHotKey(0, (int)Keys.F23, 0, (uint)Keys.F23), "Тест должен занять F23.");
            try
            {
                Require(RequestFocus(hotkeys, foreground, acceptFocus: true) == (false, true),
                    "Если обе клавиши заняты, запрос сообщает об ошибке.");
            }
            finally
            {
                UnregisterHotKey(0, (int)Keys.F23);
            }
        }
        finally
        {
            UnregisterHotKey(0, (int)Keys.F24);
        }

        Console.WriteLine("Проверены обход занятой F24 и обработка ошибок передачи фокуса.");
    }

    private static (bool Attempted, bool Failed) RequestFocus(GlobalHotkeys hotkeys, nint foreground, bool acceptFocus)
    {
        var attempted = false;
        var failed = false;
        hotkeys.RequestForegroundInput(foreground, () =>
        {
            attempted = true;
            return acceptFocus;
        }, () => failed = true);

        var deadline = Environment.TickCount64 + 1500;
        while (!failed && !(attempted && acceptFocus) && Environment.TickCount64 < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }

        return (attempted, failed);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
