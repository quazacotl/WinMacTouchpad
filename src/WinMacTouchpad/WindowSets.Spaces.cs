using static WinMacTouchpad.WindowSetsNative;

namespace WinMacTouchpad;

internal sealed partial class WindowSets
{
    private readonly Dictionary<string, SpaceList> spacesByMonitor = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Windows.Forms.Timer baseRecoveryTimer = new() { Interval = 500 };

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

        var visible = FindTrackedWindows(monitor, name);
        var dedicated = new HashSet<nint>();
        var ordinary = new HashSet<nint>();
        foreach (var window in visible)
        {
            (window.IsDedicated ? dedicated : ordinary).Add(window.Handle);
        }
        RetainMinimizedWindows(monitor, name, dedicated, ordinary);

        if (!spacesByMonitor.TryGetValue(name, out var spaces))
        {
            spaces = new SpaceList();
            spacesByMonitor.Add(name, spaces);
        }

        spaces.Monitor = monitor;
        UpdateSpaceOrder(spaces, visible, dedicated, ordinary);

        var current = CurrentSpace(spaces, visible, dedicated);
        var currentIndex = spaces.Dedicated.IndexOf(current);
        var targetIndex = Math.Clamp(currentIndex + Math.Sign(direction), -1, spaces.Dedicated.Count - 1);
        var target = targetIndex < 0 ? 0 : spaces.Dedicated[targetIndex];
        if (target == current)
        {
            return null;
        }

        const string switchError = "Некоторые окна не приняли команду переключения.";
        // Сначала отправляем запросы на восстановление входящих окон.
        var restored = target == 0
            ? RestoreBaseWindows(name, spaces, monitor)
            : IsTrackedOnMonitor(target, monitor) && TryRestore(target, windows[target]);
        if (!restored)
        {
            return switchError;
        }

        var complete = true;
        foreach (var window in spaces.Dedicated)
        {
            if (window != target && IsTrackedOnMonitor(window, monitor))
            {
                complete &= TryMinimize(window, windows[window]);
            }
        }

        if (target != 0)
        {
            foreach (var window in spaces.Base)
            {
                if (IsTrackedOnMonitor(window, monitor))
                {
                    complete &= TryMinimize(window, windows[window]);
                }
            }

            if (spaces.Base.Count > 0)
            {
                baseRecoveryTimer.Start();
            }
        }

