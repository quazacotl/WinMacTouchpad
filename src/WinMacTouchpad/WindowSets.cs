using static WinMacTouchpad.WindowSetsNative;

namespace WinMacTouchpad;

internal sealed partial class WindowSets : IDisposable
{
    private const uint VisibilityRequestTimeoutMs = 5000;

    private readonly Dictionary<nint, AssignedWindow> windows = [];
    private readonly Dictionary<string, int> activeSets = new(StringComparer.OrdinalIgnoreCase);
    private readonly string marker = $"WinMacTouchpad.{Guid.NewGuid():N}";
    private readonly IVirtualDesktopManager? desktops = CreateDesktopManager();
    private readonly WinEventProcedure onWindowChange;
    private readonly Func<nint, IReadOnlyList<SpaceWindow>> findSpaceWindows;
    private nint windowHook;

    internal WindowSets(Func<nint, IReadOnlyList<SpaceWindow>>? findSpaceWindows = null)
    {
        this.findSpaceWindows = findSpaceWindows ?? SpaceWindows.Find;
        baseRecoveryTimer.Tick += (_, _) => RecoverBaseWindows();
        onWindowChange = ObserveMinimizeChange;
        windowHook = SetWinEventHook(MinimizeStart, MinimizeEnd, 0, onWindowChange, 0, 0, 0);
    }

    internal string AssignForeground(int setIndex)
    {
        if (windowHook == 0)
        {
            return "Не удалось подключиться к событиям окон Windows.";
        }

        var window = GetAncestor(GetForegroundWindow(), 2 /* GA_ROOT */);
        GetWindowThreadProcessId(window, out var process);
        if (process == Environment.ProcessId || !TryAssignWindow(window, setIndex))
        {
            return "Не удалось назначить активное окно. Выбери обычное окно приложения.";
        }

        return $"Окно назначено набору {setIndex + 1} на своём мониторе.";
    }

    internal bool TryAssignWindow(nint window, int setIndex)
    {
        if (windowHook == 0 || setIndex is < 0 or > 1 || window == 0 || !IsWindowVisible(window) || IsIconic(window) ||
            GetWindow(window, 4 /* GW_OWNER */) != 0 ||
            (GetWindowLongW(window, -16 /* GWL_STYLE */) & 0x00020000 /* WS_MINIMIZEBOX */) == 0 ||
            (GetWindowLongW(window, -20 /* GWL_EXSTYLE */) & 0x00000080 /* WS_EX_TOOLWINDOW */) != 0 ||
            !IsOnCurrentDesktop(window))
        {
            return false;
        }

        var monitor = MonitorName(MonitorFromWindow(window, 0));
        if (monitor is null)
        {
            return false;
        }

        PruneClosedWindows();
        var wasAssigned = windows.TryGetValue(window, out var assigned);
        assigned ??= new AssignedWindow();
        if (!wasAssigned && !SetPropW(window, marker, 1))
        {
            return false;
        }

        if (setIndex != activeSets.GetValueOrDefault(monitor) && !TryMinimize(window, assigned))
        {
            if (!wasAssigned)
            {
                RemovePropW(window, marker);
            }

            return false;
        }

        assigned.SetIndex = setIndex;
        windows[window] = assigned;
        return true;
    }

    internal string? SwitchAtCursor(int direction, bool automatic)
    {
        if (!GetCursorPos(out var point))
        {
            return "Не удалось определить положение курсора.";
        }

        return automatic ? SwitchSpaceAtPoint(point, direction) : SwitchAtPoint(point, direction);
    }

    internal string? SwitchAtPoint(Point point, int direction)
    {
        if (direction == 0)
        {
            return null;
        }

        var monitor = MonitorName(MonitorFromPoint(point, 0));
        if (monitor is null)
        {
            return "Не удалось определить монитор под курсором.";
        }

        var target = direction > 0 ? 1 : 0;
        activeSets[monitor] = target;
        PruneClosedWindows();

        var failures = 0;
        foreach (var (window, assigned) in windows)
        {
            if (assigned.SetIndex is null || !IsOnCurrentDesktop(window) || MonitorName(MonitorFromWindow(window, 0)) != monitor ||
                GetPropW(window, marker) == 0)
            {
                continue;
            }

            var success = assigned.SetIndex == target
                ? TryRestore(window, assigned)
                : TryMinimize(window, assigned);
            if (!success)
            {
                failures++;
            }
        }

        return failures == 0 ? null : "Некоторые окна не приняли команду переключения.";
    }

