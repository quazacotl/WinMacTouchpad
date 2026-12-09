using System.Globalization;

namespace WinMacTouchpad;

internal static class UiText
{
    private static bool IsRussian => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";

    internal static string StartupLabel =>
        Pick("Запись в автозагрузке Windows", "Windows startup entry");

    internal static string StartupHint =>
        Pick("Разрешение запуска задаётся в разделе «Параметры → Приложения → Автозагрузка».", "Manage startup permission in Settings → Apps → Startup.");

    internal static string ManualSets =>
        Pick("Ручные наборы", "Manual window sets");

    internal static string GestureSettings =>
        Pick("Настройки жестов Windows", "Windows gesture settings");

    internal static string OpenGuide =>
        Pick("Открыть инструкцию", "Open guide");

    internal static string RestoreWindows =>
        Pick("Восстановить окна", "Restore windows");

    internal static string Exit =>
        Pick("Выйти", "Exit");

    internal static string UpdateStartupPath =>
        Pick("Обновить путь автозапуска", "Update startup path");

    internal static string StartupError =>
        Pick("Не удалось изменить автозапуск WinMacTouchpad.", "Could not change WinMacTouchpad startup settings.");

    internal static string NoGestureConflicts =>
        Pick("Свайпы Windows: конфликтов нет", "Windows swipes: no conflicts");

    internal static string TouchpadSettingsError =>
        Pick("Не удалось открыть настройки тачпада Windows.", "Could not open Windows touchpad settings.");

    internal static string TouchpadInactive =>
        Pick("Тачпад: неактивен в Windows", "Touchpad: inactive in Windows");

    internal static string TouchpadUnknown =>
        Pick("Тачпад: состояние недоступно", "Touchpad: status unavailable");

    internal static string FourContacts =>
        Pick("Тачпад: получены четыре контакта", "Touchpad: four contacts detected");

    internal static string WaitingForFourContacts =>
        Pick("Тачпад: данные получены, ждём четыре контакта", "Touchpad: receiving data, waiting for four contacts");

    internal static string WaitingForTouchpad =>
        Pick("Тачпад: ждём данные", "Touchpad: waiting for input");

    internal static string CloseTaskViewError =>
        Pick("Не удалось закрыть представление задач Windows.", "Could not close Windows Task View.");

    internal static string OpenTaskViewError =>
        Pick("Не удалось открыть представление задач Windows.", "Could not open Windows Task View.");

    internal static string OpenWindowError =>
        Pick("Не удалось открыть выбранное окно.", "Could not open the selected window.");

    internal static string FocusOverviewError =>
        Pick("Не удалось передать фокус обзору окон.", "Could not focus the window overview.");

    internal static string EnableManualSets =>
        Pick("Для назначения окон включи «Ручные наборы» в меню трея.", "Enable Manual window sets in the tray menu to assign windows.");

    internal static string WindowEventsError =>
        Pick("Не удалось подключиться к событиям окон Windows.", "Could not subscribe to Windows window events.");

    internal static string AssignWindowError =>
        Pick("Не удалось назначить активное окно. Выбери обычное окно приложения.", "Could not assign the active window. Select a regular app window.");

    internal static string CursorPositionError =>
        Pick("Не удалось определить положение курсора.", "Could not determine the pointer position.");

    internal static string MonitorError =>
        Pick("Не удалось определить монитор под курсором.", "Could not determine which monitor is under the pointer.");

    internal static string SwitchWindowsError =>
        Pick("Некоторые окна не приняли команду переключения.", "Some windows did not respond to the switch command.");

    internal static string RestoreWindowsError =>
        Pick("Некоторые окна не приняли команду восстановления. Их можно открыть с панели задач.", "Some windows did not respond to the restore command. You can reopen them from the taskbar.");

    internal static string RestoringWindows =>
        Pick("Окна восстанавливаются.", "Restoring windows.");

    internal static string NoMinimizedWindows =>
        Pick("Нет окон, свёрнутых утилитой.", "WinMacTouchpad has not minimized any windows.");

    internal static string Minimized =>
        Pick("Свёрнуто", "Minimized");

    internal static string Untitled =>
        Pick("Без названия", "Untitled");

