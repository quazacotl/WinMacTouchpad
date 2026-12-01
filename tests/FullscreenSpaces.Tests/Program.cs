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
        EnsureDisplayFree(main);
        if (other is not null)
        {
            EnsureDisplayFree(other);
        }

        VerifyOrderAndBase(main);
        VerifyFullscreenExitAndManualMinimize(main);
        if (other is not null)
        {
            VerifyIndependentDisplays(main, other);
        }
        else
        {
            Console.WriteLine("Второй монитор отсутствует. Проверка разделения пропущена.");
        }
    }

    private static void VerifyOrderAndBase(Screen screen)
    {
        using var ordinary = Open(screen, "Обычное окно");
        using var maximized = Open(screen, "Развёрнутое окно", maximized: true);
        Expect(IsZoomed(maximized.Handle), "Развёрнутое окно должно быть в состоянии Windows Maximized.");

        using var earlier = Open(screen, "Первое полноэкранное окно", fullscreen: true);
        using var later = Open(screen, "Второе полноэкранное окно", fullscreen: true);
        Expect(SetWindowPos(later.Handle, 0, 0, 0, 0, 0, 0x0013), "Второе окно должно быть выше первого.");
        using var spaces = new WindowSets();

        Switch(spaces, screen, -1);
        WaitFor(() => !IsIconic(earlier.Handle) && IsIconic(later.Handle),
            "Смахивание вправо из второго полноэкранного пространства показывает первое.");
        Switch(spaces, screen, -1);
        WaitFor(() => IsIconic(earlier.Handle) && IsIconic(later.Handle),
            "Смахивание вправо из первого пространства показывает базовый экран.");
        Expect(!IsIconic(ordinary.Handle) && !IsIconic(maximized.Handle) && IsZoomed(maximized.Handle),
            "Обычное и развёрнутое окна остаются на базовом экране.");

        Switch(spaces, screen, -1);
        Expect(IsIconic(earlier.Handle) && IsIconic(later.Handle),
            "С базового экрана смахивание вправо не перескакивает в последний слот.");
        Switch(spaces, screen, +1);
        WaitFor(() => !IsIconic(earlier.Handle) && IsIconic(later.Handle),
            "Смахивание влево с базового экрана показывает первое полноэкранное пространство.");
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

    private static void VerifyFullscreenExitAndManualMinimize(Screen screen)
    {
        using var formerFullscreen = Open(screen, "Выход из полноэкранного режима", fullscreen: true);
        using var minimized = Open(screen, "Ручное сворачивание", fullscreen: true);
        using var spaces = new WindowSets();

        // Перед ручным сворачиванием утилита уже видела оба окна.
        Switch(spaces, screen, +1);
        Expect(!IsIconic(minimized.Handle), "Верхнее полноэкранное окно остаётся видимым на границе списка.");
        ShowWindow(minimized.Handle, 7); // SW_SHOWMINNOACTIVE
        WaitFor(() => IsIconic(minimized.Handle), "Ручное сворачивание полноэкранного окна.");
        Switch(spaces, screen, +1);
        WaitFor(() => !IsIconic(formerFullscreen.Handle), "Осталось одно полноэкранное пространство.");

        formerFullscreen.FormBorderStyle = FormBorderStyle.Sizable;
        formerFullscreen.Bounds = OrdinaryBounds(screen);
        Application.DoEvents();
        Switch(spaces, screen, -1);
        Switch(spaces, screen, +1);
        Expect(!IsIconic(formerFullscreen.Handle), "Окно после выхода из полноэкранного режима остаётся на базовом экране.");
        Expect(IsIconic(minimized.Handle), "Ручное сворачивание не отменяется свайпом.");
        spaces.RestoreAll();
        Application.DoEvents();
        Expect(IsIconic(minimized.Handle), "Команда общего восстановления сохраняет ручное сворачивание.");
        Console.WriteLine("PASS выход из полноэкранного режима и ручное сворачивание");
    }

    private static void VerifyIndependentDisplays(Screen main, Screen other)
    {
        using var first = Open(main, "Полноэкранное окно основного монитора", fullscreen: true);
        using var second = Open(other, "Полноэкранное окно второго монитора", fullscreen: true);
        using (var spaces = new WindowSets())
        {
            Switch(spaces, main, -1);
            WaitFor(() => IsIconic(first.Handle), "На основном мониторе показан базовый экран.");
            Expect(!IsIconic(second.Handle), "Смахивание на основном мониторе не изменяет окно второго.");

            Switch(spaces, other, -1);
            WaitFor(() => IsIconic(second.Handle), "На втором мониторе независимо показан базовый экран.");
            Switch(spaces, main, +1);
            WaitFor(() => !IsIconic(first.Handle), "Первый монитор вернулся в своё полноэкранное пространство.");
            Expect(IsIconic(second.Handle), "На втором мониторе остаётся базовый экран.");
        }

        WaitFor(() => !IsIconic(second.Handle), "Выход из утилиты восстанавливает окно второго монитора.");
        Console.WriteLine("PASS независимое переключение двух мониторов и восстановление при выходе");
    }

    private static void EnsureDisplayFree(Screen screen)
    {
        var monitor = WindowSetsNative.MonitorFromPoint(Center(screen), 0);
        Expect(FullscreenWindows.Find(monitor).Count == 0,
            "Перед запуском проверки закрой полноэкранные окна на проверяемых мониторах.");
    }

    private static void Switch(WindowSets spaces, Screen screen, int direction)
    {
        var error = spaces.SwitchFullscreenAtPoint(Center(screen), direction);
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