    internal string RestoreAll()
    {
        baseRecoveryTimer.Stop();
        spacesByMonitor.Clear();
        PruneClosedWindows();
        var restored = 0;
        var failures = 0;
        foreach (var (window, assigned) in windows)
        {
            if (!IsOwnedMinimization(window, assigned))
            {
                continue;
            }

            if (TryRestore(window, assigned))
            {
                restored++;
            }
            else
            {
                failures++;
            }
        }

        return failures > 0
            ? "Некоторые окна не приняли команду восстановления. Их можно открыть с панели задач."
            : restored > 0 ? "Окна восстанавливаются." : "Нет окон, свёрнутых утилитой.";
    }

    public void Dispose()
    {
        RestoreAll();
        baseRecoveryTimer.Dispose();
        if (windowHook != 0)
        {
            UnhookWinEvent(windowHook);
            windowHook = 0;
        }

        foreach (var window in windows.Keys)
        {
            RemovePropW(window, marker);
        }

        windows.Clear();
    }

    internal bool IsOnCurrentDesktop(nint window) =>
        desktops is not null && desktops.IsWindowOnCurrentVirtualDesktop(window, out var current) == 0 && current;

    private void PruneClosedWindows()
    {
        foreach (var window in windows.Keys)
        {
            if (GetPropW(window, marker) == 0)
            {
                windows.Remove(window);
            }
        }
    }

    private static bool IsOwnedMinimization(nint window, AssignedWindow assigned)
    {
        DiscardExpiredRequests(assigned, GetTickCount());
        return assigned.Pending.Count > 0
            ? assigned.RequestedMinimized
            : assigned.OwnsMinimization && IsIconic(window);
    }

    private bool TryMinimize(nint window, AssignedWindow assigned)
    {
        var time = GetTickCount();
        DiscardExpiredRequests(assigned, time);
        var isMinimized = assigned.Pending.Count > 0 ? assigned.RequestedMinimized : IsIconic(window);
        if (isMinimized || !IsWindowVisible(window))
        {
            return true;
        }

        if (GetPropW(window, marker) == 0 || !ShowWindowAsync(window, ShowMinNoActive))
        {
            return false;
        }

        RecordRequest(assigned, minimized: true, time);
        return true;
    }

    private bool TryRestore(nint window, AssignedWindow assigned)
    {
        if (!IsOwnedMinimization(window, assigned))
        {
            return true;
        }

        var time = GetTickCount();
        if (GetPropW(window, marker) == 0 || !ShowWindowAsync(window, ShowNoActivate))
        {
            return false;
        }

        RecordRequest(assigned, minimized: false, time);
        return true;
    }

    private static void RecordRequest(AssignedWindow assigned, bool minimized, uint time)
    {
        // Обратный свайп может прийти до ответа окна на предыдущую команду.
        assigned.RequestedMinimized = minimized;
        assigned.Pending.Enqueue(new VisibilityRequest(minimized, time));
    }

    private void ObserveMinimizeChange(nint hook, uint type, nint window, int objectId, int childId, uint thread, uint time)
    {
        if (objectId != 0 || childId != 0 || !windows.TryGetValue(window, out var assigned) || GetPropW(window, marker) == 0)
        {
            return;
        }

        DiscardExpiredRequests(assigned, time);
        var minimized = type == MinimizeStart;
        var expected = assigned.Pending.TryPeek(out var requested) &&
            minimized == requested.Minimized && unchecked(time - requested.Time) <= VisibilityRequestTimeoutMs;
        if (expected)
        {
            assigned.Pending.Dequeue();
        }

        assigned.OwnsMinimization = minimized && expected;
    }

    private static void DiscardExpiredRequests(AssignedWindow assigned, uint time)
    {
        // Старую команду без ответа нельзя принять за более позднее ручное действие пользователя.
        while (assigned.Pending.TryPeek(out var request) &&
            unchecked(time - request.Time) is > VisibilityRequestTimeoutMs and <= int.MaxValue)
        {
            assigned.Pending.Dequeue();
        }
    }

    private readonly record struct VisibilityRequest(bool Minimized, uint Time);

    private sealed class AssignedWindow
    {
        internal readonly Queue<VisibilityRequest> Pending = new();
        internal int? SetIndex;
        internal string? SpaceMonitor;
        internal bool IsDedicated;
        internal bool RequestedMinimized;
        internal bool OwnsMinimization;
    }
}
