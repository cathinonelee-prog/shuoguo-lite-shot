using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SnapPin.App.Services;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Capture;

public partial class ImagePreviewWindow : Window
{
    private readonly ImageBuffer _image;
    private readonly MonitorInfo _monitor;
    private bool _fittedOnce;

    public ImagePreviewWindow(ImageBuffer image, MonitorInfo monitor)
    {
        _image = image;
        _monitor = monitor;
        InitializeComponent();
        PreviewImage.Source = ScreenCaptureService.ToBitmapSource(image);
        InfoText.Text = $"{image.Width} × {image.Height} px   ·   本地生成，未上传";
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyDarkTitleBar();
        UpdateLayout();
        FitImage();
        _fittedOnce = true;
        Dispatcher.BeginInvoke(new Action(FitImage), DispatcherPriority.Loaded);
        Activate();
    }

    private void ApplyDarkTitleBar()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            int enabled = 1;
            NativeMethods.DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int));
            int corners = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corners, sizeof(int));
        }
        catch (Exception ex)
        {
            Log.Error("Could not apply dark window chrome.", ex);
        }
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_fittedOnce)
        {
            FitImage();
        }
    }

    private void FitImage()
    {
        if (PreviewImage is null || PreviewScroll is null)
        {
            return;
        }

        double viewportWidth = PreviewScroll.ViewportWidth;
        double viewportHeight = PreviewScroll.ViewportHeight;
        if (viewportWidth <= 0)
        {
            viewportWidth = Math.Max(120, ActualWidth - 50);
        }

        if (viewportHeight <= 0)
        {
            viewportHeight = Math.Max(120, ActualHeight - 150);
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        double scaleX = dpi.DpiScaleX <= 0 ? 1 : dpi.DpiScaleX;
        double scaleY = dpi.DpiScaleY <= 0 ? 1 : dpi.DpiScaleY;

        // 100% means one image pixel per physical screen pixel.
        double naturalWidth = _image.Width / scaleX;
        double naturalHeight = _image.Height / scaleY;
        double availableWidth = Math.Max(120, viewportWidth - 32);
        double availableHeight = Math.Max(120, viewportHeight - 32);
        double fitScale = Math.Min(1.0, availableWidth / naturalWidth);
        if (naturalHeight * fitScale > availableHeight)
        {
            // Tall image: fit the width and let the user scroll vertically.
        }
        else
        {
            fitScale = Math.Min(fitScale, availableHeight / naturalHeight);
        }

        fitScale = Math.Max(0.005, fitScale);
        PreviewImage.Width = naturalWidth * fitScale;
        PreviewImage.Height = naturalHeight * fitScale;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            CopyImage();
        }
        else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            SaveImage();
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e) => CopyImage();

    private void CopyImage()
    {
        if (ClipboardService.TryCopyImage(_image, out var error))
        {
            FooterText.Text = "已复制到剪贴板，可直接粘贴到聊天窗口或文档中。";
        }
        else
        {
            MessageBox.Show(this, error ?? "复制图片失败。", Brand.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveImage();

    private void SaveImage()
    {
        var saved = ImageIo.TrySaveWithDialog(this, _image, Brand.DisplayName + "_长图", out var path, out var error);
        if (!string.IsNullOrEmpty(error))
        {
            MessageBox.Show(this, error, Brand.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (saved && path is not null)
        {
            FooterText.Text = "已保存：" + path;
        }
    }

    private void OnPinClick(object sender, RoutedEventArgs e) => PinImage();

    private void PinImage()
    {
        var monitor = MonitorService.GetMonitorFromWindow(this);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        PinWindow.ShowPinned(_image, monitor: monitor, dpiScaleHint: dpi);
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnClosed(object? sender, EventArgs e)
    {
        PreviewImage.Source = null;
    }
}
