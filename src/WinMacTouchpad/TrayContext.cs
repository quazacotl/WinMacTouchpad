using System.ComponentModel;
using WinMacTouchpad.Input;

namespace WinMacTouchpad;

internal sealed partial class TrayContext : ApplicationContext
{
    private readonly WindowSets _windows = new();
    private readonly GlobalHotkeys _hotkeys = new();
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _inputStatus = new() { Enabled = false };
    private readonly ToolStripMenuItem _hotkeyStatus = new() { Enabled = false };
    private readonly ToolStripMenuItem _manualMode = new("Ручные наборы") { CheckOnClick = true };
    private readonly System.Windows.Forms.Timer _taskViewCloseTimer = new() { Interval = 100 };
    private readonly NotifyIcon _icon;
    private readonly TouchpadInput? _touchpad;
    private readonly int _inputError;
    private ExposePicker? _exposePicker;
    private long _taskViewCloseDeadline;
    private bool _restoredOnExit;

    public TrayContext()
    {
        _taskViewCloseTimer.Tick += (_, _) => RetryClosingTaskView();
        _menu.Items.AddRange([
            _inputStatus,
            _hotkeyStatus,
            new ToolStripSeparator(),
            _manualMode,
            new ToolStripMenuItem("Восстановить окна", null, (_, _) => RestoreFromMenu()),
            new ToolStripMenuItem("Выйти", null, (_, _) => ExitThread()),
        ]);
        _menu.Opening += (_, _) => _inputStatus.Text = DescribeInput();
        _manualMode.CheckedChanged += (_, _) => RestoreFromMenu();
        _icon = new NotifyIcon
        {
            Text = "WinMacTouchpad",
            Icon = SystemIcons.Application,
            ContextMenuStrip = _menu,
        };

        try
        {
            _touchpad = new TouchpadInput(HandleSwipe, () => _exposePicker is not null, HandleSpaceSwipe,
                () => !_manualMode.Checked);
        }
        catch (Win32Exception error)
        {
            _inputError = error.NativeErrorCode;
        }

        var unavailable = new List<string>();
        Register(Keys.D1, "1", () => AssignToManualSet(0));
        Register(Keys.D2, "2", () => AssignToManualSet(1));
        Register(Keys.Left, "←", () => Switch(1));
        Register(Keys.Right, "→", () => Switch(-1));
        Register(Keys.Down, "↓", () =>
        {
            if (_exposePicker is not null || TouchpadStatus.Read() == TouchpadState.Active)
                ToggleExpose();
        });
        _hotkeyStatus.Text = unavailable.Count == 0
            ? "Ctrl+Alt+Shift + 1 / 2 / ← / → / ↓"
            : $"Недоступно: Ctrl+Alt+Shift + {string.Join(" / ", unavailable)}";
        _icon.Visible = true;

        void Register(Keys key, string label, Action action)
        {
            if (!_hotkeys.TryRegister(key, action))
            {
                unavailable.Add(label);
            }
        }
    }

    private string DescribeInput()
    {
        var state = TouchpadStatus.Read();
        if (state == TouchpadState.Inactive)
        {
            return "Тачпад: неактивен в Windows";
        }

        if (state == TouchpadState.Unknown)
        {
            return "Тачпад: состояние недоступно";
        }

        if (_touchpad is null)
        {
            return $"Тачпад: ошибка регистрации Win32 {_inputError}";
        }

        if (_touchpad.HasSeenFourContacts)
        {
            return "Тачпад: получены четыре контакта";
        }

        return _touchpad.HasReceivedReports
            ? "Тачпад: данные получены, ждём четыре контакта"
            : "Тачпад: ждём данные";
    }

    private void HandleSwipe(SwipeDirection direction)
    {
        switch (direction)
        {
            case SwipeDirection.Left when _manualMode.Checked && _exposePicker is null:
                Switch(1);
                break;
            case SwipeDirection.Right when _manualMode.Checked && _exposePicker is null:
                Switch(-1);
                break;
            case SwipeDirection.TwoFingerLeft:
            case SwipeDirection.TwoFingerRight:
                if (_exposePicker is { } picker && TouchpadStatus.Read() == TouchpadState.Active)
                {
                    picker.MoveSelection(direction == SwipeDirection.TwoFingerLeft ? -1 : 1);
                }
                break;
            case SwipeDirection.Down:
                HandleDownSwipe();
                break;
            case SwipeDirection.Up:
                OpenTaskView();
                break;
        }
    }

