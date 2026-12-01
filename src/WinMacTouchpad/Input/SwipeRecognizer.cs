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

internal sealed class SwipeRecognizer
{
    private const int OverviewFingerCount = 2;
    private const int FourFingerCount = 4;
    private const double SwipeDistance = 0.10;
    private const double MinimumFingerDistance = 0.025;
    private const double RejectDistance = 0.08;
    private const double AxisRatio = 1.5;

    private readonly TouchContact[] startingPoints = new TouchContact[FourFingerCount];
    private int fingerCount;
    private bool overviewWasOpen;
    private bool twoFingerBlocked;
    private bool trackingDown;
    private bool consumed;

    internal SwipeDirection Read(ReadOnlySpan<TouchContact> contacts, bool overviewOpen = false)
    {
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
            fingerCount = 0;
            overviewWasOpen = twoFingerBlocked = trackingDown = consumed = false;
            return SwipeDirection.None;
        }

        if (consumed)
            return SwipeDirection.None;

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
            var startIndex = 0;
            while (startIndex < fingerCount && startingPoints[startIndex].Id != finger.Id)
                startIndex++;

            if (startIndex == fingerCount)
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
        if (trackingDown || (Math.Abs(y) >= RejectDistance && !horizontal))
        {
            // У Precision Touchpad положительное направление Y идёт от верхнего края вниз.
            if (fingerCount == OverviewFingerCount || y < RejectDistance || y < AxisRatio * Math.Abs(x))
            {
                Invalidate();
                return SwipeDirection.None;
            }

            trackingDown = true;
            if (y < SwipeDistance || !AllMoved(offsetsY, 1))
                return SwipeDirection.None;

            Invalidate();
            return SwipeDirection.Down;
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

    private static bool AllMoved(ReadOnlySpan<double> offsets, int sign)
    {
        foreach (var offset in offsets)
        {
            if (sign * offset < MinimumFingerDistance)
                return false;
        }

        return true;
    }

    internal void Invalidate() => consumed = true;
}
