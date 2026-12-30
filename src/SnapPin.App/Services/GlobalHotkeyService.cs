using System.Windows.Input;
using System.Windows.Interop;
using SnapPin.App.Models;

namespace SnapPin.App.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyId = 0x534E;
    private readonly HwndSource _source;
    private bool _registered;
    private bool _disposed;

    public GlobalHotkeyService(string windowName = "SnapPinHotkeySink")
    {
        var parameters = new HwndSourceParameters(windowName)
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = 0,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public event EventHandler? Pressed;

    public bool Register(HotkeyOption option)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Unregister();

        uint modifiers = ToNativeModifiers(option.Modifiers) | NativeMethods.MOD_NOREPEAT;
        _registered = NativeMethods.RegisterHotKey(_source.Handle, HotkeyId, modifiers, option.VirtualKey);
        return _registered;
    }

    public void Unregister()
    {
        if (!_registered)
        {
            return;
        }

        NativeMethods.UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    private static uint ToNativeModifiers(ModifierKeys modifiers)
    {
        uint result = 0;
        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            result |= NativeMethods.MOD_ALT;
        }

        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            result |= NativeMethods.MOD_CONTROL;
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            result |= NativeMethods.MOD_SHIFT;
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            result |= NativeMethods.MOD_WIN;
        }

        return result;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Unregister();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
