namespace WinMacTouchpad.Input;

internal enum DragPhase { None, Start, Move, End }

internal readonly record struct DragUpdate(DragPhase Phase, double Dx = 0, double Dy = 0);

internal readonly record struct GestureFrame(SwipeDirection Swipe = SwipeDirection.None, DragUpdate Drag = default,
    SpaceSwipeUpdate Space = default);

internal sealed class TouchpadGestures
{
    private readonly SwipeRecognizer swipe = new();
    private readonly ThreeFingerDrag drag = new();

    internal GestureFrame Read(ReadOnlySpan<TouchContact> contacts, ushort scanTime, bool overviewOpen = false,
        bool animateSpaces = true)
    {
        var dragUpdate = drag.Read(contacts, scanTime, enabled: !overviewOpen);
        if (dragUpdate.Phase == DragPhase.Start)
            swipe.Invalidate();

        var direction = swipe.Read(contacts, overviewOpen, animateSpaces);
        return new(direction, dragUpdate, swipe.Space);
    }

    internal GestureFrame Invalidate()
    {
        swipe.Invalidate();
        return new(Drag: drag.Cancel(), Space: swipe.Space);
    }

    private sealed class ThreeFingerDrag
    {
        private const int FingerCount = 3;
        // Scan Time — 16-битный счётчик с шагом в 100 мкс. Даём четвёртому пальцу 65 мс.
        private const int SettleTime = 650;
        private const double StartDistance = 0.012;

        private readonly TouchContact[] startingPoints = new TouchContact[FingerCount];
        private State state;
        private ushort startedAt;
        private double previousX;
        private double previousY;

        internal DragUpdate Read(ReadOnlySpan<TouchContact> contacts, ushort scanTime, bool enabled)
        {
            Span<TouchContact> fingers = stackalloc TouchContact[FingerCount];
            var count = 0;
            var allConfident = true;
            foreach (var contact in contacts)
            {
                if (!contact.IsDown)
                    continue;

                allConfident &= contact.IsConfident;
                if (count < FingerCount)
                    fingers[count] = contact;
                count++;
            }

            if (count == 0)
                return Stop(State.Idle);

            if (!enabled || !allConfident || count > FingerCount)
                return Cancel();

            if (state == State.Blocked)
                return default;

            if (count != FingerCount)
                return state == State.Idle ? default : Cancel();

            if (state == State.Idle)
            {
                fingers.CopyTo(startingPoints);
                startedAt = scanTime;
                previousX = previousY = 0;
                state = State.Waiting;
                return default;
            }

            Span<double> offsetsX = stackalloc double[FingerCount];
            Span<double> offsetsY = stackalloc double[FingerCount];
            double x = 0, y = 0;
            foreach (var finger in fingers)
            {
                var index = 0;
                while (index < FingerCount && startingPoints[index].Id != finger.Id)
                    index++;
                if (index == FingerCount)
                    return Cancel();

                offsetsX[index] = finger.X - startingPoints[index].X;
                offsetsY[index] = finger.Y - startingPoints[index].Y;
                x += offsetsX[index];
                y += offsetsY[index];
            }

            x /= FingerCount;
            y /= FingerCount;
            if (state == State.Waiting)
            {
                if (unchecked((ushort)(scanTime - startedAt)) < SettleTime)
                    return default;
                state = State.Ready;
            }

            var phase = DragPhase.Move;
            if (state == State.Ready)
            {
                var distanceSquared = x * x + y * y;
                if (distanceSquared < StartDistance * StartDistance)
                    return default;

                // Все три пальца должны двигаться в сторону общего смещения.
                for (var index = 0; index < FingerCount; index++)
                {
                    if (offsetsX[index] * x + offsetsY[index] * y < distanceSquared / 4)
                        return default;
                }

                phase = DragPhase.Start;
                state = State.Dragging;
            }

            var update = new DragUpdate(phase, x - previousX, y - previousY);
            previousX = x;
            previousY = y;
            return update;
        }

        internal DragUpdate Cancel() => Stop(State.Blocked);

        private DragUpdate Stop(State next)
        {
            var result = state == State.Dragging ? new DragUpdate(DragPhase.End) : default;
            state = next;
            return result;
        }

        private enum State { Idle, Waiting, Ready, Dragging, Blocked }
    }
}
