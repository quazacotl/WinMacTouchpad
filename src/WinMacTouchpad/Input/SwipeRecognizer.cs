namespace WinMacTouchpad.Input;

internal readonly record struct TouchContact(uint Id, double X, double Y, bool IsDown, bool IsConfident);

internal sealed class SwipeRecognizer
{
    private const int FingerCount = 4;
    private const double SwipeDistance = 0.10;
    private const double MinimumFingerDistance = 0.025;
    private const double RejectDistance = 0.08;
    private const double HorizontalRatio = 1.5;

    private readonly TouchContact[] startingPoints = new TouchContact[FingerCount];
    private bool tracking;
    private bool consumed;

    internal int Read(ReadOnlySpan<TouchContact> contacts)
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
            tracking = consumed = false;
            return 0;
        }

        if (consumed)
            return 0;

        if (down > FingerCount || (tracking && confident != FingerCount))
            Invalidate();

        if (consumed || confident != FingerCount)
            return 0;

        if (!tracking)
        {
            fingers.CopyTo(startingPoints);
            tracking = true;
            return 0;
        }

        Span<double> offsets = stackalloc double[FingerCount];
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
                return 0;
            }

            var start = startingPoints[startIndex];
            offsets[index] = finger.X - start.X;
            sumX += offsets[index];
            sumY += finger.Y - start.Y;
        }

        var x = sumX / FingerCount;
        var y = sumY / FingerCount;
        if (Math.Abs(y) >= RejectDistance && Math.Abs(x) < HorizontalRatio * Math.Abs(y))
        {
            Invalidate();
            return 0;
        }

        if (Math.Abs(x) < SwipeDistance || Math.Abs(x) < HorizontalRatio * Math.Abs(y))
            return 0;

        var sign = Math.Sign(x);
        foreach (var offset in offsets)
        {
            if (sign * offset < MinimumFingerDistance)
                return 0;
        }

        Invalidate();
        return -sign; // Movement to the left reveals the next set.
    }

    internal void Invalidate() => consumed = true;
}
