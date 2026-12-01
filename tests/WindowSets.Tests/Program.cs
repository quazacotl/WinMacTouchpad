using System.Diagnostics;
using System.Runtime.InteropServices;
using WinMacTouchpad;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        ApplicationConfiguration.Initialize();

        var main = Screen.PrimaryScreen ?? throw new InvalidOperationException("Основной монитор отсутствует.");
        var other = Screen.AllScreens.FirstOrDefault(screen => !screen.Primary);
        using var first = Open(main, 0, "WinMacTouchpad: набор 1");
        using var second = Open(main, 1, "WinMacTouchpad: набор 2");
        using var manuallyMinimized = Open(main, 2, "WinMacTouchpad: ручное сворачивание");
        using var independent = other is null ? null : Open(other, 0, "WinMacTouchpad: другой монитор");
        using var sets = new WindowSets();

        var firstPoint = first.Location;
        Expect(sets.TryAssignWindow(first.Handle, 0), "Назначение окна набору 1.");
        Expect(sets.TryAssignWindow(second.Handle, 1), "Назначение окна набору 2.");
        Expect(sets.TryAssignWindow(manuallyMinimized.Handle, 0), "Назначение окна для ручного сворачивания.");
        if (independent is not null)
        {
            Expect(sets.TryAssignWindow(independent.Handle, 0), "Назначение окна на другом мониторе.");
        }

        WaitFor(() => IsIconic(second.Handle), "Окно неактивного набора сворачивается при назначении.");
        manuallyMinimized.WindowState = FormWindowState.Minimized;
        WaitFor(() => IsIconic(manuallyMinimized.Handle), "Ручное сворачивание окна.");

        sets.SwitchAtPoint(firstPoint, +1);
        WaitFor(() => IsIconic(first.Handle) && !IsIconic(second.Handle), "Свайп влево показывает набор 2.");
        Expect(independent is null || !IsIconic(independent.Handle), "Первый монитор не меняет окна второго.");

        if (independent is not null)
        {
            sets.SwitchAtPoint(independent.Location, +1);
            WaitFor(() => IsIconic(independent.Handle), "Второй монитор переключается независимо.");
            Expect(IsIconic(first.Handle) && !IsIconic(second.Handle), "Второй монитор не меняет окна первого.");
        }

        sets.SwitchAtPoint(firstPoint, -1);
        WaitFor(() => !IsIconic(first.Handle) && IsIconic(second.Handle), "Свайп вправо показывает набор 1.");
        Expect(IsIconic(manuallyMinimized.Handle), "Переключение не поднимает окно, свёрнутое вручную.");

        ShowWindow(second.Handle, 4);
        WaitFor(() => !IsIconic(second.Handle), "Пользователь открывает ранее свёрнутое окно.");
        second.WindowState = FormWindowState.Minimized;
        WaitFor(() => IsIconic(second.Handle), "Пользователь снова сворачивает окно.");

        sets.RestoreAll();
        WaitFor(() => independent is null || !IsIconic(independent.Handle), "Восстанавливаются окна обоих мониторов.");
        Expect(IsIconic(manuallyMinimized.Handle) && IsIconic(second.Handle),
            "Общее восстановление оставляет в покое оба окна, свёрнутых вручную.");

        sets.SwitchAtPoint(firstPoint, +1);
        sets.SwitchAtPoint(firstPoint, -1);
        sets.SwitchAtPoint(firstPoint, +1);
        WaitFor(() => IsIconic(first.Handle), "Последний из быстрых свайпов");
        sets.RestoreAll();
        WaitFor(() => !IsIconic(first.Handle), "Восстановление после быстрых свайпов.");

        VerifyQueuedRestore(main);
        VerifyMaximizedWindow(other ?? main);
        Console.WriteLine(other is null
            ? "Проверки на одном мониторе пройдены."
            : "Проверки независимого переключения на двух мониторах пройдены.");
    }

    private static void VerifyMaximizedWindow(Screen screen)
    {
        using var form = Open(screen, 3, "WinMacTouchpad: развёрнутое окно");
        var point = form.Location;
        var desktops = WindowSetsNative.CreateDesktopManager() ?? throw new InvalidOperationException();
        WaitFor(() => desktops.IsWindowOnCurrentVirtualDesktop(form.Handle, out var current) == 0 && current,
            "Развёртываемое окно зарегистрировано на рабочем столе.");
        ShowWindow(form.Handle, 3);
        WaitFor(() => IsZoomed(form.Handle), "Проверочное окно развёрнуто.");

        using var sets = new WindowSets();
        Expect(sets.TryAssignWindow(form.Handle, 1), "Назначено развёрнутое окно.");
        WaitFor(() => IsIconic(form.Handle), "Развёрнутое окно свёрнуто при назначении.");
        sets.SwitchAtPoint(point, +1);
        WaitFor(() => !IsIconic(form.Handle) && IsZoomed(form.Handle), "Восстановлен развёрнутый вид окна.");
    }
    private static void VerifyQueuedRestore(Screen screen)
    {
        using var created = new ManualResetEventSlim();
        using var paused = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        using var processed = new ManualResetEventSlim();

        ProbeForm? window = null;
        Point point = default;
        Exception? windowFailure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = Open(screen, 3, "WinMacTouchpad: медленное окно");
                window = form;
                point = form.Location;
                created.Set();
                Application.Run(form);
            }
            catch (Exception exception)
            {
                windowFailure = exception;
                created.Set();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        Expect(created.Wait(2000), "Окно создано в отдельном потоке.");
        var probe = window ?? throw new InvalidOperationException("Не удалось создать окно проверки.", windowFailure);
        var handle = probe.Handle;
        try
        {
            probe.BeginInvoke(() =>
            {
                paused.Set();
                resume.Wait(2500);
            });
            Expect(paused.Wait(1000), "Обработка команд окна приостановлена.");

            using (var sets = new WindowSets())
            {
                Expect(sets.TryAssignWindow(handle, 1), "Назначение окна, которое пока не обработало команду.");
                sets.SwitchAtPoint(point, +1);
                sets.SwitchAtPoint(point, -1);
                Expect(!IsIconic(handle), "Сворачивание остаётся в очереди до выхода окна из паузы.");
            }

            // Выход из утилиты произошёл до первого фактического сворачивания.
            resume.Set();
            probe.BeginInvoke(() => processed.Set());
            Expect(processed.Wait(2000) && !IsIconic(handle),
                "При выходе восстановление помещается после команды сворачивания.");
        }
        finally
        {
            resume.Set();
            probe.BeginInvoke(probe.Close);
            Expect(thread.Join(2000), "Окно отдельного потока закрыто.");
        }
    }

    private static ProbeForm Open(Screen screen, int slot, string title)
    {
        var form = new ProbeForm
        {
            Text = title,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(screen.WorkingArea.X + 32 + slot * 216, screen.WorkingArea.Y + 32, 200, 125)
        };
        form.Show();
        Application.DoEvents();
        return form;
    }

    private static void WaitFor(Func<bool> condition, string message)
    {
        var elapsed = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            if (condition())
            {
                return;
            }

            Thread.Sleep(10);
        }
        while (elapsed.ElapsedMilliseconds < 1500);

        Expect(false, message);
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class ProbeForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(nint hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint hWnd, int command);
}
