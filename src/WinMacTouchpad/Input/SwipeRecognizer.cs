namespace WinMacTouchpad.Input;

internal readonly record struct TouchContact(uint Id, double X, double Y, bool IsDown, bool IsConfident);

internal enum SwipeDirection
{
    None,
    Left,
    Right,
    Down,
    TwoFingerLeft,
    TwoFingerRight
}

internal enum SpaceSwipePhase { None, Preview, Commit, Cancel }

internal readonly record struct SpaceSwipeUpdate(SpaceSwipePhase Phase, SwipeDirection Direction, double Progress);

internal sealed class SwipeRecognizer
{
    private const int OverviewFingerCount = 2;
    private const int FourFingerCount = 4;
    private const double SwipeDistance = 0.10;
    private const double MinimumFingerDistance = 0.025;
    private const double RejectDistance = 0.08;
    private const double AxisRatio = 1.5;
    private const double PreviewDistance = 0.025;
    private const double SlideDistance = 0.28;

    private readonly TouchContact[] startingPoints = new TouchContact[FourFingerCount];
    private int fingerCount;
    private bool overviewWasOpen;
    private bool twoFingerBlocked;
    private bool trackingDown;
    private bool consumed;
    private SwipeDirection spaceDirection;
    private double spaceProgress;
    private bool spaceThresholdMet;

    internal SpaceSwipeUpdate Space { get; private set; }

    internal SwipeDirection Read(ReadOnlySpan<TouchContact> contacts, bool overviewOpen = false, bool animateSpaces = true)
    {
        Space = default;
        Span<TouchContact> fingers = stackalloc TouchContact[FourFingerCount];
        var down = 0;
        var confident = 0;
        foreach (var contact in contacts)
        {
            if (!contact.IsDown)
                continue;

            down++;
            if (contact.IsConfident && confident < FourFingerCount)
                fingers[confident++] = contact;
        }

        if (down == 0)
        {
            FinishSpace(commit: !overviewOpen && animateSpaces);
            fingerCount = 0;
            overviewWasOpen = twoFingerBlocked = trackingDown = consumed = false;
            return SwipeDirection.None;
        }

        if (consumed)
            return SwipeDirection.None;

        if (spaceDirection != SwipeDirection.None && (overviewOpen || !animateSpaces || down < FourFingerCount))
        {
            var originalFingers = down == confident;
            foreach (var finger in fingers[..confident])
                originalFingers &= FindStartingPoint(finger.Id) >= 0;
            FinishSpace(commit: !overviewOpen && animateSpaces && originalFingers);
            consumed = true;
            return SwipeDirection.None;
        }

        overviewWasOpen |= overviewOpen;
        // Если пальцев было больше двух, частичный отрыв не должен запускать навигацию.
        twoFingerBlocked |= !overviewOpen || down > OverviewFingerCount;
        if (fingerCount == OverviewFingerCount && twoFingerBlocked)
            fingerCount = 0;

        var requiredFingerCount = twoFingerBlocked ? FourFingerCount : OverviewFingerCount;
        if (down > FourFingerCount || (fingerCount != 0 && confident != fingerCount))
            Invalidate();

        if (consumed || confident != requiredFingerCount)
            return SwipeDirection.None;

        if (fingerCount == 0)
        {
            fingerCount = requiredFingerCount;
            fingers[..fingerCount].CopyTo(startingPoints);
            return SwipeDirection.None;
        }

        Span<double> offsetsX = stackalloc double[fingerCount];
        Span<double> offsetsY = stackalloc double[fingerCount];
        double sumX = 0, sumY = 0;
        for (var index = 0; index < fingerCount; index++)
        {
            var finger = fingers[index];
            var startIndex = FindStartingPoint(finger.Id);
            if (startIndex < 0)
            {
                Invalidate();
                return SwipeDirection.None;
            }

            var start = startingPoints[startIndex];
            offsetsX[index] = finger.X - start.X;
            offsetsY[index] = finger.Y - start.Y;
            sumX += offsetsX[index];
            sumY += offsetsY[index];
        }

        var x = sumX / fingerCount;
        var y = sumY / fingerCount;
        var horizontal = Math.Abs(x) >= AxisRatio * Math.Abs(y);
        if (spaceDirection != SwipeDirection.None && !horizontal && Math.Abs(y) >= RejectDistance)
            FinishSpace(commit: false);

        if (trackingDown || (Math.Abs(y) >= RejectDistance && !horizontal))
        {
            // У Precision Touchpad положительное направление Y идёт от верхнего края вниз.
            if (fingerCount == OverviewFingerCount || y < RejectDistance || y < AxisRatio * Math.Abs(x))
            {
                consumed = true;
                return SwipeDirection.None;
            }

            trackingDown = true;
            if (y < SwipeDistance || !AllMoved(offsetsY, 1))
                return SwipeDirection.None;

            consumed = true;
            return SwipeDirection.Down;
        }

        if (fingerCount == FourFingerCount && !overviewWasOpen && animateSpaces)
        {
            UpdateSpace(x, offsetsX, horizontal);
            return SwipeDirection.None;
        }

        if (Math.Abs(x) < SwipeDistance || !horizontal)
            return SwipeDirection.None;

        var sign = Math.Sign(x);
        if (!AllMoved(offsetsX, sign))
            return SwipeDirection.None;

        Invalidate();
        if (fingerCount == OverviewFingerCount)
            return sign < 0 ? SwipeDirection.TwoFingerLeft : SwipeDirection.TwoFingerRight;
        if (overviewWasOpen)
            return SwipeDirection.None;
        return sign < 0 ? SwipeDirection.Left : SwipeDirection.Right;
    }

    private int FindStartingPoint(uint id)
    {
        for (var index = 0; index < fingerCount; index++)
        {
            if (startingPoints[index].Id == id)
                return index;
        }
        return -1;
    }

    private static bool AllMoved(ReadOnlySpan<double> offsets, int sign, double minimum = MinimumFingerDistance)
    {
        foreach (var offset in offsets)
        {
            if (sign * offset < minimum)
                return false;
        }

        return true;
    }

    private void UpdateSpace(double x, ReadOnlySpan<double> offsets, bool horizontal)
    {
        if (spaceDirection == SwipeDirection.None)
        {
            if (!horizontal || Math.Abs(x) < PreviewDistance || !AllMoved(offsets, Math.Sign(x), PreviewDistance / 2))
                return;

            spaceDirection = x < 0 ? SwipeDirection.Left : SwipeDirection.Right;
        }

        var sign = spaceDirection == SwipeDirection.Left ? -1 : 1;
        var distance = sign * x;
        spaceProgress = Math.Clamp((distance - PreviewDistance) / (SlideDistance - PreviewDistance), 0, 1);
        spaceThresholdMet = horizontal && distance >= SwipeDistance && AllMoved(offsets, sign);
        Space = new(SpaceSwipePhase.Preview, spaceDirection, spaceProgress);
    }

    private void FinishSpace(bool commit)
    {
        if (spaceDirection == SwipeDirection.None)
            return;

        Space = new(commit && spaceThresholdMet ? SpaceSwipePhase.Commit : SpaceSwipePhase.Cancel,
            spaceDirection, spaceProgress);
        spaceDirection = SwipeDirection.None;
        spaceThresholdMet = false;
    }

    internal void Invalidate()
    {
        Space = default;
        FinishSpace(commit: false);
        consumed = true;
    }
}
