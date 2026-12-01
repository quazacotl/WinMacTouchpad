using System.Runtime.InteropServices;
using WinMacTouchpad;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var main = Screen.PrimaryScreen ?? throw new InvalidOperationException("Основной монитор отсутствует.");
        var other = Screen.AllScreens.FirstOrDefault(screen => !screen.Primary);
        using var fullscreen = Open(main.Bounds, FormBorderStyle.None);
        using var covered = Open(main.Bounds, FormBorderStyle.None);
        using var regular = Open(main.Bounds, FormBorderStyle.Sizable);
        using var tool = Open(main.Bounds, FormBorderStyle.None, toolWindow: true);
        using var independent = other is null ? null : Open(other.Bounds, FormBorderStyle.None);

        regular.WindowState = FormWindowState.Maximized;
        Application.DoEvents();

        var monitor = MonitorFromPoint(main.Bounds.Location, 0);
        var matches = SpaceWindows.Find(monitor).ToList();
        Require(matches.Contains(fullscreen.Handle) && matches.Contains(covered.Handle),
            "Два полноэкранных окна находятся на основном дисплее.");
        Require(matches.IndexOf(covered.Handle) < matches.IndexOf(fullscreen.Handle),
            "Находится порядок окон от переднего плана к заднему.");
        Require(matches.Contains(regular.Handle), "Обычное развёрнутое окно распознаётся без F11.");
        Require(!matches.Contains(tool.Handle), "Служебное окно исключено.");

        if (other is not null && independent is not null)
        {
            Require(!matches.Contains(independent.Handle), "Чужой дисплей исключён.");
            var otherMatches = SpaceWindows.Find(MonitorFromPoint(other.Bounds.Location, 0));
            Require(otherMatches.Contains(independent.Handle) && !otherMatches.Contains(fullscreen.Handle),
                "Дополнительный дисплей имеет собственные окна.");
        }

        fullscreen.WindowState = FormWindowState.Minimized;
        covered.Bounds = main.WorkingArea with { Width = 400, Height = 300 };
        Application.DoEvents();
        matches = SpaceWindows.Find(monitor).ToList();
        Require(!matches.Contains(fullscreen.Handle), "Свёрнутое окно исключено.");
        Require(!matches.Contains(covered.Handle), "Окно после выхода из полноэкранного режима исключено.");

        Console.WriteLine(other is null
            ? "Проверка развёрнутых и полноэкранных окон на одном мониторе пройдена."
            : "Проверка развёрнутых и полноэкранных окон на двух мониторах пройдена.");
    }

    private static Form Open(Rectangle bounds, FormBorderStyle borderStyle, bool toolWindow = false)
    {
        var form = new ProbeForm(toolWindow)
        {
            Text = "WinMacTouchpad: проверка полноэкранного режима",
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = borderStyle,
            Bounds = bounds,
        };
        form.Show();
        Application.DoEvents();
        return form;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class ProbeForm(bool toolWindow) : Form
    {
        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                if (toolWindow)
                {
                    parameters.ExStyle |= 0x80; // WS_EX_TOOLWINDOW
                }

                return parameters;
            }
        }
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point, uint flags);
}
