using System.Runtime.InteropServices;

namespace WinMacTouchpad;

internal sealed partial class GlobalHotkeys : NativeWindow, IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private const uint Modifiers = NoRepeat | 0x0001 | 0x0002 | 0x0004; // No repeat, Alt, Ctrl, Shift.
    private readonly Dictionary<int, Action> _actions = new();

    public GlobalHotkeys()
    {
        CreateHandle(new CreateParams { Caption = "WinMacTouchpad Hotkeys", Parent = new nint(-3) });
        _focusTimer.Tick += (_, _) => SendForegroundInputWhenReady();
    }

    public bool TryRegister(Keys key, Action action)
    {
        var id = (int)key;
        if (!RegisterHotKey(Handle, id, Modifiers, (uint)key))
        {
            return false;
        }

        _actions.Add(id, action);
        return true;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == HotkeyMessage && message.WParam == FocusSignalId)
        {
            CompleteForegroundInput();
            return;
        }

        if (message.Msg == HotkeyMessage && _actions.TryGetValue(message.WParam.ToInt32(), out var action))
        {
            action();
            return;
        }

        base.WndProc(ref message);
    }

    public void Dispose()
    {
        CancelForegroundInput();
        _focusTimer.Dispose();
        foreach (var id in _actions.Keys)
        {
            UnregisterHotKey(Handle, id);
        }

        _actions.Clear();
        DestroyHandle();
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);
}