        spaces.LastTarget = target;
        return complete ? null : switchError;
    }

    private List<SpaceWindow> FindTrackedWindows(nint monitor, string name)
    {
        var detected = findSpaceWindows(monitor);
        var visible = new List<SpaceWindow>(detected.Count);
        foreach (var window in detected)
        {
            if (!IsOnCurrentDesktop(window.Handle))
            {
                continue;
            }

            if (!windows.TryGetValue(window.Handle, out var assigned))
            {
                if (!SetPropW(window.Handle, marker, 1))
                {
                    continue;
                }

                assigned = new AssignedWindow();
                windows.Add(window.Handle, assigned);
            }

            assigned.SpaceMonitor = name;
            assigned.IsDedicated = window.IsDedicated;
            visible.Add(window);
        }

        return visible;
    }

    private void RetainMinimizedWindows(nint monitor, string name, HashSet<nint> dedicated, HashSet<nint> ordinary)
    {
        foreach (var (window, assigned) in windows)
        {
            if (assigned.SpaceMonitor is null || dedicated.Contains(window) || ordinary.Contains(window) ||
                !IsTrackedOnMonitor(window, monitor) || !IsOnCurrentDesktop(window))
            {
                continue;
            }

            var owned = IsOwnedMinimization(window, assigned);
            if (IsIconic(window) && (owned || assigned.Pending.Count > 0))
            {
                assigned.SpaceMonitor = name;
                (assigned.IsDedicated ? dedicated : ordinary).Add(window);
            }
            else if (!owned && assigned.Pending.Count == 0)
            {
                assigned.SpaceMonitor = null;
                if (assigned.SetIndex is null)
                {
                    RemovePropW(window, marker);
                    windows.Remove(window);
                }
            }
        }
    }

    private static void UpdateSpaceOrder(SpaceList spaces, List<SpaceWindow> visible,
        HashSet<nint> dedicated, HashSet<nint> ordinary)
    {
        spaces.Dedicated.RemoveAll(window => !dedicated.Contains(window));
        spaces.Base.RemoveAll(window => !ordinary.Contains(window));
        // Перечисление окон идёт от переднего плана к заднему. Пространства добавляем с конца.
        for (var index = visible.Count - 1; index >= 0; index--)
        {
            var window = visible[index];
            if (window.IsDedicated)
            {
                if (!spaces.Dedicated.Contains(window.Handle))
                {
                    spaces.Dedicated.Add(window.Handle);
                }
            }
            else
            {
                spaces.Base.Remove(window.Handle);
                spaces.Base.Insert(0, window.Handle);
            }
        }

        foreach (var window in dedicated)
        {
            if (!spaces.Dedicated.Contains(window))
            {
                spaces.Dedicated.Add(window);
            }
        }

        foreach (var window in ordinary)
        {
            if (!spaces.Base.Contains(window))
            {
                spaces.Base.Add(window);
            }
        }
    }

    private nint CurrentSpace(SpaceList spaces, List<SpaceWindow> visible, HashSet<nint> dedicated)
    {
        // При быстром свайпе Windows может ещё не показать окно из предыдущего перехода.
        if (spaces.LastTarget != 0 && dedicated.Contains(spaces.LastTarget) && IsRestoring(windows[spaces.LastTarget]))
        {
            return spaces.LastTarget;
        }

        if (spaces.LastTarget == 0 && spaces.Base.Any(window => IsRestoring(windows[window])))
        {
            return 0;
        }

        foreach (var window in visible)
        {
            if (!IsOwnedMinimization(window.Handle, windows[window.Handle]))
            {
                return window.IsDedicated ? window.Handle : 0;
            }
        }

        return 0;
    }

    private bool RestoreBaseWindows(string name, SpaceList spaces, nint monitor)
    {
        var complete = true;
        // Каждое восстановленное окно оказывается сверху. Восстанавливаем сначала задние.
        for (var index = spaces.Base.Count - 1; index >= 0; index--)
        {
            var window = spaces.Base[index];
            if (windows.TryGetValue(window, out var assigned) && BelongsToBase(assigned, name) && GetPropW(window, marker) != 0 &&
                (monitor == 0 || IsTrackedOnMonitor(window, monitor)))
            {
                complete &= TryRestore(window, assigned);
            }
        }

        return complete;
    }

    private void RecoverBaseWindows()
    {
        var keepPolling = false;
        foreach (var (name, spaces) in spacesByMonitor)
        {
            if (spaces.LastTarget == 0 || !spaces.Base.Any(window =>
                windows.TryGetValue(window, out var assigned) && BelongsToBase(assigned, name) && IsOwnedMinimization(window, assigned)))
            {
                continue;
            }

            var selected = spaces.LastTarget;
            var monitorStillExists = string.Equals(MonitorName(spaces.Monitor), name, StringComparison.OrdinalIgnoreCase);
            if (monitorStillExists && IsTrackedOnMonitor(selected, spaces.Monitor) && IsOnCurrentDesktop(selected) &&
                windows.TryGetValue(selected, out var target) && (IsRestoring(target) ||
                    findSpaceWindows(spaces.Monitor).Any(window => window.Handle == selected && window.IsDedicated)))
            {
                keepPolling = true;
                continue;
            }

            if (RestoreBaseWindows(name, spaces, 0))
            {
                spaces.LastTarget = 0;
            }
            else
            {
                keepPolling = true;
            }
        }

        if (!keepPolling)
        {
            baseRecoveryTimer.Stop();
        }
    }

    private static bool BelongsToBase(AssignedWindow assigned, string name) =>
        !assigned.IsDedicated && string.Equals(assigned.SpaceMonitor, name, StringComparison.OrdinalIgnoreCase);

    private static bool IsRestoring(AssignedWindow assigned)
    {
        DiscardExpiredRequests(assigned, GetTickCount());
        return assigned.Pending.Count > 0 && !assigned.RequestedMinimized;
    }

    private bool IsTrackedOnMonitor(nint window, nint monitor) =>
        GetPropW(window, marker) != 0 && MonitorFromWindow(window, 0) == monitor;

    private sealed class SpaceList
    {
        internal readonly List<nint> Dedicated = [];
        internal readonly List<nint> Base = [];
        internal nint Monitor;
        internal nint LastTarget;
    }
}