    internal static string GuideTitle =>
        Pick("Инструкция WinMacTouchpad", "WinMacTouchpad guide");

    internal static string Close =>
        Pick("Закрыть", "Close");

    internal static string TouchpadSettings =>
        Pick("Настройки тачпада Windows", "Windows touchpad settings");

    internal static string Notification =>
        Pick("Уведомление WinMacTouchpad", "WinMacTouchpad notification");

    internal static string AppWindows =>
        Pick("Окна приложения", "App windows");

    internal static string OverviewKeys =>
        Pick("Стрелки — выбор     Enter — открыть     Esc — закрыть", "Arrow keys — select     Enter — open     Esc — close");

    internal static string CloseOverview =>
        Pick("Закрыть обзор", "Close overview");

    internal static string TouchpadRegistrationError =>
        Pick("Не удалось зарегистрировать фоновый ввод тачпада.", "Could not register for background touchpad input.");

    internal static string ThreeFingerSwipes =>
        Pick("свайпы тремя пальцами", "three-finger swipes");

    internal static string FourFingerSwipes =>
        Pick("свайпы четырьмя пальцами", "four-finger swipes");

    internal static string HotkeysUnavailable(string keys) =>
        Pick($"Недоступно: Ctrl+Alt+Shift + {keys}", $"Unavailable: Ctrl+Alt+Shift + {keys}");

    internal static string GestureConflicts(string details) =>
        Pick($"Конфликты Windows: {details}", $"Windows gesture conflicts: {details}");

    internal static string VerifyGestures(string details) =>
        Pick($"Проверь в Windows: {details}", $"Check in Windows settings: {details}");

    internal static string TouchpadInputError(int error) =>
        Pick($"Тачпад: ошибка регистрации Win32 {error}", $"Touchpad: Win32 registration error {error}");

    internal static string AssignedToSet(int number) =>
        Pick($"Окно назначено набору {number} на своём мониторе.", $"Assigned the window to set {number} on its monitor.");

    internal static string MinimizedWindow(string title) =>
        Pick($"Свёрнутое окно: {title}", $"Minimized window: {title}");

    internal static string Guide => Pick(
        """
        1. Отключи штатные свайпы Windows
        Открой «Параметры → Bluetooth и устройства → Сенсорная панель». В разделах жестов с тремя и четырьмя пальцами выбери «Ничего» для свайпов. В дополнительных жестах проверь все четыре направления.

        2. Жесты WinMacTouchpad
        • Четыре пальца влево или вправо перелистывают развёрнутые окна на мониторе под курсором.
        • Четыре пальца вверх открывают Представление задач. Свайп вниз закрывает его или открывает обзор окон активного приложения.
        • В обзоре выбирай окно двумя пальцами или стрелками. Enter и щелчок открывают окно. Esc закрывает обзор.
        • Веди тремя пальцами, чтобы выделить текст или перетащить окно за заголовок.

        3. Ручные наборы
        Включи «Ручные наборы» в меню. Активируй окно и нажми Ctrl+Alt+Shift+1 или Ctrl+Alt+Shift+2. Повтори для остальных окон.
        Свайп четырьмя пальцами вправо выбирает первый набор, влево — второй.
        """,
        """
        1. Disable the built-in Windows swipes
        Open Settings → Bluetooth & devices → Touchpad. Set Swipes to Nothing under Three-finger gestures and Four-finger gestures. In Advanced gestures, check all four directions.

        2. WinMacTouchpad gestures
        • Swipe left or right with four fingers to switch between maximized windows on the monitor under the pointer.
        • Swipe up with four fingers to open Task View. Swipe down to close it or show the active app’s windows.
        • In the window overview, swipe with two fingers or use the arrow keys to select a window. Press Enter or click to open it. Press Esc to close the overview.
        • Move three fingers to select text or drag a window by its title bar.

        3. Manual window sets
        Enable Manual window sets in the tray menu. Focus a window and press Ctrl+Alt+Shift+1 or Ctrl+Alt+Shift+2. Repeat for other windows.
        Swipe right with four fingers for the first set, or left for the second.
        """);

    private static string Pick(string russian, string english) => IsRussian ? russian : english;
}
