using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using SnapPin.App.Capture;
using SnapPin.App.Models;
using SnapPin.App.Services;
using SnapPin.Core.Imaging;

namespace SnapPin.App;

public partial class App : Application
{
    private const string ActivateEventName = @"Local\SnapPin.Activate";
    private const string MutexName = @"Local\SnapPin.SingleInstance";

    private Mutex? _mutex;
    private bool _ownsMutex;
    private EventWaitHandle? _activateEvent;
    private RegisteredWaitHandle? _activateWait;
    private TrayIconService? _tray;
    private GlobalHotkeyService? _hotkey;
    private GlobalHotkeyService? _pinHotkey;
    private SettingsStore? _settingsStore;
    private AppSettings _settings = new();
    private HomeWindow? _homeWindow;
    private SettingsWindow? _settingsWindow;
    private UpdateWindow? _updateWindow;
    private OverlayWindow? _overlayWindow;
    private LongCaptureWindow? _longCaptureWindow;
    private bool _captureSessionActive;
    private bool _hotkeyRegistered;
    private bool _pinHotkeyRegistered;
    private bool _isExiting;
    private bool _started;
    private bool _checkingForUpdate;
    private DateTime _lastTrayHintUtc = DateTime.MinValue;

    public bool IsExiting => _isExiting;
    public AppSettings Settings => _settings;
    public string? HotkeyWarning { get; private set; }
    public string? PinHotkeyWarning { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        UpdateApplyResult? applyResult = UpdateService.TryApplyUpdateFromArgs(e.Args);
        if (applyResult is not null)
        {
            if (applyResult.ExitCode != 0)
            {
                try
                {
                    MessageBox.Show(
                        "自动更新失败：" + (applyResult.Error ?? "未知错误") + "。请重新下载安装包。",
                        Brand.DisplayName,
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not show the auto-update failure dialog.", ex);
                }
            }

            Shutdown(applyResult.ExitCode);
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Unhandled exception on a background thread.", args.ExceptionObject as Exception);

        try
        {
            InitializeInstance(e.Args);
        }
        catch (Exception ex)
        {
            Log.Error("Application startup failed.", ex);
            ShowError($"{Brand.DisplayName} 启动失败：" + ex.Message);
            _isExiting = true;
            Shutdown(1);
        }
    }

    private void InitializeInstance(string[] args)
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out _ownsMutex);
        if (!_ownsMutex)
        {
            try
            {
                using var activateEvent = EventWaitHandle.OpenExisting(ActivateEventName);
                activateEvent.Set();
            }
            catch (Exception ex)
            {
                Log.Error("Could not signal the running SnapPin instance.", ex);
            }

            Shutdown();
            return;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        _activateWait = ThreadPool.RegisterWaitForSingleObject(
            _activateEvent,
            (_, _) => Dispatcher.BeginInvoke(new Action(ShowHome)),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        _settingsStore = new SettingsStore();
        _settings = _settingsStore.Load();

        _tray = new TrayIconService();
        _tray.ScreenshotRequested += () => StartCapture(longIntent: false);
        _tray.LongScreenshotRequested += () => StartCapture(longIntent: true);
        _tray.PinClipboardRequested += PinFromClipboard;
        _tray.HomeRequested += ShowHome;
        _tray.SettingsRequested += ShowSettings;
        _tray.CheckForUpdatesRequested += () => _ = CheckForUpdatesManuallyAsync();
        _tray.ExitRequested += ExitApplication;
        _tray.UpdateHotkeys(_settings.Hotkey.Display, _settings.PinHotkey.Display);
        _tray.Show();

        _hotkey = new GlobalHotkeyService();
        _hotkey.Pressed += (_, _) => StartCapture(longIntent: false);
        _pinHotkey = new GlobalHotkeyService("SnapPinPinHotkeySink");
        _pinHotkey.Pressed += (_, _) => PinFromClipboard();
        RegisterConfiguredHotkeys(showBalloonOnFailure: true);
        StartupService.SetEnabled(_settings.LaunchAtStartup);
        _started = true;

        var background = args.Any(arg => string.Equals(arg, "--background", StringComparison.OrdinalIgnoreCase));
        if (background)
        {
            _tray.ShowBalloon(
                $"{Brand.DisplayName} 已在后台运行",
                $"按 {_settings.Hotkey.Display} 截图；按 {_settings.PinHotkey.Display} 把剪贴板图片贴出来。");
        }
        else
        {
            ShowHome();
        }

        Log.Info(
            $"{Brand.DisplayName} started. Screenshot hotkey registered={_hotkeyRegistered} ({_settings.Hotkey.Display}); " +
            $"pin hotkey registered={_pinHotkeyRegistered} ({_settings.PinHotkey.Display}).");
        if (_settings.AutoCheckForUpdates)
        {
            _ = RunStartupUpdateCheckAsync();
        }
        else
        {
            Log.Info("Startup update check is disabled in settings.");
        }
    }

    public void BeginUpdateRestart()
    {
        if (_isExiting || !_settings.AutoCheckForUpdates)
        {
            return;
        }

        _isExiting = true;
        Shutdown(0);
    }

    private async Task RunStartupUpdateCheckAsync()
    {
        await Task.Delay(2400);
        if (_isExiting)
        {
            return;
        }

        await CheckForUpdatesAsync(manual: false);
    }

    public Task CheckForUpdatesManuallyAsync() => CheckForUpdatesAsync(manual: true);

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (_updateWindow is not null)
        {
            if (manual)
            {
                _updateWindow.Activate();
            }

            return;
        }

        if (_checkingForUpdate)
        {
            if (manual)
            {
                ShowInfo("正在检查更新，请稍候…");
            }

            return;
        }

        if (_isExiting || (!manual && _captureSessionActive))
        {
            return;
        }

        _checkingForUpdate = true;
        try
        {
            UpdateInfo? info = await UpdateService.CheckForUpdateAsync();
            if (_isExiting)
            {
                return;
            }

            if (info is null)
            {
                if (manual)
                {
                    ShowInfo($"当前已是最新版本（{UpdateService.CurrentVersion}）。");
                }

                return;
            }

            if (_captureSessionActive)
            {
                Log.Info("Update available, but a capture session is active; deferring the prompt.");
                return;
            }

            if (_updateWindow is not null)
            {
                return;
            }

            _updateWindow = new UpdateWindow(info, this);
            _updateWindow.Closed += (_, _) => _updateWindow = null;
            _updateWindow.Show();
            _updateWindow.Activate();
        }
        catch (Exception ex)
        {
            Log.Error("Failed to check for updates.", ex);
            if (manual)
            {
                ShowError("检查更新失败：" + ex.Message + "\n请确认网络或 VPN 连接后重试。");
            }
        }
        finally
        {
            _checkingForUpdate = false;
        }
    }

    private void RegisterConfiguredHotkeys(bool showBalloonOnFailure)
    {
        _hotkeyRegistered = _hotkey is not null && _hotkey.Register(_settings.Hotkey);
        HotkeyWarning = _hotkeyRegistered
            ? null
            : $"截图快捷键 {_settings.Hotkey.Display} 已被其他程序占用，请在设置中更换。";
        _pinHotkeyRegistered = _pinHotkey is not null && _pinHotkey.Register(_settings.PinHotkey);
        PinHotkeyWarning = _pinHotkeyRegistered
            ? null
            : $"贴图快捷键 {_settings.PinHotkey.Display} 已被其他程序占用，请在设置中更换。";
        if (showBalloonOnFailure)
        {
            if (!_hotkeyRegistered)
            {
                _tray?.ShowBalloon("截图快捷键被占用", HotkeyWarning!, warning: true);
            }

            if (!_pinHotkeyRegistered)
            {
                _tray?.ShowBalloon("贴图快捷键被占用", PinHotkeyWarning!, warning: true);
            }
        }

        UpdateHomeWindowShortcuts();
    }

    private void UpdateHomeWindowShortcuts()
    {
        if (_homeWindow is null)
        {
            return;
        }

        var warnings = new List<string>();
        if (HotkeyWarning is not null)
        {
            warnings.Add(HotkeyWarning);
        }

        if (PinHotkeyWarning is not null)
        {
            warnings.Add(PinHotkeyWarning);
        }

        _homeWindow.UpdateShortcuts(
            _settings.Hotkey.Display,
            _settings.PinHotkey.Display,
            warnings.Count > 0 ? string.Join(" ", warnings) : null);
    }

    public void ShowHome()
    {
        if (_captureSessionActive)
        {
            return;
        }

        ShowHomeCore(activate: true);
    }

    /// <summary>
    /// Shows the home window. Restoring after a capture uses activate=false so
    /// that a preview or pinned window keeps keyboard focus.
    /// </summary>
    private void ShowHomeCore(bool activate)
    {
        if (_isExiting || !_started || _captureSessionActive)
        {
            return;
        }

        if (_homeWindow is null)
        {
            _homeWindow = new HomeWindow();
            _homeWindow.Closed += (_, _) => _homeWindow = null;
        }

        UpdateHomeWindowShortcuts();
        if (!_homeWindow.IsVisible)
        {
            _homeWindow.ShowActivated = activate;
            _homeWindow.Show();
        }

        if (_homeWindow.WindowState == WindowState.Minimized)
        {
            _homeWindow.WindowState = WindowState.Normal;
        }

        if (activate)
        {
            _homeWindow.Activate();
            _homeWindow.Focus();
        }
    }

    public void NotifyHomeHidden()
    {
        if (_tray is null || _isExiting)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - _lastTrayHintUtc).TotalSeconds < 15)
        {
            return;
        }

