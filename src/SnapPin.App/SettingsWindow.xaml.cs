using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SnapPin.App.Models;
using SnapPin.App.Services;

namespace SnapPin.App;

public partial class SettingsWindow : Window
{
    private enum CaptureTarget
    {
        None,
        Screenshot,
        Pin,
    }

    private readonly App _app;
    private HotkeyOption _screenshotHotkey;
    private HotkeyOption _pinHotkey;
    private CaptureTarget _capturing;

    public SettingsWindow(AppSettings current, App app)
    {
        _app = app;
        InitializeComponent();
        _screenshotHotkey = current.Hotkey;
        _pinHotkey = current.PinHotkey;
        StartupCheck.IsChecked = current.LaunchAtStartup;
        AutoUpdateCheck.IsChecked = current.AutoCheckForUpdates;
        VersionText.Text = $"版本 {UpdateService.CurrentVersion}";
        UpdateHotkeyUi();
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        Activate();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_capturing != CaptureTarget.None)
        {
            HandleRecordingKey(e);
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void HandleRecordingKey(KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        e.Handled = true;
        if (key == Key.Escape)
        {
            _capturing = CaptureTarget.None;
            ClearValidation();
            UpdateHotkeyUi();
            return;
        }

        if (IsModifierKey(key) || key == Key.None)
        {
            return;
        }

        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        var candidate = new HotkeyOption(Keyboard.Modifiers, virtualKey);
        if (!HotkeyCatalog.IsAcceptable(candidate))
        {
            ShowValidation("快捷键至少需要一个修饰键（Ctrl / Alt / Shift / Win）；F1–F24 可以单独使用。按 Esc 取消。");
            return;
        }

        HotkeyOption other = _capturing == CaptureTarget.Screenshot ? _pinHotkey : _screenshotHotkey;
        if (candidate.Modifiers == other.Modifiers && candidate.VirtualKey == other.VirtualKey)
        {
            ShowValidation("截图和贴图不能使用同一个快捷键，请换一个组合。");
            return;
        }

        if (_capturing == CaptureTarget.Screenshot)
        {
            _screenshotHotkey = candidate;
        }
        else
        {
            _pinHotkey = candidate;
        }

        _capturing = CaptureTarget.None;
        ClearValidation();
        UpdateHotkeyUi();
    }

    private static bool IsModifierKey(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
               Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private void OnScreenshotCaptureClick(object sender, RoutedEventArgs e) => BeginCapture(CaptureTarget.Screenshot);

    private void OnPinCaptureClick(object sender, RoutedEventArgs e) => BeginCapture(CaptureTarget.Pin);

    private void BeginCapture(CaptureTarget target)
    {
        _capturing = target;
        ClearValidation();
        UpdateHotkeyUi();
        Button button = target == CaptureTarget.Screenshot ? ScreenshotCaptureButton : PinCaptureButton;
        button.Focus();
        Keyboard.Focus(button);
    }

    private void OnResetScreenshotClick(object sender, RoutedEventArgs e) => ResetHotkey(CaptureTarget.Screenshot);

    private void OnResetPinClick(object sender, RoutedEventArgs e) => ResetHotkey(CaptureTarget.Pin);

    private void ResetHotkey(CaptureTarget target)
    {
        HotkeyOption candidate = target == CaptureTarget.Screenshot
            ? HotkeyCatalog.Default
            : HotkeyCatalog.DefaultPin;
        HotkeyOption other = target == CaptureTarget.Screenshot ? _pinHotkey : _screenshotHotkey;
        if (candidate.Modifiers == other.Modifiers && candidate.VirtualKey == other.VirtualKey)
        {
            _capturing = CaptureTarget.None;
            UpdateHotkeyUi();
            ShowValidation("默认快捷键与另一个快捷键冲突，请先修改另一个快捷键。");
            return;
        }

        if (target == CaptureTarget.Screenshot)
        {
            _screenshotHotkey = candidate;
        }
        else
        {
            _pinHotkey = candidate;
        }

        _capturing = CaptureTarget.None;
        ClearValidation();
        UpdateHotkeyUi();
    }

    private void UpdateHotkeyUi()
    {
        bool recordingScreenshot = _capturing == CaptureTarget.Screenshot;
        bool recordingPin = _capturing == CaptureTarget.Pin;
        ScreenshotGestureText.Text = recordingScreenshot ? "请按下新的快捷键…" : _screenshotHotkey.Display;
        PinGestureText.Text = recordingPin ? "请按下新的快捷键…" : _pinHotkey.Display;
        ScreenshotHintText.Text = recordingScreenshot
            ? "按 Esc 取消 · 至少一个修饰键，F1–F24 可单独使用"
            : "点击后按下新的快捷键";
        PinHintText.Text = recordingPin
            ? "按 Esc 取消 · 至少一个修饰键，F1–F24 可单独使用"
            : "点击后按下新的快捷键";
        ScreenshotCaptureButton.Tag = recordingScreenshot ? "Recording" : null;
        PinCaptureButton.Tag = recordingPin ? "Recording" : null;
        ScreenshotGestureText.Foreground = recordingScreenshot
            ? (Brush)FindResource("AccentBrush")
            : (Brush)FindResource("InkBrush");
        PinGestureText.Foreground = recordingPin
            ? (Brush)FindResource("AccentBrush")
            : (Brush)FindResource("InkBrush");
        AutomationProperties.SetName(
            ScreenshotCaptureButton,
            recordingScreenshot
                ? "正在录制截图快捷键，请按下新的组合键"
                : $"截图快捷键 {_screenshotHotkey.Display}，点击后按下新的快捷键");
        AutomationProperties.SetName(
            PinCaptureButton,
            recordingPin
                ? "正在录制贴图快捷键，请按下新的组合键"
                : $"贴图快捷键 {_pinHotkey.Display}，点击后按下新的快捷键");
    }

    private void OnWindowPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_capturing != CaptureTarget.None)
        {
            // The click event of the pressed control still runs afterwards. If
            // it is a capture button it immediately starts recording again.
            _capturing = CaptureTarget.None;
            ClearValidation();
            UpdateHotkeyUi();
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_capturing != CaptureTarget.None)
        {
            _capturing = CaptureTarget.None;
            ClearValidation();
            UpdateHotkeyUi();
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        _capturing = CaptureTarget.None;
        UpdateHotkeyUi();
        var candidate = new AppSettings
        {
            Hotkey = _screenshotHotkey,
            PinHotkey = _pinHotkey,
            LaunchAtStartup = StartupCheck.IsChecked == true,
            AutoCheckForUpdates = AutoUpdateCheck.IsChecked == true,
        };
        if (_app.ApplySettings(candidate))
        {
            ClearValidation();
            Close();
        }
        else
        {
            ShowValidation("没有保存成功，请确认快捷键是否被占用后重试。");
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        CheckUpdatesButton.Content = "正在检查…";
        try
        {
            await _app.CheckForUpdatesManuallyAsync();
        }
        finally
        {
            if (IsLoaded)
            {
                CheckUpdatesButton.Content = "检查更新";
                CheckUpdatesButton.IsEnabled = true;
            }
        }
    }

    private void ShowValidation(string message)
    {
        ValidationText.Text = message;
        ValidationText.Visibility = Visibility.Visible;
    }

    private void ClearValidation()
    {
        ValidationText.Visibility = Visibility.Collapsed;
    }
}
