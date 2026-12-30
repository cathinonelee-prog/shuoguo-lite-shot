using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using SnapPin.App.Services;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Capture;

/// <summary>
/// A frameless, always-on-top window that keeps a screenshot "pinned" above
/// other applications. Drag to move, wheel to zoom, double-click to close.
/// </summary>
public sealed class PinWindow : Window
{
    private const double ShadowMargin = 10;
    private const double BorderThicknessValue = 1;
    private const double ImageOffset = ShadowMargin + BorderThicknessValue;

    private readonly ImageBuffer _image;
    private readonly PixelRect? _nearRect;
    private readonly MonitorInfo _monitor;
    private readonly double _dpiScaleHint;
    private readonly Image _imageElement = new();
    private readonly Border _frame = new();
    private double _zoom = 1;
    private double _minZoom = 0.05;
    private double _maxZoom = 4.0;
    private double _dpiScale = 1;
    private bool _dragging;
    private Point _dragStartScreen;
    private double _dragStartLeft;
    private double _dragStartTop;
    private bool _layoutInitialized;

    private PinWindow(ImageBuffer image, PixelRect? nearRect, MonitorInfo? monitor, double dpiScaleHint)
    {
        _image = image;
        _nearRect = nearRect;
        _monitor = monitor ?? MonitorService.GetMonitorFromCursor();
        _dpiScaleHint = dpiScaleHint;

        Title = Brand.DisplayName + " - 贴图";
        WindowStyle = System.Windows.WindowStyle.None;
        ResizeMode = System.Windows.ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Opacity = 0;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Focusable = true;
        FontFamily = (FontFamily)FindResource("UiFontFamily");

        BuildContent();
        ContextMenu = BuildContextMenu();

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) => Opacity = 1;
        DpiChanged += OnDpiChanged;
        MouseWheel += OnMouseWheel;
        PreviewMouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        PreviewMouseLeftButtonUp += OnMouseLeftButtonUp;
        LostMouseCapture += (_, _) => _dragging = false;
        PreviewKeyDown += OnPreviewKeyDown;
        Closed += (_, _) => _imageElement.Source = null;
    }

    public static PinWindow ShowPinned(
        ImageBuffer image,
        PixelRect? nearRect = null,
        MonitorInfo? monitor = null,
        double dpiScaleHint = 0)
    {
        var window = new PinWindow(image, nearRect, monitor, dpiScaleHint);
        window.Show();
        window.Activate();
        return window;
    }

    private void BuildContent()
    {
        _imageElement.Source = ScreenCaptureService.ToBitmapSource(_image);
        _imageElement.Stretch = Stretch.Fill;
        _imageElement.IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(_imageElement, BitmapScalingMode.HighQuality);

        _frame.Background = Brushes.White;
        _frame.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0));
        _frame.BorderThickness = new Thickness(BorderThicknessValue);
        _frame.Margin = new Thickness(ShadowMargin);
        _frame.Effect = new DropShadowEffect
        {
            BlurRadius = 16,
            ShadowDepth = 3,
            Opacity = 0.38,
            Color = Colors.Black,
        };
        _frame.Child = _imageElement;

        var root = new Grid { Background = Brushes.Transparent };
        root.Children.Add(_frame);
        Content = root;

        Width = 220;
        Height = 220;
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu
        {
            FontFamily = (FontFamily)FindResource("UiFontFamily"),
            FontSize = 12.5,
        };

        menu.Items.Add(CreateMenuItem("复制图片    Ctrl+C", () => CopyImage()));
        menu.Items.Add(CreateMenuItem("保存为 PNG…    Ctrl+S", () => SaveImage()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("原始大小 100%    Ctrl+0", () => SetZoom(1.0)));
        menu.Items.Add(CreateMenuItem("适应屏幕", FitToScreen));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("关闭贴图    Esc", Close));
        return menu;
    }

    private MenuItem CreateMenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        _dpiScale = _dpiScaleHint > 0
            ? _dpiScaleHint
            : Math.Max(1.0, NativeMethods.GetDpiForWindow(handle) / 96.0);
        InitializeLayout();
    }

    private void InitializeLayout()
    {
        if (_layoutInitialized)
        {
            return;
        }

        _layoutInitialized = true;
        double fit = Math.Min(
            1.0,
            Math.Min(
                _monitor.WorkArea.Width * 0.84 / _image.Width,
                _monitor.WorkArea.Height * 0.84 / _image.Height));
        _zoom = Math.Max(0.01, fit);
        _minZoom = Math.Min(0.05, _zoom * 0.5);
        _maxZoom = ComputeMaxZoom();
        _zoom = Math.Min(_zoom, _maxZoom);
        ApplySize();

        double workLeft = _monitor.WorkArea.X / _dpiScale;
        double workTop = _monitor.WorkArea.Y / _dpiScale;
        double workWidth = _monitor.WorkArea.Width / _dpiScale;
        double workHeight = _monitor.WorkArea.Height / _dpiScale;

        double left;
        double top;
        if (_nearRect is { } near)
        {
            left = near.X / _dpiScale + 18;
            top = near.Y / _dpiScale + 18;
        }
        else
        {
            left = workLeft + (workWidth - Width) / 2;
            top = workTop + (workHeight - Height) / 2;
        }

        Left = Math.Clamp(left, workLeft, Math.Max(workLeft, workLeft + workWidth - Width));
        Top = Math.Clamp(top, workTop, Math.Max(workTop, workTop + workHeight - Height));
    }

    private void OnDpiChanged(object sender, DpiChangedEventArgs e)
    {
        _dpiScale = e.NewDpi.DpiScaleX;
        _maxZoom = ComputeMaxZoom();
        _zoom = Math.Min(_zoom, _maxZoom);
        ApplySize();
        ClampIntoWorkArea();
    }

    /// <summary>
    /// The window grows with the zoom level. Never let it grow past the work
    /// area, otherwise the pinned image extends off-screen and only a fragment
    /// remains visible after zooming in far enough.
    /// </summary>
    private double ComputeMaxZoom()
    {
        double chrome = (ShadowMargin + BorderThicknessValue) * 2;
        double availableWidth = _monitor.WorkArea.Width / _dpiScale - chrome;
        double availableHeight = _monitor.WorkArea.Height / _dpiScale - chrome;
        if (availableWidth <= 1 || availableHeight <= 1)
        {
            return _minZoom;
        }

        double fit = Math.Min(availableWidth / _image.Width, availableHeight / _image.Height);
        return Math.Max(_minZoom, Math.Min(4.0, fit));
    }

    private void ApplySize()
    {
        double imageWidth = _image.Width * _zoom / _dpiScale;
        double imageHeight = _image.Height * _zoom / _dpiScale;
        _imageElement.Width = imageWidth;
        _imageElement.Height = imageHeight;
        Width = imageWidth + ShadowMargin * 2 + BorderThicknessValue * 2;
        Height = imageHeight + ShadowMargin * 2 + BorderThicknessValue * 2;
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0)
        {
            return;
        }

        double newZoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1), _minZoom, _maxZoom);
        if (Math.Abs(newZoom - _zoom) < 0.00001)
        {
            e.Handled = true;
            return;
        }

        var pointer = e.GetPosition(this);
        double oldWidth = _imageElement.Width;
        double oldHeight = _imageElement.Height;
        double relativeX = Math.Clamp((pointer.X - ImageOffset) / oldWidth, 0, 1);
        double relativeY = Math.Clamp((pointer.Y - ImageOffset) / oldHeight, 0, 1);

        _zoom = newZoom;
        ApplySize();
        Left += pointer.X - (ImageOffset + relativeX * _imageElement.Width);
        Top += pointer.Y - (ImageOffset + relativeY * _imageElement.Height);
        ClampIntoWorkArea();
        e.Handled = true;
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            e.Handled = true;
            Close();
            return;
        }

        _dragging = true;
        if (NativeMethods.GetCursorPos(out var cursor))
        {
            _dragStartScreen = new Point(cursor.X, cursor.Y);
        }
        else
        {
            var position = e.GetPosition(this);
            var screen = PointToScreen(position);
            _dragStartScreen = new Point(screen.X * _dpiScale, screen.Y * _dpiScale);
        }

        _dragStartLeft = Left;
        _dragStartTop = Top;
        CaptureMouse();
        Activate();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        // Use screen coordinates rather than window-relative coordinates: the
        // window moves under the pointer, so window-relative deltas would shrink
        // on every step.
        Left = _dragStartLeft + (cursor.X - _dragStartScreen.X) / _dpiScale;
        Top = _dragStartTop + (cursor.Y - _dragStartScreen.Y) / _dpiScale;
        e.Handled = true;
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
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
        else if (e.Key == Key.D0 && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            SetZoom(1.0);
        }
    }

    private void CopyImage()
    {
        if (!ClipboardService.TryCopyImage(_image, out var error))
        {
            MessageBox.Show(this, error ?? "复制图片失败。", Brand.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveImage()
    {
        var saved = ImageIo.TrySaveWithDialog(this, _image, Brand.DisplayName + "_贴图", out _, out var error);
        if (!string.IsNullOrEmpty(error))
        {
            MessageBox.Show(this, error, Brand.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, _minZoom, _maxZoom);
        ApplySize();
        ClampIntoWorkArea();
    }

    private void FitToScreen()
    {
        _zoom = Math.Min(
            1.0,
            Math.Min(
                _monitor.WorkArea.Width * 0.84 / _image.Width,
                _monitor.WorkArea.Height * 0.84 / _image.Height));
        _zoom = Math.Max(0.01, _zoom);
        ApplySize();
        ClampIntoWorkArea(center: true);
    }

    private void ClampIntoWorkArea(bool center = false)
    {
        double workLeft = _monitor.WorkArea.X / _dpiScale;
        double workTop = _monitor.WorkArea.Y / _dpiScale;
        double workWidth = _monitor.WorkArea.Width / _dpiScale;
        double workHeight = _monitor.WorkArea.Height / _dpiScale;
        if (center)
        {
            Left = workLeft + (workWidth - Width) / 2;
            Top = workTop + (workHeight - Height) / 2;
        }

        Left = Math.Clamp(Left, workLeft, Math.Max(workLeft, workLeft + workWidth - Width));
        Top = Math.Clamp(Top, workTop, Math.Max(workTop, workTop + workHeight - Height));
    }
}
