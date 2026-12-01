namespace WinMacTouchpad;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(initiallyOwned: true, "WinMacTouchpad.Tray", out var isFirstInstance);
        if (!isFirstInstance)
        {
            return;
        }

        using var tray = new TrayContext();
        Application.Run(tray);
    }
}
