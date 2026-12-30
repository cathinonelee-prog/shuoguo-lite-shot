using System.Windows;
using System.Windows.Input;
using SnapPin.App.Models;

namespace SnapPin.App;

public partial class SettingsWindow : Window
{
    private readonly App _app;

    public SettingsWindow(AppSettings current, App app)
    {
        _app = app;
        InitializeComponent();
        HotkeyCombo.ItemsSource = HotkeyCatalog.Options;
        HotkeyCombo.SelectedItem = HotkeyCatalog.Resolve(current.HotkeyId);
        PinHotkeyCombo.ItemsSource = HotkeyCatalog.PinOptions;
        PinHotkeyCombo.SelectedItem = HotkeyCatalog.ResolvePin(current.PinHotkeyId);
        StartupCheck.IsChecked = current.LaunchAtStartup;
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        Activate();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (HotkeyCombo.SelectedItem is not HotkeyOption option ||
            PinHotkeyCombo.SelectedItem is not HotkeyOption pinOption)
        {
            return;
        }

        var candidate = new AppSettings
        {
            HotkeyId = option.Id,
            PinHotkeyId = pinOption.Id,
            LaunchAtStartup = StartupCheck.IsChecked == true,
        };
        if (_app.ApplySettings(candidate))
        {
            Close();
        }
        else
        {
            ValidationText.Text = "没有保存成功，请确认快捷键是否被占用后重试。";
            ValidationText.Visibility = Visibility.Visible;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();
}
