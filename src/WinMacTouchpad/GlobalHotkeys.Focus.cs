using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace WinMacTouchpad;

internal sealed partial class GlobalHotkeys
{
    private const int FocusSignalId = 0x4F24;
    private const ushort FocusSignalKey = 0x87; // VK_F24
    private const uint NoRepeat = 0x4000;
    private const uint KeyboardInputType = 1;
    private const uint KeyUp = 0x0002;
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
        if (!_focusSignalRegistered || !SendKey(FocusSignalKey))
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

    private static bool SendKey(ushort key)
    {
        NativeInput[] inputs =
        [
            KeyInput(key),
            KeyInput(key, KeyUp),
        ];
        var size = Marshal.SizeOf<NativeInput>();
        var sent = SendInput((uint)inputs.Length, inputs, size);
        return sent == inputs.Length || (sent == 1 && SendInput(1, [inputs[1]], size) == 1);
    }

    internal static bool TryOpenTaskView()
    {
        const ushort windowsKey = (ushort)Keys.LWin;
        const ushort tab = (ushort)Keys.Tab;
        const uint extendedKey = 0x0001;
        if (GetAsyncKeyState(tab) < 0 || BlockingKeys.Any(key => GetAsyncKeyState(key) < 0))
            return false;

        NativeInput[] inputs =
        [
            KeyInput(windowsKey, extendedKey),
            KeyInput(tab),
            KeyInput(tab, KeyUp),
            KeyInput(windowsKey, extendedKey | KeyUp),
        ];
        var size = Marshal.SizeOf<NativeInput>();
        var sent = SendInput((uint)inputs.Length, inputs, size);
        if (sent == inputs.Length)
            return true;
        if (sent == 0)
            return false;

        // Если Windows приняла часть последовательности, отпускаем уже нажатые клавиши.
        NativeInput[] releases = sent == 2 ? inputs[2..] : [inputs[^1]];
        var released = SendInput((uint)releases.Length, releases, size);
        return sent >= 2 && released == releases.Length;
    }

    internal static bool TryCloseTaskView(nint taskView)
    {
        const ushort escape = (ushort)Keys.Escape;
        return taskView != 0 && GetAsyncKeyState(escape) >= 0 && !BlockingKeys.Any(key => GetAsyncKeyState(key) < 0) &&
            WindowSetsNative.GetForegroundWindow() == taskView && SendKey(escape);
    }

    private static NativeInput KeyInput(ushort key, uint flags = 0) =>
        new() { Type = KeyboardInputType, Data = new() { Keyboard = new() { Key = key, Flags = flags } } };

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
