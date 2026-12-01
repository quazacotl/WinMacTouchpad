using static WinMacTouchpad.WindowSetsNative;

namespace WinMacTouchpad;

internal sealed partial class WindowSets
{
    private readonly Dictionary<string, SpaceList> spacesByMonitor = new(StringComparer.OrdinalIgnoreCase);

    internal string? SwitchSpaceAtPoint(Point point, int direction)
    {
        if (direction == 0)
        {
            return null;
        }

        if (windowHook == 0)
        {
            return "Не удалось подключиться к событиям окон Windows.";
        }

        var monitor = MonitorFromPoint(point, 0);
        var name = MonitorName(monitor);
        if (name is null)
        {
            return "Не удалось определить монитор под курсором.";
        }

        PruneClosedWindows();

        var detected = findSpaceWindows(monitor);
        var visible = new List<nint>(detected.Count);
        foreach (var window in detected)
        {
            if (IsOnCurrentDesktop(window) && TrackSpaceWindow(window))
            {
                visible.Add(window);
            }
        }

        var available = new HashSet<nint>(visible);
        foreach (var (window, assigned) in windows)
        {
            if (!assigned.WasInSpace || available.Contains(window) ||
                MonitorFromWindow(window, 0) != monitor || !IsOnCurrentDesktop(window))
            {
                continue;
            }

            var owned = IsOwnedMinimization(window, assigned);
            if (IsIconic(window) && (owned || assigned.Pending.Count > 0))
            {
                available.Add(window);
            }
            else if (!owned && assigned.Pending.Count == 0)
            {
                assigned.WasInSpace = false;
                if (assigned.SetIndex is null)
                {
                    RemovePropW(window, marker);
                    windows.Remove(window);
                }
            }
        }

        if (!spacesByMonitor.TryGetValue(name, out var spaces))
        {
            spaces = new SpaceList();
            spacesByMonitor.Add(name, spaces);
        }

        spaces.Windows.RemoveAll(window => !available.Contains(window));
        // Начинаем с задних окон, чтобы переднее оказалось последним в порядке пространств.
        for (var index = visible.Count - 1; index >= 0; index--)
        {
            if (!spaces.Windows.Contains(visible[index]))
            {
                spaces.Windows.Add(visible[index]);
            }
        }
        foreach (var window in available)
        {
            if (!spaces.Windows.Contains(window))
            {
                spaces.Windows.Add(window);
            }
        }

        // Быстрый обратный свайп может прийти до того, как Windows покажет выбранное окно.
        var current = available.Contains(spaces.LastTarget) &&
            windows[spaces.LastTarget].Pending.Count > 0 &&
            !windows[spaces.LastTarget].RequestedMinimized
                ? spaces.LastTarget
                : visible.Find(window => !IsOwnedMinimization(window, windows[window]));

        // Индекс -1 — базовый экран со всеми обычными окнами.
        var currentIndex = spaces.Windows.IndexOf(current);
        var targetIndex = Math.Clamp(currentIndex + Math.Sign(direction), -1, spaces.Windows.Count - 1);
        var target = targetIndex < 0 ? 0 : spaces.Windows[targetIndex];

        const string switchError = "Некоторые окна не приняли команду переключения.";
        spaces.LastTarget = target;
        if (target == current)
        {
            return null;
        }

        // Сначала возвращаем новое окно, пока предыдущее ещё на экране.
        if (target != 0 && (!IsTrackedOnMonitor(target, monitor) || !TryRestore(target, windows[target])))
        {
            return switchError;
        }

        var complete = true;
        foreach (var window in spaces.Windows)
        {
            if (window != target && IsTrackedOnMonitor(window, monitor))
            {
                complete &= TryMinimize(window, windows[window]);
            }
        }

        return complete ? null : switchError;
    }

    private bool IsTrackedOnMonitor(nint window, nint monitor) =>
        GetPropW(window, marker) != 0 && MonitorFromWindow(window, 0) == monitor;

    private bool TrackSpaceWindow(nint window)
    {
        if (!windows.TryGetValue(window, out var assigned))
        {
            if (!SetPropW(window, marker, 1))
            {
                return false;
            }

            assigned = new AssignedWindow();
            windows.Add(window, assigned);
        }

        assigned.WasInSpace = true;
        return true;
    }

    private sealed class SpaceList
    {
        internal readonly List<nint> Windows = [];
        internal nint LastTarget;
    }
}