        _lastTrayHintUtc = now;
        _tray.ShowBalloon(
            $"{Brand.DisplayName} 仍在后台运行",
            $"主界面已隐藏。再次运行 {Brand.ExecutableName}，或右键托盘图标，可重新打开主界面和设置。");
    }

    public void ShowSettings()
    {
        if (_isExiting)
        {
            return;
        }

        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, this);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public bool ApplySettings(AppSettings candidate)
    {
        if (_hotkey is null || _pinHotkey is null || _settingsStore is null)
        {
            return false;
        }

        var previous = _settings;
        if (candidate.Hotkey.Modifiers == candidate.PinHotkey.Modifiers &&
            candidate.Hotkey.VirtualKey == candidate.PinHotkey.VirtualKey)
        {
            ShowError("截图和贴图的快捷键不能使用同一个组合，请分别选择。");
            return false;
        }

        // Unregister both first so the user can even swap the two combinations.
        _hotkey.Unregister();
        _pinHotkey.Unregister();
        if (!_hotkey.Register(candidate.Hotkey))
        {
            RestorePreviousHotkeys(previous);
            ShowError($"截图快捷键 {candidate.Hotkey.Display} 已被其他程序占用，请换一个组合。");
            return false;
        }

        if (!_pinHotkey.Register(candidate.PinHotkey))
        {
            _hotkey.Unregister();
            RestorePreviousHotkeys(previous);
            ShowError($"贴图快捷键 {candidate.PinHotkey.Display} 已被其他程序占用，请换一个组合。");
            return false;
        }

        try
        {
            _settingsStore.Save(candidate);
        }
        catch (Exception ex)
        {
            Log.Error("Failed to save settings.", ex);
            _hotkey.Unregister();
            _pinHotkey.Unregister();
            RestorePreviousHotkeys(previous);
            ShowError("保存设置失败：" + ex.Message);
            return false;
        }

        _settings = candidate;
        _hotkeyRegistered = true;
        _pinHotkeyRegistered = true;
        HotkeyWarning = null;
        PinHotkeyWarning = null;
        _tray?.UpdateHotkeys(candidate.Hotkey.Display, candidate.PinHotkey.Display);
        UpdateHomeWindowShortcuts();
        StartupService.SetEnabled(candidate.LaunchAtStartup);
        Log.Info(
            $"Settings applied. Screenshot hotkey: {candidate.Hotkey.Display}; pin hotkey: {candidate.PinHotkey.Display}; " +
            $"launch at startup: {candidate.LaunchAtStartup}; automatic update check: {candidate.AutoCheckForUpdates}.");
        return true;
    }

    private void RestorePreviousHotkeys(AppSettings previous)
    {
        _hotkeyRegistered = _hotkey is not null && _hotkey.Register(previous.Hotkey);
        _pinHotkeyRegistered = _pinHotkey is not null && _pinHotkey.Register(previous.PinHotkey);
        HotkeyWarning = _hotkeyRegistered ? null : $"截图快捷键 {previous.Hotkey.Display} 已被其他程序占用。";
        PinHotkeyWarning = _pinHotkeyRegistered ? null : $"贴图快捷键 {previous.PinHotkey.Display} 已被其他程序占用。";
        UpdateHomeWindowShortcuts();
    }

    public async void StartCapture(bool longIntent)
    {
        if (_isExiting || _captureSessionActive || _hotkey is null)
        {
            return;
        }

        _captureSessionActive = true;

        try
        {
            if (_homeWindow is { IsVisible: true })
            {
                var homeHandle = new WindowInteropHelper(_homeWindow).Handle;
                _homeWindow.Hide();
                if (homeHandle != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(homeHandle, NativeMethods.SW_HIDE);
                }

                // Hide() alone is asynchronous from the compositor's point of
                // view; without yielding, the very next CopyFromScreen can
                // still contain the home window. Give WPF/DWM a beat first.
                await Dispatcher.Yield(DispatcherPriority.Background);
                await Task.Delay(160);
            }

            var monitor = MonitorService.GetMonitorFromCursor();
            var screenshot = ScreenCaptureService.Capture(monitor.Bounds);
            var overlay = new OverlayWindow(monitor, screenshot, longIntent);
            _overlayWindow = overlay;
            overlay.Closed += (_, _) =>
            {
                _overlayWindow = null;
                _captureSessionActive = _longCaptureWindow is not null;
            };
            overlay.Show();
        }
        catch (Exception ex)
        {
            _overlayWindow = null;
            _captureSessionActive = false;
            Log.Error("Could not start a region capture.", ex);
            ShowError("无法开始截图：" + ex.Message);
        }
    }

    public void PinFromClipboard()
    {
        if (_isExiting || _captureSessionActive)
        {
            return;
        }

        try
        {
            if (!ClipboardService.TryGetImage(out var image, out var error) || image is null)
            {
                _tray?.ShowBalloon("无法贴图", error ?? "剪贴板里没有图片。", warning: true);
                return;
            }

            PinWindow.ShowPinned(image, monitor: MonitorService.GetMonitorFromCursor());
            Log.Info($"Pinned clipboard image: {image.Width}x{image.Height}.");
        }
        catch (Exception ex)
        {
            Log.Error("Failed to pin the clipboard image.", ex);
            ShowError("贴图失败：" + ex.Message);
        }
    }

    public bool StartLongCapture(PixelRect region, ImageBuffer initialFrame)
    {
        if (_isExiting || _longCaptureWindow is not null)
        {
            return false;
        }

        try
        {
            var monitor = MonitorService.GetMonitorFromRect(region);
            var window = new LongCaptureWindow(region, initialFrame, monitor);
            _longCaptureWindow = window;
            window.Closed += (_, _) =>
            {
                _longCaptureWindow = null;
                _captureSessionActive = false;
            };
            _captureSessionActive = true;
            window.Show();
            return true;
        }
        catch (Exception ex)
        {
            _longCaptureWindow = null;
            _captureSessionActive = _overlayWindow is not null;
            Log.Error("Could not start long screenshot capture.", ex);
            ShowError("无法开始长截图：" + ex.Message);

            return false;
        }
    }

    public void ShowError(string message)
    {
        try
        {
            var owner = Windows.OfType<Window>().FirstOrDefault(window => window.IsActive && window.IsVisible);
            if (owner is not null)
            {
                MessageBox.Show(owner, message, Brand.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(message, Brand.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Failed to show an error dialog.", ex);
        }
    }

    private void ShowInfo(string message)
    {
        try
        {
            var owner = Windows.OfType<Window>().FirstOrDefault(window => window.IsActive && window.IsVisible);
            if (owner is not null)
            {
                MessageBox.Show(owner, message, Brand.DisplayName, MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(message, Brand.DisplayName, MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Failed to show an information dialog.", ex);
        }
    }

    public void ExitApplication()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _isExiting = true;
        _tray?.Dispose();
        _tray = null;
        _hotkey?.Dispose();
        _hotkey = null;
        _pinHotkey?.Dispose();
        _pinHotkey = null;
        _activateWait?.Unregister(null);
        _activateWait = null;
        _activateEvent?.Dispose();
        _activateEvent = null;
        if (_ownsMutex)
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // The mutex may already have been abandoned during shutdown.
            }
        }

        _mutex?.Dispose();
        _mutex = null;
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled UI exception.", e.Exception);
        e.Handled = true;
        ShowError($"{Brand.DisplayName} 遇到一个未预期的问题：" + e.Exception.Message);
    }
}
