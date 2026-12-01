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
        var normalBounds = OrdinaryBounds(main);
        using var fullscreen = Open(main.Bounds, FormBorderStyle.None);
        using var covered = Open(main.Bounds, FormBorderStyle.None);
        using var regular = Open(normalBounds, FormBorderStyle.Sizable);
        using var ordinary = Open(normalBounds, FormBorderStyle.Sizable);
        using var tool = Open(main.Bounds, FormBorderStyle.None, toolWindow: true);
        using var pinned = Open(normalBounds, FormBorderStyle.Sizable, topmost: true);
        using var fixedWindow = Open(normalBounds, FormBorderStyle.Sizable, minimizeBox: false);
        using var owned = Open(normalBounds, FormBorderStyle.Sizable, owner: ordinary);
        using var independent = other is null ? null : Open(OrdinaryBounds(other), FormBorderStyle.Sizable);

        using var crossing = other is not null && CrossingBounds(main.Bounds, other.Bounds) is { } overlap
            ? Open(overlap, FormBorderStyle.Sizable)
            : null;

        regular.WindowState = FormWindowState.Maximized;
        // Помещаем обычное окно перед развёрнутыми, как в сценарии переключения с базового экрана.
        Require(SetWindowPos(ordinary.Handle, 0, 0, 0, 0, 0, 0x0013), "Обычное окно поднято без активации.");
        Application.DoEvents();

        var monitor = MonitorFromPoint(main.Bounds.Location, 0);
        var matches = SpaceWindows.Find(monitor).ToList();
        var fullscreenWindow = new SpaceWindow(fullscreen.Handle, IsDedicated: true);
        var coveredWindow = new SpaceWindow(covered.Handle, IsDedicated: true);
        var normalWindow = new SpaceWindow(ordinary.Handle, IsDedicated: false);
        Require(matches.Contains(fullscreenWindow) && matches.Contains(coveredWindow),
            "Два полноэкранных окна находятся на основном дисплее.");
        Require(matches.IndexOf(coveredWindow) < matches.IndexOf(fullscreenWindow),
            "Находится порядок окон от переднего плана к заднему.");
        Require(matches.Contains(new SpaceWindow(regular.Handle, IsDedicated: true)),
            "Обычное развёрнутое окно распознаётся без F11.");
        Require(matches.Contains(normalWindow) && matches.IndexOf(normalWindow) < matches.IndexOf(coveredWindow),
            "Окно обычного размера обнаруживается перед развёрнутыми для базового экрана.");
        Require(!matches.Any(match => match.Handle == tool.Handle || match.Handle == pinned.Handle ||
                                       match.Handle == fixedWindow.Handle || match.Handle == owned.Handle),
            "Служебное, закреплённое, несворачиваемое и принадлежащее другому окна исключены.");

        if (other is not null && independent is not null)
        {
            var independentWindow = new SpaceWindow(independent.Handle, IsDedicated: false);
            Require(!matches.Contains(independentWindow), "Чужой дисплей исключён.");
            var otherMatches = SpaceWindows.Find(MonitorFromPoint(new Point(other.Bounds.X + other.Bounds.Width / 2, other.Bounds.Y + other.Bounds.Height / 2), 0));
            Require(otherMatches.Contains(independentWindow) && !otherMatches.Contains(fullscreenWindow),
                "Дополнительный дисплей имеет собственные окна.");
            if (crossing is not null)
            {
                Require(crossing.Bounds.IntersectsWith(main.Bounds) && crossing.Bounds.IntersectsWith(other.Bounds),
                    "Проверочное окно заходит на оба дисплея.");
                Require(!matches.Any(match => match.Handle == crossing.Handle) &&
                        !otherMatches.Any(match => match.Handle == crossing.Handle),
                    "Окно на стыке дисплеев не входит в базовый экран ни одного из них.");
            }
        }

        fullscreen.WindowState = FormWindowState.Minimized;
        ordinary.WindowState = FormWindowState.Minimized;
        regular.WindowState = FormWindowState.Normal;
        covered.Bounds = normalBounds;
        Application.DoEvents();
        matches = SpaceWindows.Find(monitor).ToList();
        Require(!matches.Any(match => match.Handle == fullscreen.Handle || match.Handle == ordinary.Handle),
            "Свёрнутые полноэкранное и обычное окна исключены.");
        Require(!matches.Contains(coveredWindow), "Окно после выхода из полноэкранного режима теряет своё пространство.");
        Require(matches.Contains(new SpaceWindow(regular.Handle, IsDedicated: false)),
            "После возврата к обычному размеру окно обнаруживается на базовом экране.");

        Console.WriteLine(other is null
            ? "Проверка окон базового экрана и отдельных пространств на одном мониторе пройдена."
            : "Проверка окон базового экрана и отдельных пространств на двух мониторах пройдена.");
    }

    private static Rectangle? CrossingBounds(Rectangle first, Rectangle second)
    {
        const int size = 240;
        var left = Math.Max(first.Left, second.Left);
        if (Math.Min(first.Right, second.Right) - left >= size &&
            (first.Bottom == second.Top || second.Bottom == first.Top))
        {
            return new Rectangle(left, Math.Max(first.Top, second.Top) - size / 2, size, size);
        }

        var top = Math.Max(first.Top, second.Top);
        if (Math.Min(first.Bottom, second.Bottom) - top >= size &&
            (first.Right == second.Left || second.Right == first.Left))
        {
            return new Rectangle(Math.Max(first.Left, second.Left) - size / 2, top, size, size);
        }

        return null;
    }

    private static Rectangle OrdinaryBounds(Screen screen) =>
        new(screen.WorkingArea.X + 32, screen.WorkingArea.Y + 32, 400, 300);

    private static Form Open(Rectangle bounds, FormBorderStyle borderStyle, bool toolWindow = false,
        bool topmost = false, bool minimizeBox = true, Form? owner = null)
    {
        var form = new ProbeForm(toolWindow)
        {
            Text = "WinMacTouchpad: проверка пространств",
            StartPosition = FormStartPosition.Manual,
            FormBorderStyle = borderStyle,
            Bounds = bounds,
            TopMost = topmost,
            MinimizeBox = minimizeBox
        };
        if (owner is null)
        {
            form.Show();
        }
        else
        {
            form.Show(owner);
        }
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

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
