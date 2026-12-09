using WinMacTouchpad.Input;

namespace WinMacTouchpad;

internal sealed partial class TrayContext
{
    private const long PreviewBudgetPerMonitor = 96 * 1024 * 1024;
    private readonly Dictionary<SpacePreviewKey, CachedSpacePreview> spacePreviews = [];
    private readonly Dictionary<string, SpaceSlide> finishingSlides = new(StringComparer.OrdinalIgnoreCase);
    private long previewAccess;
    private SpaceSlide? spaceSlide;
    private PendingSpaceSwipe? pendingSpaceSwipe;
    private bool spaceSwipeInProgress;

    private void HandleSpaceSwipe(SpaceSwipeUpdate update)
    {
        if (update.Phase == SpaceSwipePhase.Preview)
        {
            if (!spaceSwipeInProgress)
            {
                spaceSwipeInProgress = true;
                BeginSpacePreview(update);
            }

            if (spaceSlide is { IsDisposed: false } slide)
                slide.Preview(update.Progress);
            return;
        }

        spaceSwipeInProgress = false;
        var pending = pendingSpaceSwipe;
        pendingSpaceSwipe = null;
        if (update.Phase != SpaceSwipePhase.Commit || pending is null ||
            _exposePicker is not null || _manualMode.Checked || TouchpadStatus.Read() != TouchpadState.Active)
        {
            if (spaceSlide is { IsDisposed: false } cancelled)
                cancelled.Cancel();
            return;
        }

        var error = _windows.PrepareSpaceSwitch(pending.Origin, pending.Step, out var current);
        if (current is not { } target || target != pending.Plan)
        {
            if (spaceSlide is { IsDisposed: false } stale)
                stale.Cancel();
            Report(error);
            return;
        }

        if (spaceSlide is null or { IsDisposed: true })
        {
            DismissFinishingSlide(target.Name);
            spaceSlide = SpaceSlide.TryShow(Screen.GetWorkingArea(pending.Origin), -pending.Step, null);
        }

        error = _windows.ApplySpaceSwitch(target);
        if (spaceSlide is { IsDisposed: false } visible)
        {
            spaceSlide = null;
            if (error is null)
            {
                if (pending.OutgoingIdentity is { } identity &&
                    ReferenceEquals(identity, _windows.GetSpaceWindowIdentity(target.Current)) &&
                    visible.TakePreview() is { } preview)
                    RememberPreview(new(target.Name, target.Current), preview, identity, visible.Bounds);
                finishingSlides.Add(target.Name, visible);
                visible.Disposed += (_, _) =>
                {
                    if (finishingSlides.GetValueOrDefault(target.Name) == visible)
                        finishingSlides.Remove(target.Name);
                };
                visible.Commit(() => _windows.IsSpaceSwitchSettled(target));
            }
            else
                visible.Dispose();
        }
        Report(error);
    }

    private void BeginSpacePreview(SpaceSwipeUpdate update)
    {
        DismissPendingSpacePreview();
        if (_exposePicker is not null || _manualMode.Checked || TouchpadStatus.Read() != TouchpadState.Active ||
            !WindowSetsNative.GetCursorPos(out var origin))
            return;

        var step = update.Direction == SwipeDirection.Left ? 1 : -1;
        _windows.PrepareSpaceSwitch(origin, step, out var planned);
        var outgoingIdentity = planned is { } switchPlan ? _windows.GetSpaceWindowIdentity(switchPlan.Current) : null;
        pendingSpaceSwipe = new(origin, step, planned, outgoingIdentity);
        if (planned is not { } plan)
            return;

        var bounds = Screen.GetWorkingArea(origin);
        var replacingSlide = finishingSlides.ContainsKey(plan.Name);
        var incomingKey = new SpacePreviewKey(plan.Name, plan.Target);
        spacePreviews.TryGetValue(incomingKey, out var preview);
        if (preview is not null && (preview.Bounds != bounds ||
            !ReferenceEquals(preview.Identity, _windows.GetSpaceWindowIdentity(plan.Target))))
        {
            RemovePreview(incomingKey);
            preview = null;
        }

        // При восстановлении приложения поверхность DWM может кратко показать пустой кадр.
        // Сохраняем только незакрытое окно до появления слоя анимации.
        if (!replacingSlide || plan.Current != 0)
            spaceSlide = SpaceSlide.TryShowLive(bounds, -step, plan.Current, plan.Target, update.Progress,
                preview?.Image, captureOutgoing: !replacingSlide && outgoingIdentity is not null);

        if (spaceSlide is null && !replacingSlide && preview is not null)
            spaceSlide = SpaceSlide.TryShow(bounds, -step, preview.Image, update.Progress);
        if (spaceSlide is not null)
        {
            if (preview is not null)
                preview.LastUse = ++previewAccess;
            DismissFinishingSlide(plan.Name);
        }
    }

    private void RememberPreview(SpacePreviewKey key, Bitmap preview, object identity, Rectangle bounds)
    {
        var entry = new CachedSpacePreview(preview, identity, bounds, ++previewAccess);
        if (entry.Bytes > PreviewBudgetPerMonitor)
        {
            preview.Dispose();
            return;
        }

        var connected = Screen.AllScreens.Select(screen => screen.DeviceName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var old in spacePreviews.Keys.Where(old => !connected.Contains(old.Monitor)).ToArray())
            RemovePreview(old);
        RemovePreview(key);

        var sameMonitor = spacePreviews.Where(item => StringComparer.OrdinalIgnoreCase.Equals(item.Key.Monitor, key.Monitor))
            .OrderBy(item => item.Value.LastUse).ToArray();
        var needed = entry.Bytes + sameMonitor.Sum(item => item.Value.Bytes);
        foreach (var old in sameMonitor)
        {
            if (needed <= PreviewBudgetPerMonitor)
                break;
            needed -= old.Value.Bytes;
            RemovePreview(old.Key);
        }
        spacePreviews.Add(key, entry);
    }

    private void RemovePreview(SpacePreviewKey key)
    {
        if (spacePreviews.Remove(key, out var previous))
            previous.Image.Dispose();
    }

    private void DismissPendingSpacePreview()
    {
        pendingSpaceSwipe = null;
        spaceSlide?.Dispose();
        spaceSlide = null;
    }

    private void DismissFinishingSlide(string monitor)
    {
        if (finishingSlides.Remove(monitor, out var slide))
            slide.Dispose();
    }

    private void DismissSpacePreview()
    {
        DismissPendingSpacePreview();
        foreach (var slide in finishingSlides.Values.ToArray())
            slide.Dispose();
    }

    private void DisposeSpacePreviews()
    {
        DismissSpacePreview();
        foreach (var preview in spacePreviews.Values)
            preview.Image.Dispose();
        spacePreviews.Clear();
    }

    private readonly record struct SpacePreviewKey(string Monitor, nint Window);
    private sealed class CachedSpacePreview(Bitmap image, object identity, Rectangle bounds, long lastUse)
    {
        internal Bitmap Image { get; } = image;
        internal object Identity { get; } = identity;
        internal Rectangle Bounds { get; } = bounds;
        internal long Bytes { get; } = (long)image.Width * image.Height * 4;
        internal long LastUse { get; set; } = lastUse;
    }
    private sealed record PendingSpaceSwipe(Point Origin, int Step, SpaceSwitch? Plan, object? OutgoingIdentity);
}
