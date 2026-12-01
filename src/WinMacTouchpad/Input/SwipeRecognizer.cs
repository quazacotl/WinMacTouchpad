namespace WinMacTouchpad.Input;

internal readonly record struct TouchContact(uint Id, double X, double Y, bool IsDown, bool IsConfident);

internal enum SwipeDirection
{
    None,
    Left,
    Right,
    Down
}

internal sealed class SwipeRecognizer
{
    private const int FingerCount = 4;
    private const double SwipeDistance = 0.10;
    private const double MinimumFingerDistance = 0.025;
    private const double RejectDistance = 0.08;
    private const double AxisRatio = 1.5;

    private readonly TouchContact[] startingPoints = new TouchContact[FingerCount];
    private bool tracking;
    private bool trackingDown;
    private bool consumed;

    internal SwipeDirection Read(ReadOnlySpan<TouchContact> contacts)
    {
        Span<TouchContact> fingers = stackalloc TouchContact[FingerCount];
        var down = 0;
        var confident = 0;
        foreach (var contact in contacts)
        {
            if (!contact.IsDown)
                continue;

            down++;
            if (contact.IsConfident && confident < FingerCount)
                fingers[confident++] = contact;
        }

        if (down == 0)
        {
            tracking = trackingDown = consumed = false;
            return SwipeDirection.None;
        }

        if (consumed)
            return SwipeDirection.None;

        if (down > FingerCount || (tracking && confident != FingerCount))
            Invalidate();

        if (consumed || confident != FingerCount)
            return SwipeDirection.None;

        if (!tracking)
        {
            fingers.CopyTo(startingPoints);
            tracking = true;
            return SwipeDirection.None;
        }

        Span<double> offsetsX = stackalloc double[FingerCount];
        Span<double> offsetsY = stackalloc double[FingerCount];
        double sumX = 0, sumY = 0;
        for (var index = 0; index < fingers.Length; index++)
        {
            var finger = fingers[index];
            var startIndex = 0;
            while (startIndex < FingerCount && startingPoints[startIndex].Id != finger.Id)
                startIndex++;

            if (startIndex == FingerCount)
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

        var x = sumX / FingerCount;
        var y = sumY / FingerCount;
        var horizontal = Math.Abs(x) >= AxisRatio * Math.Abs(y);
        if (trackingDown || (Math.Abs(y) >= RejectDistance && !horizontal))
        {
            // У Precision Touchpad положительное направление Y идёт от верхнего края вниз.
            if (y < RejectDistance || y < AxisRatio * Math.Abs(x))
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
