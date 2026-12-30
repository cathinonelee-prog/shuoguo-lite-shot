using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace SnapPin.App.Services;

/// <summary>
/// Tray icon implemented directly with Shell_NotifyIcon, independent of WinForms
/// and driven by the WPF dispatcher. Verified on Windows 11 with a Medium-integrity
/// process (Windows denies Low-integrity processes access to the taskbar tray).
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const int WmApp = 0x8000;
    private const int WmTrayIcon = WmApp + 1;
    private const uint TrayIconId = 0x5350;

    private const uint NimAdd = 0;
    private const uint NimModify = 1;
    private const uint NimDelete = 2;

    private const uint NifMessage = 0x01;
    private const uint NifIcon = 0x02;
    private const uint NifTip = 0x04;
    private const uint NifInfo = 0x10;

    private const uint NiifInfo = 0x01;
    private const uint NiifWarning = 0x02;

    private const int WmLButtonUp = 0x0202;
    private const int WmRButtonUp = 0x0205;
    private const int WmContextMenu = 0x007B;

    private readonly HwndSource _source;
    private readonly uint _taskbarCreatedMessage;
    private Icon _icon;
    private bool _ownsIcon;
    private bool _disposed;
    private bool _shown;
    private string _hotkeyDisplay = "Ctrl + Shift + A";
    private string _pinHotkeyDisplay = "Alt + Shift + V";
    private ContextMenu? _openMenu;

    public TrayIconService()
    {
        _icon = LoadIcon(out _ownsIcon);
        _taskbarCreatedMessage = NativeMethods.RegisterWindowMessageW("TaskbarCreated");

        var parameters = new HwndSourceParameters("SnapPinTraySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = 0,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public event Action? ScreenshotRequested;
    public event Action? LongScreenshotRequested;
    public event Action? PinClipboardRequested;
    public event Action? HomeRequested;
    public event Action? SettingsRequested;
    public event Action? CheckForUpdatesRequested;
    public event Action? ExitRequested;

    public void UpdateHotkeys(string screenshotDisplay, string pinDisplay)
    {
        _hotkeyDisplay = screenshotDisplay;
        _pinHotkeyDisplay = pinDisplay;
    }

    public void Show()
    {
        if (_disposed || _shown)
        {
            return;
        }

        _shown = TryAddIcon();
        Log.Info(_shown
            ? "Tray icon added via Shell_NotifyIcon."
            : "Shell_NotifyIcon NIM_ADD failed; the tray icon is not available.");
    }

    public void ShowBalloon(string title, string text, bool warning = false)
    {
        if (_disposed)
        {
            return;
        }

        if (!_shown)
        {
            Show();
            if (!_shown)
            {
                return;
            }
        }

        try
        {
            var data = CreateData(NifInfo);
            data.szInfoTitle = Truncate(title, 63);
            data.szInfo = Truncate(text, 255);
            data.dwInfoFlags = warning ? NiifWarning : NiifInfo;
            data.uVersionOrTimeout = 5000;
            if (!NativeMethods.Shell_NotifyIconW(NimModify, ref data))
            {
                Log.Error($"Shell_NotifyIcon NIM_MODIFY (balloon) failed: Win32 error {Marshal.GetLastWin32Error()}.");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Unable to show tray balloon.", ex);
        }
    }

    private bool TryAddIcon()
    {
        if (AddIconWithCurrentHandle())
        {
            return true;
        }

        // Be defensive: retry once with a stock system icon if our custom icon
        // was rejected by the shell.
        if (_ownsIcon)
        {
            _icon.Dispose();
            _icon = SystemIcons.Application;
            _ownsIcon = false;
            if (AddIconWithCurrentHandle())
            {
                Log.Info("Tray icon fallback icon added.");
                return true;
            }
        }

        return false;
    }

    private bool AddIconWithCurrentHandle()
    {
        var data = CreateData(NifMessage | NifIcon | NifTip);
        data.uCallbackMessage = WmTrayIcon;
        data.hIcon = _icon.Handle;
        data.szTip = Brand.DisplayName + " · 截图与贴图";
        if (NativeMethods.Shell_NotifyIconW(NimAdd, ref data))
        {
            return true;
        }

        Log.Error($"Shell_NotifyIcon NIM_ADD failed: Win32 error {Marshal.GetLastWin32Error()}.");
        return false;
    }

    private NativeMethods.NOTIFYICONDATAW CreateData(uint flags)
    {
        return new NativeMethods.NOTIFYICONDATAW
        {
            cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONDATAW>(),
            hWnd = _source.Handle,
            uID = TrayIconId,
            uFlags = flags,
            szTip = string.Empty,
            szInfo = string.Empty,
            szInfoTitle = string.Empty,
        };
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_disposed)
        {
            return IntPtr.Zero;
        }

        if (_taskbarCreatedMessage != 0 && unchecked((uint)message) == _taskbarCreatedMessage)
        {
            // Explorer restarted: the old notification icon is gone.
            _shown = TryAddIcon();
            Log.Info($"TaskbarCreated received; tray icon re-added={_shown}.");
            return IntPtr.Zero;
        }

        if (message != WmTrayIcon)
        {
            return IntPtr.Zero;
        }

        int mouseMessage = (int)(lParam.ToInt64() & 0xFFFF);
        if (mouseMessage == WmLButtonUp)
        {
            handled = true;
            HomeRequested?.Invoke();
        }
        else if (mouseMessage == WmRButtonUp || mouseMessage == WmContextMenu)
        {
            handled = true;
            ShowContextMenu();
        }

        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        try
        {
            if (_openMenu is not null)
            {
                _openMenu.IsOpen = false;
                return;
            }

            var menu = new ContextMenu
            {
                Placement = PlacementMode.MousePoint,
            };
            if (Application.Current?.TryFindResource("UiFontFamily") is System.Windows.Media.FontFamily font)
            {
                menu.FontFamily = font;
            }

            menu.FontSize = 12.5;
            var screenshot = CreateMenuItem($"截图    {_hotkeyDisplay}", () => ScreenshotRequested?.Invoke());
            menu.Items.Add(screenshot);
            menu.Items.Add(CreateMenuItem($"贴图    {_pinHotkeyDisplay}", () => PinClipboardRequested?.Invoke()));
            menu.Items.Add(CreateMenuItem("长截图", () => LongScreenshotRequested?.Invoke()));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateMenuItem("打开主界面", () => HomeRequested?.Invoke()));
            menu.Items.Add(CreateMenuItem("设置", () => SettingsRequested?.Invoke()));
            menu.Items.Add(CreateMenuItem("检查更新", () => CheckForUpdatesRequested?.Invoke()));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateMenuItem($"退出 {Brand.DisplayName}", () => ExitRequested?.Invoke()));

            menu.Closed += (_, _) =>
            {
                if (ReferenceEquals(_openMenu, menu))
                {
                    _openMenu = null;
                }
            };
            _openMenu = menu;
            menu.IsOpen = true;
        }
        catch (Exception ex)
        {
            Log.Error("Unable to open the tray context menu.", ex);
        }
    }

    private static MenuItem CreateMenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static Icon LoadIcon(out bool ownsIcon)
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/SnapPin.ico", UriKind.Absolute));
            if (resource?.Stream is { } stream)
            {
                using (stream)
                {
                    var icon = new Icon(stream);
                    ownsIcon = true;
                    return icon;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Unable to load the tray icon.", ex);
        }

        ownsIcon = false;
        return SystemIcons.Application;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_openMenu is not null)
        {
            _openMenu.IsOpen = false;
            _openMenu = null;
        }

        if (_shown)
        {
            var data = CreateData(0);
            NativeMethods.Shell_NotifyIconW(NimDelete, ref data);
            _shown = false;
        }

        _source.RemoveHook(WndProc);
        _source.Dispose();
        if (_ownsIcon)
        {
            _icon.Dispose();
        }
    }
}
