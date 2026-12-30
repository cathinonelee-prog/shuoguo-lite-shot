using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Services;

public sealed record MonitorInfo(IntPtr Handle, PixelRect Bounds, PixelRect WorkArea, string DeviceName);

public static class MonitorService
{
    public static MonitorInfo GetMonitorFromCursor()
    {
        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "无法读取鼠标位置。");
        }

        return FromHandle(NativeMethods.MonitorFromPoint(cursor, NativeMethods.MONITOR_DEFAULTTONEAREST));
    }

    public static MonitorInfo GetMonitorFromRect(PixelRect rect)
    {
        var nativeRect = new NativeMethods.RECT
        {
            Left = rect.X,
            Top = rect.Y,
            Right = rect.Right,
            Bottom = rect.Bottom,
        };
        return FromHandle(NativeMethods.MonitorFromRect(ref nativeRect, NativeMethods.MONITOR_DEFAULTTONEAREST));
    }

    public static MonitorInfo GetMonitorFromWindow(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return GetMonitorFromCursor();
        }

        return FromHandle(NativeMethods.MonitorFromWindow(handle, NativeMethods.MONITOR_DEFAULTTONEAREST));
    }

    private static MonitorInfo FromHandle(IntPtr monitor)
    {
        var info = new NativeMethods.MONITORINFOEX
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>(),
            szDevice = string.Empty,
        };

        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "无法读取显示器信息。");
        }

        var bounds = new PixelRect(
            info.rcMonitor.Left,
            info.rcMonitor.Top,
            info.rcMonitor.Width,
            info.rcMonitor.Height);
        var workArea = new PixelRect(
            info.rcWork.Left,
            info.rcWork.Top,
            info.rcWork.Width,
            info.rcWork.Height);
        return new MonitorInfo(monitor, bounds, workArea, info.szDevice ?? string.Empty);
    }
}
