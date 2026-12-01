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
        VerifyForegroundBaseWindow(main, other);
        VerifyBoundaryDoesNotTouchWindows(main);
        VerifyOrderAndBase(main);
        VerifyUnmaximizeAndManualMinimize(main);
        if (other is not null)
        {
            VerifyIndependentDisplays(main, other);
        }
        else
        {
            Console.WriteLine("Второй монитор отсутствует. Проверка разделения пропущена.");
        }
    }

    private static void VerifyForegroundBaseWindow(Screen screen, Screen? other)
    {
        using var dedicated = Open(screen, "Развёрнутое окно за базовым", maximized: true);
        using var manuallyMinimized = Open(screen, "Обычное окно, свёрнутое вручную");
        ShowWindow(manuallyMinimized.Handle, 7); // SW_SHOWMINNOACTIVE
        WaitFor(() => IsIconic(manuallyMinimized.Handle), "Обычное окно свёрнуто вручную.");

        using var baseWindow = Open(screen, "Второе окно базового экрана");
        using var ordinary = Open(screen, "Обычное окно перед развёрнутым");
        using var otherWindow = other is null ? null : Open(other, "Обычное окно на другом дисплее");
        Expect(SetWindowPos(ordinary.Handle, 0, 0, 0, 0, 0, 0x0013) &&
            IsAbove(ordinary.Handle, dedicated.Handle) && IsAbove(ordinary.Handle, baseWindow.Handle),
            "Обычное окно находится поверх развёрнутого перед свайпом.");
        using var spaces = CreateTestSpaces();

        Switch(spaces, screen, +1);
        WaitFor(() => IsIconic(ordinary.Handle) && IsIconic(baseWindow.Handle) &&
            !IsIconic(dedicated.Handle) && IsZoomed(dedicated.Handle),
            "Переход из базового экрана к развёрнутому окну сворачивает обычное окно.");
        Expect(otherWindow is null || !IsIconic(otherWindow.Handle),
            "Обычное окно другого монитора не сворачивается.");

        Switch(spaces, screen, -1);
        WaitFor(() => !IsIconic(ordinary.Handle) && !IsIconic(baseWindow.Handle) && IsIconic(dedicated.Handle),
            "Обратный свайп возвращает обычное окно и сворачивает развёрнутое.");
        Expect(IsAbove(ordinary.Handle, baseWindow.Handle), "Обычные окна возвращаются в прежнем порядке.");
        Expect(IsIconic(manuallyMinimized.Handle), "Окно, свёрнутое вручную, не восстанавливается.");

        Switch(spaces, screen, +1);
        WaitFor(() => IsIconic(ordinary.Handle) && IsIconic(baseWindow.Handle) && !IsIconic(dedicated.Handle),
            "Повторный свайп показывает развёрнутое пространство.");
        dedicated.Close();
        WaitFor(() => !IsIconic(ordinary.Handle) && !IsIconic(baseWindow.Handle),
            "Когда выбранное развёрнутое окно закрывается, базовый экран восстанавливается сам.");
        Expect(IsIconic(manuallyMinimized.Handle) && (otherWindow is null || !IsIconic(otherWindow.Handle)),
            "Восстановление затрагивает только окна, свёрнутые утилитой на выбранном мониторе.");
        Console.WriteLine("PASS обычное окно остаётся на базовом экране своего монитора");
    }

    private static void VerifyBoundaryDoesNotTouchWindows(Screen screen)
    {
        using var earlier = Open(screen, "Окно за крайним пространством", maximized: true);
        using var later = Open(screen, "Крайнее пространство", fullscreen: true);
        Expect(SetWindowPos(later.Handle, 0, 0, 0, 0, 0, 0x0013), "Крайнее окно находится поверх первого.");
        using var spaces = CreateTestSpaces();

        Switch(spaces, screen, +1);
        Expect(!IsIconic(earlier.Handle) && !IsIconic(later.Handle),
            "Свайп за границу списка не меняет состояние окон.");
        Console.WriteLine("PASS свайп за границу не трогает окна");
    }

    private static void VerifyOrderAndBase(Screen screen)
    {
        using var ordinary = Open(screen, "Обычное окно");
        using var earlier = Open(screen, "Окно, развёрнутое кнопкой", maximized: true);
        Expect(IsZoomed(earlier.Handle), "Первое окно имеет состояние Windows Maximized.");
        using var later = Open(screen, "Второе полноэкранное окно", fullscreen: true);
        Expect(SetWindowPos(later.Handle, 0, 0, 0, 0, 0, 0x0013), "Второе окно должно быть выше первого.");
        using var spaces = CreateTestSpaces();

        Switch(spaces, screen, -1);
        WaitFor(() => !IsIconic(earlier.Handle) && IsZoomed(earlier.Handle) &&
            IsIconic(later.Handle) && IsIconic(ordinary.Handle),
            "Смахивание вправо из второго полноэкранного пространства показывает только первое.");
        Switch(spaces, screen, -1);
        WaitFor(() => IsIconic(earlier.Handle) && IsIconic(later.Handle) && !IsIconic(ordinary.Handle),
            "Смахивание вправо из первого пространства показывает базовый экран с обычным окном.");

        Switch(spaces, screen, -1);
        Expect(IsIconic(earlier.Handle) && IsIconic(later.Handle),
            "С базового экрана смахивание вправо не перескакивает в последний слот.");
        Expect(SetWindowPos(ordinary.Handle, 0, 0, 0, 0, 0, 0x0013), "Обычное окно находится сверху на базовом экране.");
        Switch(spaces, screen, +1);
        WaitFor(() => !IsIconic(earlier.Handle) && IsZoomed(earlier.Handle) &&
            IsIconic(later.Handle) && IsIconic(ordinary.Handle),
            "Смахивание влево с базового экрана показывает только первое пространство.");
        Switch(spaces, screen, +1);
        WaitFor(() => IsIconic(earlier.Handle) && !IsIconic(later.Handle),
            "Следующее смахивание влево показывает второе пространство.");
        Switch(spaces, screen, +1);
        Expect(IsIconic(earlier.Handle) && !IsIconic(later.Handle),
            "С последнего пространства смахивание влево не перескакивает на базовый экран.");

        later.Close();
        Switch(spaces, screen, +1);
        WaitFor(() => !IsIconic(earlier.Handle), "Закрытое пространство удаляется из списка.");
        Console.WriteLine("PASS порядок полноэкранных пространств и базовый экран");
    }

    private static void VerifyUnmaximizeAndManualMinimize(Screen screen)
    {
        using var restoredWindow = Open(screen, "Выход из развёрнутого режима", maximized: true);
        using var minimized = Open(screen, "Ручное сворачивание", fullscreen: true);
        using var spaces = CreateTestSpaces();

        // Перед ручным сворачиванием утилита уже видела оба окна.
        Switch(spaces, screen, +1);
        Expect(!IsIconic(minimized.Handle), "Верхнее полноэкранное окно остаётся видимым на границе списка.");
        ShowWindow(minimized.Handle, 7); // SW_SHOWMINNOACTIVE
        WaitFor(() => IsIconic(minimized.Handle), "Ручное сворачивание полноэкранного окна.");
        Switch(spaces, screen, +1);
        WaitFor(() => !IsIconic(restoredWindow.Handle), "Осталось одно полноэкранное пространство.");

        ShowWindow(restoredWindow.Handle, 9); // SW_RESTORE
        restoredWindow.Bounds = OrdinaryBounds(screen);
        Application.DoEvents();
        Switch(spaces, screen, -1);
        Switch(spaces, screen, +1);
        Expect(!IsIconic(restoredWindow.Handle), "Окно после возврата к обычному размеру остаётся на базовом экране.");
        Expect(IsIconic(minimized.Handle), "Ручное сворачивание не отменяется свайпом.");
        spaces.RestoreAll();
        Application.DoEvents();
        Expect(IsIconic(minimized.Handle), "Команда общего восстановления сохраняет ручное сворачивание.");
        Console.WriteLine("PASS возврат к обычному размеру и ручное сворачивание");
    }

    private static void VerifyIndependentDisplays(Screen main, Screen other)
    {
        using var first = Open(main, "Развёрнутое окно основного монитора", maximized: true);
        using var second = Open(other, "Развёрнутое окно второго монитора", maximized: true);
        using (var spaces = CreateTestSpaces())
        {
            Switch(spaces, main, -1);
            WaitFor(() => IsIconic(first.Handle), "На основном мониторе показан базовый экран.");
            Expect(!IsIconic(second.Handle), "Смахивание на основном мониторе не изменяет окно второго.");

            Switch(spaces, other, -1);
            WaitFor(() => IsIconic(second.Handle), "На втором мониторе независимо показан базовый экран.");
            Switch(spaces, main, +1);
            WaitFor(() => !IsIconic(first.Handle) && IsZoomed(first.Handle), "Первый монитор вернулся к развёрнутому окну.");
            Expect(IsIconic(second.Handle), "На втором мониторе остаётся базовый экран.");
        }

        WaitFor(() => !IsIconic(second.Handle) && IsZoomed(second.Handle), "Выход восстанавливает развёрнутое окно второго монитора.");
        Console.WriteLine("PASS независимое переключение двух мониторов и восстановление при выходе");
    }

    // Используем настоящий детектор, но переключаем только окна этого тестового процесса.
    private static WindowSets CreateTestSpaces() =>
        new(monitor => SpaceWindows.Find(monitor).Where(window => IsTestWindow(window.Handle)).ToArray());

    private static bool IsTestWindow(nint window)
    {
        WindowSetsNative.GetWindowThreadProcessId(window, out var process);
        return process == Environment.ProcessId;
    }

    private static void Switch(WindowSets spaces, Screen screen, int direction)
    {
        var error = spaces.SwitchSpaceAtPoint(Center(screen), direction);
        Expect(error is null, error ?? string.Empty);
        Application.DoEvents();
    }

    private static ProbeForm Open(Screen screen, string title, bool fullscreen = false, bool maximized = false)
    {
        var form = new ProbeForm
        {
            Text = $"WinMacTouchpad: {title}",
            StartPosition = FormStartPosition.Manual,
            AutoScaleMode = AutoScaleMode.None,
            FormBorderStyle = fullscreen ? FormBorderStyle.None : FormBorderStyle.Sizable,
            Bounds = fullscreen ? screen.Bounds : OrdinaryBounds(screen),
            WindowState = maximized ? FormWindowState.Maximized : FormWindowState.Normal
        };
        try
        {
            form.Show();
            var desktops = WindowSetsNative.CreateDesktopManager() ?? throw new InvalidOperationException();
            WaitFor(() => desktops.IsWindowOnCurrentVirtualDesktop(form.Handle, out var current) == 0 && current,
                "Тестовое окно зарегистрировано на текущем рабочем столе.");
            return form;
        }
        catch
        {
            form.Dispose();
            throw;
        }
    }

    private static bool IsAbove(nint candidate, nint other)
    {
        const uint previousInZOrder = 3;
        for (var window = WindowSetsNative.GetWindow(other, previousInZOrder);
             window != 0;
             window = WindowSetsNative.GetWindow(window, previousInZOrder))
        {
            if (window == candidate)
            {
                return true;
            }
        }

        return false;
    }

    private static Rectangle OrdinaryBounds(Screen screen) =>
        new(screen.WorkingArea.X + 32, screen.WorkingArea.Y + 32, 240, 150);

    private static Point Center(Screen screen) =>
        new(screen.Bounds.X + screen.Bounds.Width / 2, screen.Bounds.Y + screen.Bounds.Height / 2);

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
        while (elapsed.ElapsedMilliseconds < 2000);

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
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint window, int command);
}
