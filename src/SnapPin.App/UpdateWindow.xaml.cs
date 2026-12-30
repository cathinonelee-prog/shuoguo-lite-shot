using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using SnapPin.App.Services;

namespace SnapPin.App;

public partial class UpdateWindow : Window
{
    private readonly UpdateInfo _info;
    private readonly App _app;
    private bool _busy;
    private bool _closingForUpdate;

    public UpdateWindow(UpdateInfo info, App app)
    {
        _info = info;
        _app = app;
        InitializeComponent();
        VersionText.Text =
            $"当前版本 {UpdateService.CurrentVersion}   →   最新版本 {info.Version}（{info.Tag}）";
        NotesText.Text = string.IsNullOrWhiteSpace(info.Notes) ? "暂无更新说明。" : info.Notes;
        StatusText.Text = "点击「下载并更新」后，程序会自动下载、应用更新并重启。";
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        Activate();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_busy)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_busy && !_closingForUpdate)
        {
            e.Cancel = true;
        }
    }

    private void OnLaterClick(object sender, RoutedEventArgs e)
    {
        if (!_busy)
        {
            Close();
        }
    }

    private async void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        if (!UpdateService.CanWriteToInstallDirectory(out string? writeError))
        {
            StatusText.Text =
                $"当前程序目录不可写，无法自动覆盖更新：{writeError}。请把软件移动到可写目录，或从 GitHub Releases 下载新安装包。";
            return;
        }

        _busy = true;
        LaterButton.IsEnabled = false;
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = "更新中…";
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.Value = 0;
        StatusText.Text = "正在下载更新…";
        try
        {
            var progress = new Progress<UpdateDownloadProgress>(value =>
            {
                if (value.Total <= 0)
                {
                    StatusText.Text = $"正在下载更新… 已下载 {value.Received / 1024.0 / 1024.0:F1} MB";
                    return;
                }

                double percent = Math.Clamp(value.Received * 100.0 / value.Total, 0, 100);
                ProgressBar.Value = percent;
                StatusText.Text = $"正在下载更新… {percent:F0}%";
            });

            StagedUpdate staged = await UpdateService.DownloadAndStageAsync(_info, progress);
            ProgressBar.Value = 100;
            StatusText.Text = "下载完成，正在重启并应用更新…";
            UpdateService.LaunchApplyHelper(staged, AppContext.BaseDirectory, Environment.ProcessId);
            await Task.Delay(450);
            _closingForUpdate = true;
            _app.BeginUpdateRestart();
        }
        catch (Exception ex)
        {
            Log.Error("Update download failed.", ex);
            _busy = false;
            LaterButton.IsEnabled = true;
            UpdateButton.IsEnabled = true;
            UpdateButton.Content = "下载并更新";
            ProgressBar.Visibility = Visibility.Collapsed;
            StatusText.Text =
                $"更新失败：{ex.Message}。请检查网络或 VPN 连接后重试。";
        }
    }
}
