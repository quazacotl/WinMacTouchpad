using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace WinMacTouchpad;

internal sealed partial class GlobalHotkeys
{
    private const int FocusSignalId = 0x4F24;
    private const ushort FocusSignalKey = 0x87; // VK_F24
    private const uint NoRepeat = 0x4000;
    private static readonly int[] BlockingKeys = [0x10, 0x11, 0x12, 0x5B, 0x5C, FocusSignalKey];
    private readonly Timer _focusTimer = new() { Interval = 25 };
    private Action? _foregroundAction;
    private nint _focusOrigin;
    private long _focusDeadline;
    private bool _focusSignalRegistered;

    internal void RequestForegroundInput(nint foreground, Action onInput)
    {
        CancelForegroundInput();
        if (foreground == 0)
        {
            return;
        }

        _focusOrigin = foreground;
        _foregroundAction = onInput;
        _focusDeadline = Environment.TickCount64 + 750;
        SendForegroundInputWhenReady();
        if (_foregroundAction is not null)
        {
            _focusTimer.Start();
        }
    }

    private void SendForegroundInputWhenReady()
    {
        if (_foregroundAction is null || Environment.TickCount64 >= _focusDeadline ||
            WindowSetsNative.GetForegroundWindow() != _focusOrigin)
        {
            CancelForegroundInput();
            return;
        }

        if (_focusSignalRegistered || BlockingKeys.Any(key => GetAsyncKeyState(key) < 0))
        {
            return;
        }

        // Регистрируем клавишу только на время запроса, чтобы Windows направила ввод нашей панели.
        _focusSignalRegistered = RegisterHotKey(Handle, FocusSignalId, NoRepeat, FocusSignalKey);
        if (!_focusSignalRegistered || !SendFocusSignal())
        {
            CancelForegroundInput();
        }
    }

    private void CompleteForegroundInput()
    {
        var action = _foregroundAction;
        var origin = _focusOrigin;
        var withinDeadline = Environment.TickCount64 < _focusDeadline;
        CancelForegroundInput();
        if (withinDeadline && WindowSetsNative.GetForegroundWindow() == origin)
        {
            action?.Invoke();
        }
    }

    internal void CancelForegroundInput()
    {
        _focusTimer.Stop();
        _foregroundAction = null;
        if (_focusSignalRegistered)
        {
            UnregisterHotKey(Handle, FocusSignalId);
            _focusSignalRegistered = false;
        }
    }

    private static bool SendFocusSignal()
    {
        const uint keyboard = 1;
        const uint keyUp = 2;
        NativeInput[] inputs =
        [
            new() { Type = keyboard, Data = new() { Keyboard = new() { Key = FocusSignalKey } } },
            new() { Type = keyboard, Data = new() { Keyboard = new() { Key = FocusSignalKey, Flags = keyUp } } },
        ];
        var size = Marshal.SizeOf<NativeInput>();
        var sent = SendInput((uint)inputs.Length, inputs, size);
        if (sent == 1)
        {
            SendInput(1, [inputs[1]], size);
        }

        return sent == inputs.Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        internal uint Type;
        internal InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] internal KeyboardInput Keyboard;
        [FieldOffset(0)] internal MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        internal ushort Key;
        internal ushort Scan;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        internal int X;
        internal int Y;
        internal uint MouseData;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, NativeInput[] inputs, int inputSize);
}
