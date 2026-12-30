using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using SnapPin.App.Services;
using SnapPin.Core.Imaging;
using Path = System.Windows.Shapes.Path;

namespace SnapPin.App.Capture;

/// <summary>
/// A click-through, always-on-top frame drawn around the long-screenshot
/// selection while a session is active. Its border and badge are placed
/// entirely outside the selected pixels so screen captures never include them.
/// </summary>
public sealed class LongCaptureFrameWindow : Window
{
    private static readonly Color AccentColor = Color.FromRgb(10, 132, 255);

    private readonly PixelRect _region;
    private readonly MonitorInfo _monitor;
    private readonly Grid _root = new();
    private readonly Path _dimLayer = new();
    private readonly Canvas _canvas = new();
    private readonly Rectangle _border = new();
    private double _scaleX = 1;
    private double _scaleY = 1;

    public LongCaptureFrameWindow(PixelRect region, MonitorInfo monitor)
    {
        _region = region;
        _monitor = monitor;

        Title = Brand.DisplayName + " - 长截图选区";
        WindowStyle = System.Windows.WindowStyle.None;
        ResizeMode = System.Windows.ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Width = 100;
        Height = 100;
        Left = monitor.Bounds.X;
        Top = monitor.Bounds.Y;
        IsHitTestVisible = false;

        _root.Background = Brushes.Transparent;
        _root.IsHitTestVisible = false;
        _root.ClipToBounds = true;

        _dimLayer.Fill = new SolidColorBrush(Color.FromArgb(158, 0, 0, 0));
        _dimLayer.IsHitTestVisible = false;
        _root.Children.Add(_dimLayer);

        _canvas.IsHitTestVisible = false;
        _root.Children.Add(_canvas);

        _border.Stroke = new SolidColorBrush(AccentColor);
        _border.StrokeThickness = 2.2;
        _border.Fill = Brushes.Transparent;
        _border.IsHitTestVisible = false;
        _canvas.Children.Add(_border);

        Content = _root;
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        SizeChanged += (_, _) =>
        {
            if (IsLoaded)
            {
                UpdateScale();
                UpdateVisuals();
            }
        };
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        long style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
        style |= NativeMethods.WS_EX_TRANSPARENT |
                 NativeMethods.WS_EX_TOOLWINDOW |
                 NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
        NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HWND_TOPMOST,
            _monitor.Bounds.X,
            _monitor.Bounds.Y,
            _monitor.Bounds.Width,
            _monitor.Bounds.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateLayout();
        UpdateScale();
        UpdateVisuals();
    }

    private void UpdateScale()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        _scaleX = _monitor.Bounds.Width / ActualWidth;
        _scaleY = _monitor.Bounds.Height / ActualHeight;
    }

    private void UpdateVisuals()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var full = new Rect(0, 0, ActualWidth, ActualHeight);
        var selection = new Rect(
            (_region.X - _monitor.Bounds.X) / _scaleX,
            (_region.Y - _monitor.Bounds.Y) / _scaleY,
            _region.Width / _scaleX,
            _region.Height / _scaleY);
        _dimLayer.Data = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(full),
            new RectangleGeometry(selection));

        // Center the stroke just outside the selected pixels; antialiasing
        // cannot bleed into the captured region then.
        const double offset = 2.8;
        _border.Width = selection.Width + offset * 2;
        _border.Height = selection.Height + offset * 2;
        Canvas.SetLeft(_border, selection.Left - offset);
        Canvas.SetTop(_border, selection.Top - offset);
    }
}