    private void HandleDownSwipe()
    {
        if (TouchpadStatus.Read() != TouchpadState.Active)
            return;

        var taskView = TaskView.FindForegroundWindow();
        if (taskView == 0)
        {
            _taskViewCloseTimer.Stop();
            ToggleExpose();
            return;
        }

        _taskViewCloseDeadline = Environment.TickCount64 + 550;
        GlobalHotkeys.TryCloseTaskView(taskView);
        _taskViewCloseTimer.Start();
    }

    private void RetryClosingTaskView()
    {
        // Во время открытия Windows может передать фокус другому окну того же обзора.
        var taskView = TaskView.FindForegroundWindow();
        if (taskView == 0 || TouchpadStatus.Read() != TouchpadState.Active)
        {
            _taskViewCloseTimer.Stop();
            return;
        }

        if (Environment.TickCount64 >= _taskViewCloseDeadline)
        {
            _taskViewCloseTimer.Stop();
            Report("Не удалось закрыть представление задач Windows.");
            return;
        }

        // Пока представление открывается или пользователь держит Win, Esc может не сработать.
        GlobalHotkeys.TryCloseTaskView(taskView);
    }

    private void OpenTaskView()
    {
        if (TouchpadStatus.Read() != TouchpadState.Active)
            return;

        _taskViewCloseTimer.Stop();
        if (TaskView.FindForegroundWindow() != 0)
            return;

        if (!GlobalHotkeys.TryOpenTaskView())
        {
            Report("Не удалось открыть представление задач Windows.");
            return;
        }

        DismissSpacePreview();
        _touchpad?.CancelDrag();
        _exposePicker?.Close();
    }

    private void Switch(int direction)
    {
        if (TouchpadStatus.Read() == TouchpadState.Active)
        {
            DismissSpacePreview();
            _touchpad?.CancelDrag();
            _exposePicker?.Close();
            Report(_windows.SwitchAtCursor(direction, automatic: !_manualMode.Checked));
        }
    }

    private void ToggleExpose()
    {
        if (_exposePicker is not null)
        {
            _exposePicker.Close();
            return;
        }

        var foreground = WindowSetsNative.GetForegroundWindow();
        var windows = ExposeWindows.FindFor(foreground, _windows.IsOnCurrentDesktop);
        if (windows.Count < 2)
        {
            return;
        }

        DismissSpacePreview();
        _touchpad?.CancelDrag();
        var dpi = WindowSetsNative.GetDpiForWindow(foreground);
        var picker = new ExposePicker(windows, Screen.FromHandle(foreground).WorkingArea, dpi == 0 ? 96 : (int)dpi, window =>
        {
            if (!_windows.IsOnCurrentDesktop(window.Handle) || !ExposeWindows.TryActivate(window))
            {
                Report("Не удалось открыть выбранное окно.");
            }
        });
        _exposePicker = picker;
        picker.FormClosed += (_, _) =>
        {
            _hotkeys.CancelForegroundInput();
            _exposePicker = null;
        };
        picker.Show();
        if (!picker.IsDisposed && !picker.TryTakeKeyboardFocus())
        {
            _hotkeys.RequestForegroundInput(foreground, () => picker.TryTakeKeyboardFocus());
        }
    }

    private void AssignToManualSet(int setIndex)
    {
        if (TouchpadStatus.Read() != TouchpadState.Active)
        {
            return;
        }

        Report(_manualMode.Checked
            ? _windows.AssignForeground(setIndex)
            : "Для назначения окон включи «Ручные наборы» в меню трея.");
    }

    private void Report(string? message)
    {
        if (message is not null)
        {
            _icon.ShowBalloonTip(2500, "WinMacTouchpad", message, ToolTipIcon.Info);
        }
    }

    private void RestoreOnExit()
    {
        if (!_restoredOnExit)
        {
            _windows.RestoreAll();
            _restoredOnExit = true;
        }
    }

    private void RestoreFromMenu()
    {
        DisposeSpacePreviews();
        Report(_windows.RestoreAll());
    }

    protected override void ExitThreadCore()
    {
        _taskViewCloseTimer.Stop();
        DismissSpacePreview();
        _touchpad?.CancelDrag();
        RestoreOnExit();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _taskViewCloseTimer.Dispose();
            DisposeSpacePreviews();
            _touchpad?.Dispose();
            _exposePicker?.Close();
            RestoreOnExit();
            _hotkeys.Dispose();
            _windows.Dispose();
            _icon.Dispose();
            _menu.Dispose();
        }

        base.Dispose(disposing);
    }
}
