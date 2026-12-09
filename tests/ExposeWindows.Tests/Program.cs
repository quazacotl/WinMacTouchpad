using WinMacTouchpad;

internal static partial class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args is ["--foreground-focus"])
        {
            CheckForegroundInput();
            return;
        }

        using var main = Open("Основное окно");
        using var secondary = Open("Ещё одно окно");
        using var minimized = Open("Свёрнутое окно");
        using var offDesktop = Open("Другой рабочий стол");
        using var tool = Open("Служебное окно", isTool: true);
        using var dialog = Open("Диалог", owner: main);
        using var hidden = new ProbeForm { Text = "Скрытое окно" };
        var hiddenHandle = hidden.Handle;

        minimized.WindowState = FormWindowState.Minimized;
        Application.DoEvents();
        Require(WindowSetsNative.IsIconic(minimized.Handle), "Windows свернула проверочное окно.");

        var results = ExposeWindows.FindFor(dialog.Handle, window => window != offDesktop.Handle);
        var handles = results.Select(window => window.Handle).ToHashSet();
        Require(handles.SetEquals([main.Handle, secondary.Handle, minimized.Handle]),
            "Диалог открывает список основных окон. Служебные, скрытые и чужие рабочему столу окна исключены.");
        Require(!handles.Contains(hiddenHandle), "Скрытое окно отсутствует.");
        Require(results.Single(window => window.Handle == minimized.Handle).IsMinimized,
            "Свёрнутое окно отмечено в списке.");
        Require(results.Single(window => window.Handle == main.Handle).Title == main.Text,
            "В списке указан заголовок реального окна.");
        Require(results.All(window => window.ProcessId == (uint)Environment.ProcessId),
            "Все результаты относятся к процессу активного окна.");
        Require(!ExposeWindows.TryActivate(results[0] with { ProcessId = uint.MaxValue }),
            "Изменившийся владелец окна исключает восстановление.");
        Require(!ExposeWindows.TryActivate(new(0, "Закрытое окно", (uint)Environment.ProcessId, false)),
            "Недействительный дескриптор не активируется.");

        CheckHostedFrames(main.Handle, handles);
        Console.WriteLine("Проверены окна приложения, свёрнутые окна, фильтр рабочего стола и группировка размещённых окон.");
    }

    private static Form Open(string title, bool isTool = false, Form? owner = null)
    {
        var form = new ProbeForm
        {
            Text = title,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(70, 70, 280, 160),
            FormBorderStyle = isTool ? FormBorderStyle.FixedToolWindow : FormBorderStyle.Sizable,
            ShowInTaskbar = owner is null && !isTool
        };

        if (owner is null)
        {
            form.Show();
        }
        else
        {
            form.Show(owner);
        }

        return form;
    }

    private static void Require(bool condition, string message)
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
}
