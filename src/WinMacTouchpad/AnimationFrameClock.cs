using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinMacTouchpad;

internal sealed class AnimationFrameClock : IDisposable
{
    private const int FrameInterval = 7;
    private const uint HighResolution = 0x00000002;
    private const uint SynchronizeAndModify = 0x00100002;
    private readonly Control host;
    private readonly Action tick;
    private readonly MethodInvoker dispatch;
    private readonly TimerSignal signal;
    private readonly RegisteredWaitHandle wait;
    private int framePending;
    private int disposed;

    private AnimationFrameClock(Control host, Action tick, TimerSignal signal)
    {
        this.host = host;
        this.tick = tick;
        this.signal = signal;
        dispatch = Dispatch;
        wait = ThreadPool.UnsafeRegisterWaitForSingleObject(signal, QueueFrame, null, Timeout.Infinite, executeOnlyOnce: false);
    }

    internal static AnimationFrameClock? TryStart(Control host, Action tick)
    {
        var handle = CreateWaitableTimerExW(0, 0, HighResolution, SynchronizeAndModify);
        var firstFrame = -FrameInterval * TimeSpan.TicksPerMillisecond;
        if (handle.IsInvalid || !SetWaitableTimer(handle, in firstFrame, FrameInterval, 0, 0, false))
        {
            handle.Dispose();
            return null;
        }

        return new AnimationFrameClock(host, tick, new TimerSignal(handle));
    }

    private void QueueFrame(object? state, bool timedOut)
    {
        // Пока UI обрабатывает кадр, лишние уведомления не копятся.
        if (Volatile.Read(ref disposed) != 0 || Interlocked.Exchange(ref framePending, 1) != 0)
            return;

        try
        {
            host.BeginInvoke(dispatch);
        }
        catch (InvalidOperationException)
        {
            // Окно могло закрыться после сигнала таймера.
            Volatile.Write(ref framePending, 0);
        }
    }

    private void Dispatch()
    {
        try
        {
            if (Volatile.Read(ref disposed) == 0)
                tick();
        }
        finally
        {
            Volatile.Write(ref framePending, 0);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;

        wait.Unregister(null);
        signal.Dispose();
    }

    private sealed class TimerSignal : WaitHandle
    {
        internal TimerSignal(SafeWaitHandle handle) => SafeWaitHandle = handle;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period,
        nint completion, nint argument, [MarshalAs(UnmanagedType.Bool)] bool resume);
}
