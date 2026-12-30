using System.ComponentModel;
using System.Windows;
using SnapPin.App.Services;

namespace SnapPin.App;

public partial class HomeWindow : Window
{
    public HomeWindow()
    {
        InitializeComponent();
        VersionText.Text = $"v{UpdateService.CurrentVersion}";
    }

    public void UpdateShortcuts(string display, string pinDisplay, string? warning)
    {
        ShortcutText.Text = display;
        PinShortcutText.Text = pinDisplay;
        if (string.IsNullOrWhiteSpace(warning))
        {
            ShortcutWarning.Visibility = Visibility.Collapsed;
        }
        else
        {
            ShortcutWarning.Text = warning;
            ShortcutWarning.Visibility = Visibility.Visible;
        }
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        Activate();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        var app = (App)Application.Current;
        if (!app.IsExiting)
        {
            e.Cancel = true;
            Hide();
            app.NotifyHomeHidden();
        }
    }

    private void OnScreenshotClick(object sender, RoutedEventArgs e)
    {
        ((App)Application.Current).StartCapture(longIntent: false);
    }

    private void OnLongScreenshotClick(object sender, RoutedEventArgs e)
    {
        ((App)Application.Current).StartCapture(longIntent: true);
    }

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        ((App)Application.Current).PinFromClipboard();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        ((App)Application.Current).ShowSettings();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        ((App)Application.Current).ExitApplication();
    }
}
