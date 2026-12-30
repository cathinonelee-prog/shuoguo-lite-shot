using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using SnapPin.App.Models;
using SnapPin.App.Services;
using SnapPin.Core.Imaging;
using Path = System.Windows.Shapes.Path;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace SnapPin.App.Capture;

/// <summary>
/// Full-monitor region selector and annotation surface.
/// All selection/annotation coordinates are physical pixels relative to the monitor.
/// </summary>
public sealed class OverlayWindow : Window
{
    private const double HandleSize = 8;
    private const double ToolbarGap = 10;
    private const double ViewportMargin = 8;

    private static readonly Color AccentColor = Color.FromRgb(10, 132, 255);
    private static readonly Color[] Palette =
    [
        Color.FromRgb(255, 69, 58),
        Color.FromRgb(255, 214, 10),
        Color.FromRgb(10, 132, 255),
        Color.FromRgb(50, 215, 75),
        Color.FromRgb(255, 255, 255),
    ];

    private readonly App _app;
    private readonly MonitorInfo _monitor;
    private readonly ImageBuffer _image;
    private bool _autoStartLongAfterSelection;
    private readonly Grid _root = new();
    private readonly Image _screenImage = new();
    private readonly Path _dimLayer = new();
    private readonly AnnotationLayer _annotationLayer = new();
    private readonly Canvas _adorners = new();
    private readonly Canvas _editorLayer = new();
    private readonly Border _toolbarHost = new();
    private readonly Rectangle _border = new();
    private readonly List<Rectangle> _handles = [];
    private readonly Border _sizeBadge = new();
    private readonly TextBlock _sizeText = new();
    private readonly Border _hintHost = new();
    private readonly TextBlock _hintText = new();
    private readonly Canvas _precisionLayer = new();
    private readonly Rectangle _guideV = new();
    private readonly Rectangle _guideH = new();
    private readonly PixelMagnifier _magnifier = new();
    private readonly Dictionary<ToolKind, RadioButton> _toolButtons = new();
    private readonly List<(Color Color, RadioButton Button)> _colorSwatches = [];
    private readonly List<(double WidthDip, RadioButton Button)> _widthButtons = [];
    private Button _undoButton = null!;

    private TextBox? _activeTextBox;
    private Point _textAnchor;
    private double _scaleX = 1;
    private double _scaleY = 1;
    private Rect _selection;
    private bool _hasSelection;
    private ToolKind _activeTool = ToolKind.Move;
    private Color _color = Palette[0];
    private double _strokeDip = 4;
    private DragMode _dragMode;
    private Point _dragStart;
    private Rect _dragStartRect;
    private ResizeEdge _resizeEdge;
    private Annotation? _preview;
    private bool _settingTool;
    private bool _isFinishing;
    private bool _closed;
    private Point _lastMouseDip;
    private bool _hasLastMouse;
    private bool _mouseOverChrome;
    private readonly List<ElementSuggestion> _suggestionChain = [];
    private readonly DispatcherTimer _suggestionTimer = new();
    private bool _autoSuggestEnabled = true;
    private bool _suggestionPinnedByWheel;
    private int _suggestionIndex = -1;
    private Rect _pendingSuggestionRect = Rect.Empty;

    private enum DragMode
    {
        None,
        NewSelection,
        MoveSelection,
        ResizeSelection,
        DrawAnnotation,
        PendingSuggestionClick,
    }

    [Flags]
    private enum ResizeEdge
    {
        None = 0,
        North = 1,
        South = 2,
        East = 4,
        West = 8,
        NorthWest = North | West,
        NorthEast = North | East,
        SouthWest = South | West,
        SouthEast = South | East,
    }

    public OverlayWindow(MonitorInfo monitor, ImageBuffer screenshot, bool longIntent)
    {
        _app = (App)Application.Current;
        _monitor = monitor;
        _image = screenshot;
        _autoStartLongAfterSelection = longIntent;

        Title = Brand.DisplayName + " - 截图";
        WindowStyle = System.Windows.WindowStyle.None;
        ResizeMode = System.Windows.ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        AllowsTransparency = false;
        Background = Brushes.Black;
        Left = monitor.Bounds.X;
        Top = monitor.Bounds.Y;
        Width = 100;
        Height = 100;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        FontFamily = (FontFamily)FindResource("UiFontFamily");
        Cursor = Cursors.Cross;

        BuildContent();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        SizeChanged += OnSizeChanged;
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseLeftButtonDown += OnMouseDown;
        PreviewMouseMove += OnMouseMove;
        PreviewMouseLeftButtonUp += OnMouseUp;
        PreviewMouseRightButtonUp += OnRightButtonUp;
        PreviewMouseWheel += OnPreviewMouseWheel;
        LostMouseCapture += OnLostMouseCapture;
        MouseLeave += (_, _) =>
        {
            _hasLastMouse = false;
            _precisionLayer.Visibility = Visibility.Collapsed;
            _suggestionTimer.Stop();
        };
        _suggestionTimer.Interval = TimeSpan.FromMilliseconds(70);
        _suggestionTimer.Tick += OnSuggestionTimerTick;
        Closed += (_, _) =>
        {
            _closed = true;
            _suggestionTimer.Stop();
            _suggestionChain.Clear();
        };
    }

    private double UniformScale => (_scaleX + _scaleY) / 2.0;

    private void BuildContent()
    {
        _root.Background = Brushes.Black;
        _root.ClipToBounds = true;
        _root.Focusable = true;
        _root.FocusVisualStyle = null;

        _screenImage.Source = ScreenCaptureService.ToBitmapSource(_image);
        _screenImage.Stretch = Stretch.Fill;
        _screenImage.IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(_screenImage, BitmapScalingMode.Linear);
        _root.Children.Add(_screenImage);

        _dimLayer.Fill = new SolidColorBrush(Color.FromArgb(158, 0, 0, 0));
        _dimLayer.IsHitTestVisible = false;
        _root.Children.Add(_dimLayer);

        _annotationLayer.Source = _image;
        _annotationLayer.IsHitTestVisible = false;
        _root.Children.Add(_annotationLayer);

        _adorners.IsHitTestVisible = false;
        _root.Children.Add(_adorners);

        _border.Stroke = new SolidColorBrush(AccentColor);
        _border.StrokeThickness = 1.5;
        _border.Visibility = Visibility.Collapsed;
        _adorners.Children.Add(_border);

        for (int i = 0; i < 8; i++)
        {
            var handle = new Rectangle
            {
                Width = HandleSize,
                Height = HandleSize,
                Fill = Brushes.White,
                Stroke = new SolidColorBrush(AccentColor),
                StrokeThickness = 1.2,
                RadiusX = 1,
                RadiusY = 1,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
            };
            _handles.Add(handle);
            _adorners.Children.Add(handle);
        }

        _sizeBadge.Background = new SolidColorBrush(Color.FromArgb(210, 15, 17, 21));
        _sizeBadge.CornerRadius = new CornerRadius(4);
        _sizeBadge.Padding = new Thickness(6, 2, 6, 3);
        _sizeBadge.Visibility = Visibility.Collapsed;
        _sizeText.Foreground = Brushes.White;
        _sizeText.FontSize = 11;
        _sizeBadge.Child = _sizeText;
        _adorners.Children.Add(_sizeBadge);

        _precisionLayer.IsHitTestVisible = false;
        _precisionLayer.Visibility = Visibility.Collapsed;
        var guideBrush = new SolidColorBrush(Color.FromArgb(215, 0, 196, 255));
        _guideV.Fill = guideBrush;
        _guideV.Width = 1;
        _guideV.Height = 1;
        _guideV.IsHitTestVisible = false;
        _guideH.Fill = guideBrush;
        _guideH.Width = 1;
        _guideH.Height = 1;
        _guideH.IsHitTestVisible = false;
        _precisionLayer.Children.Add(_guideV);
        _precisionLayer.Children.Add(_guideH);
        _precisionLayer.Children.Add(_magnifier);
        _root.Children.Add(_precisionLayer);

        _root.Children.Add(_editorLayer);

        _hintHost.Background = new SolidColorBrush(Color.FromArgb(222, 17, 19, 24));
        _hintHost.CornerRadius = new CornerRadius(8);
        _hintHost.Padding = new Thickness(16, 9, 16, 10);
        _hintHost.HorizontalAlignment = HorizontalAlignment.Center;
        _hintHost.VerticalAlignment = VerticalAlignment.Center;
        _hintHost.IsHitTestVisible = false;
        _hintText.Text = "拖动鼠标选择截图区域   ·   Esc 取消";
        _hintText.Foreground = new SolidColorBrush(Color.FromRgb(240, 244, 249));
        _hintText.FontSize = 14;
        _hintText.TextWrapping = TextWrapping.Wrap;
        _hintText.TextAlignment = TextAlignment.Center;
        _hintHost.Child = _hintText;
        _root.Children.Add(_hintHost);

        BuildToolbar();
        _root.Children.Add(_toolbarHost);
        Content = _root;
    }

    private static SolidColorBrush AlphaBrush(byte alpha, byte r, byte g, byte b) =>
        new(Color.FromArgb(alpha, r, g, b));

    private void BuildToolbar()
    {
        _toolbarHost.Background = new SolidColorBrush(Color.FromArgb(247, 26, 27, 32));
        _toolbarHost.CornerRadius = new CornerRadius(8);
        _toolbarHost.Padding = new Thickness(6, 5, 6, 6);
        _toolbarHost.BorderBrush = AlphaBrush(36, 255, 255, 255);
        _toolbarHost.BorderThickness = new Thickness(1);
        _toolbarHost.Effect = new DropShadowEffect
        {
            BlurRadius = 18,
            ShadowDepth = 4,
            Opacity = 0.42,
            Color = Colors.Black,
        };
        _toolbarHost.HorizontalAlignment = HorizontalAlignment.Left;
        _toolbarHost.VerticalAlignment = VerticalAlignment.Top;
        _toolbarHost.Visibility = Visibility.Collapsed;
        Panel.SetZIndex(_toolbarHost, 30);

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        var row1 = new StackPanel { Orientation = Orientation.Horizontal };
        var row2 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 4, 0, 0) };

        AddTool(row1, ToolKind.Move, "选择", "移动、缩放选区；双击选区可复制并完成");
        AddTool(row1, ToolKind.Rectangle, "矩形", "矩形标注");
        AddTool(row1, ToolKind.Ellipse, "椭圆", "椭圆标注");
        AddTool(row1, ToolKind.Arrow, "箭头", "箭头标注");
        AddTool(row1, ToolKind.Pen, "画笔", "自由画笔");
        AddTool(row1, ToolKind.Text, "文字", "文字标注：点击选区后输入，Enter 确认，Shift+Enter 换行");
        AddTool(row1, ToolKind.Mosaic, "马赛克", "拖拽涂抹马赛克区域");
        row1.Children.Add(CreateSeparator());

        _undoButton = CreateToolbarButton("撤销", (_, _) => Undo(), "撤销上一个标注 (Ctrl+Z)");
        row1.Children.Add(_undoButton);
        row1.Children.Add(CreateSeparator());

        row1.Children.Add(CreateToolbarButton("长截图", (_, _) => StartLongCaptureAndClose(), "用当前选区开始长截图"));
        row1.Children.Add(CreateToolbarButton("保存", (_, _) => SaveSelection(), "保存为 PNG (Ctrl+S)"));
        row1.Children.Add(CreateToolbarButton("贴图", (_, _) => PinSelection(), "将截图贴到屏幕上"));
        row1.Children.Add(CreateSeparator());

        var finishButton = CreateToolbarButton(
            "✓ 完成",
            (_, _) => FinishAndCopy(),
            "复制到剪贴板并完成 (Enter / 双击选区)",
            accent: true);
        row1.Children.Add(finishButton);
        row1.Children.Add(CreateToolbarButton("取消", (_, _) => Close(), "取消截图 (Esc)"));

        row2.Children.Add(new TextBlock
        {
            Text = "颜色",
            Foreground = AlphaBrush(190, 236, 241, 248),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 6, 0),
        });

        var colorNames = new[] { "红色", "黄色", "蓝色", "绿色", "白色" };
        for (int i = 0; i < Palette.Length; i++)
        {
            var color = Palette[i];
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("ColorSwatch"),
                Background = new SolidColorBrush(color),
                GroupName = "SnapPinColors",
                ToolTip = colorNames[i],
                Focusable = false,
            };
            swatch.Checked += (_, _) =>
            {
                _color = color;
                if (_activeTextBox is not null)
                {
                    _activeTextBox.Foreground = new SolidColorBrush(color);
                }
            };
            _colorSwatches.Add((color, swatch));
            row2.Children.Add(swatch);
        }

        row2.Children.Add(CreateSeparator(new Thickness(7, 3, 7, 3)));
        row2.Children.Add(new TextBlock
        {
            Text = "线宽",
            Foreground = AlphaBrush(190, 236, 241, 248),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        });

        foreach (var (width, label) in new[] { (2.0, "细"), (4.0, "中"), (7.0, "粗") })
        {
            double capturedWidth = width;
            var button = new RadioButton
            {
                Content = label,
                Style = (Style)FindResource("ToolRadio"),
                GroupName = "SnapPinWidths",
                Focusable = false,
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 11.5,
                ToolTip = $"{label}线条",
            };
            button.Checked += (_, _) => _strokeDip = capturedWidth;
            _widthButtons.Add((width, button));
            row2.Children.Add(button);
        }

        stack.Children.Add(row1);
        stack.Children.Add(row2);
        _toolbarHost.Child = stack;

        _settingTool = true;
        _toolButtons[ToolKind.Move].IsChecked = true;
        _colorSwatches[0].Button.IsChecked = true;
        _widthButtons[1].Button.IsChecked = true;
        _settingTool = false;
        UpdateToolbarState();
    }

    private void AddTool(StackPanel row, ToolKind tool, string label, string tooltip)
    {
        var button = new RadioButton
        {
            Content = label,
            Style = (Style)FindResource("ToolRadio"),
            GroupName = "SnapPinTools",
            ToolTip = tooltip,
            Focusable = false,
        };
        button.Checked += (_, _) =>
        {
            if (!_settingTool)
            {
                SetActiveTool(tool);
            }
        };
        _toolButtons[tool] = button;
        row.Children.Add(button);
    }

    private Button CreateToolbarButton(string text, RoutedEventHandler click, string tooltip, bool accent = false)
    {
        var button = new Button
        {
            Content = text,
            Style = (Style)FindResource(accent ? "AccentToolButton" : "ToolButton"),
            ToolTip = tooltip,
            Focusable = false,
        };
        button.Click += click;
        ToolTipService.SetInitialShowDelay(button, 350);
        ToolTipService.SetShowDuration(button, 10000);
        return button;
    }

    private static Border CreateSeparator(Thickness? margin = null) => new()
    {
        Width = 1,
        Height = 18,
        Background = AlphaBrush(38, 255, 255, 255),
        Margin = margin ?? new Thickness(5, 1, 5, 1),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        PositionOnMonitor();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        PositionOnMonitor();
        UpdateLayout();
        UpdateScale();
        UpdateVisuals();
        if (_hasLastMouse)
        {
            UpdatePrecisionTools(_lastMouseDip, _mouseOverChrome);
        }
        Activate();
        _root.Focus();
        Keyboard.Focus(_root);

        var initialMouse = Mouse.GetPosition(this);
        if (initialMouse.X >= 0 && initialMouse.Y >= 0 &&
            initialMouse.X <= ActualWidth && initialMouse.Y <= ActualHeight)
        {
            _lastMouseDip = initialMouse;
            _hasLastMouse = true;
            _mouseOverChrome = false;
            RequestSuggestionRefresh(initialMouse);
        }
    }

    private void PositionOnMonitor()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HWND_TOPMOST,
            _monitor.Bounds.X,
            _monitor.Bounds.Y,
            _monitor.Bounds.Width,
            _monitor.Bounds.Height,
            NativeMethods.SWP_NOACTIVATE);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        UpdateScale();
        UpdateVisuals();
        if (_hasLastMouse)
        {
            UpdatePrecisionTools(_lastMouseDip, _mouseOverChrome);
        }

        if (_autoSuggestEnabled && !_hasSelection && _hasLastMouse && _dragMode == DragMode.None)
        {
            _suggestionTimer.Stop();
            _suggestionTimer.Start();
        }
    }

    private void UpdateScale()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        _scaleX = _image.Width / ActualWidth;
        _scaleY = _image.Height / ActualHeight;
        _annotationLayer.PixelScaleX = _scaleX;
        _annotationLayer.PixelScaleY = _scaleY;
        _annotationLayer.InvalidateLayer();
    }

    private Point ToPixel(Point dipPoint) => new(dipPoint.X * _scaleX, dipPoint.Y * _scaleY);

    private Rect SelectionDipRect() => new(
        _selection.X / _scaleX,
        _selection.Y / _scaleY,
        _selection.Width / _scaleX,
        _selection.Height / _scaleY);

    private PixelRect GetSelectionLocalPixelRect()
    {
        if (!_hasSelection)
        {
            return default;
        }

        int left = Math.Clamp((int)Math.Round(_selection.Left), 0, _image.Width);
        int top = Math.Clamp((int)Math.Round(_selection.Top), 0, _image.Height);
        int right = Math.Clamp((int)Math.Round(_selection.Right), 0, _image.Width);
        int bottom = Math.Clamp((int)Math.Round(_selection.Bottom), 0, _image.Height);
        return PixelRect.FromEdges(left, top, right, bottom);
    }

    private PixelRect GetSelectionScreenPixelRect()
    {
        var local = GetSelectionLocalPixelRect();
        return new PixelRect(_monitor.Bounds.X + local.X, _monitor.Bounds.Y + local.Y, local.Width, local.Height);
    }

    private ElementSuggestion? CurrentSuggestion =>
        _autoSuggestEnabled &&
        !_hasSelection &&
        _suggestionIndex >= 0 &&
        _suggestionIndex < _suggestionChain.Count
            ? _suggestionChain[_suggestionIndex]
            : null;

    private Rect SuggestionDipRect(Rect localPixelRect) => new(
        localPixelRect.X / _scaleX,
        localPixelRect.Y / _scaleY,
        localPixelRect.Width / _scaleX,
        localPixelRect.Height / _scaleY);

    private void UpdateSizeBadge(Rect selectionDip, int pixelWidth, int pixelHeight)
    {
        _sizeText.Text = $"{pixelWidth} × {pixelHeight}";
        _sizeBadge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var badgeSize = _sizeBadge.DesiredSize;
        double badgeLeft = Math.Clamp(
            selectionDip.Left,
            ViewportMargin,
            Math.Max(ViewportMargin, ActualWidth - badgeSize.Width - ViewportMargin));
        double badgeTop = selectionDip.Top - badgeSize.Height - 7;
        if (badgeTop < ViewportMargin)
        {
            badgeTop = selectionDip.Top + 8;
        }

        badgeTop = Math.Clamp(
            badgeTop,
            ViewportMargin,
            Math.Max(ViewportMargin, ActualHeight - badgeSize.Height - ViewportMargin));
        Canvas.SetLeft(_sizeBadge, badgeLeft);
        Canvas.SetTop(_sizeBadge, badgeTop);
        _sizeBadge.Visibility = Visibility.Visible;
    }

    private void UpdateHintText()
    {
        if (CurrentSuggestion is not null)
        {
            _hintText.Text = "单击采用此范围  ·  按住拖动重新框选  ·  滚轮切换层级  ·  Tab 关闭自动建议  ·  Esc 取消";
        }
        else if (_autoSuggestEnabled)
        {
            _hintText.Text = "将鼠标悬停在窗口 / 元素上自动给出范围  ·  按住拖动直接框选  ·  Tab 关闭自动建议  ·  Esc 取消";
        }
        else
        {
            _hintText.Text = "拖动鼠标选择截图区域  ·  Tab 开启自动建议  ·  Esc 取消";
        }

        _hintText.MaxWidth = Math.Max(280, ActualWidth - 96);
    }

    private void RequestSuggestionRefresh(Point mouseDip)
    {
        if (_closed ||
            _hasSelection ||
            !_autoSuggestEnabled ||
            _dragMode != DragMode.None ||
            _mouseOverChrome)
        {
            return;
        }

        _lastMouseDip = mouseDip;
        _suggestionTimer.Stop();
        _suggestionTimer.Start();
    }

    private void OnSuggestionTimerTick(object? sender, EventArgs e)
    {
        _suggestionTimer.Stop();
        if (_closed || _hasSelection || !_autoSuggestEnabled || _dragMode != DragMode.None || !_hasLastMouse)
        {
            return;
        }

        RefreshSuggestion();
    }

    private void RefreshSuggestion()
    {
        if (_closed ||
            _hasSelection ||
            !_autoSuggestEnabled ||
            _dragMode != DragMode.None ||
            !_hasLastMouse ||
            ActualWidth <= 0 ||
            ActualHeight <= 0)
        {
            return;
        }

        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        double screenX = _monitor.Bounds.X + _lastMouseDip.X * _scaleX;
        double screenY = _monitor.Bounds.Y + _lastMouseDip.Y * _scaleY;
        var chain = ElementSuggestionService.FindChain(handle, _monitor, screenX, screenY);
        if (chain.Count == 0)
        {
            ClearSuggestion();
            return;
        }

        Rect? previousRect = CurrentSuggestion?.LocalPixelRect;
        _suggestionChain.Clear();
        _suggestionChain.AddRange(chain);
        if (_suggestionPinnedByWheel && previousRect is { } pinned)
        {
            int pinnedIndex = _suggestionChain.FindIndex(candidate => candidate.LocalPixelRect == pinned);
            if (pinnedIndex >= 0)
            {
                _suggestionIndex = pinnedIndex;
            }
            else
            {
                _suggestionIndex = 0;
                _suggestionPinnedByWheel = false;
            }
        }
        else
        {
            _suggestionIndex = 0;
            _suggestionPinnedByWheel = false;
        }

        UpdateHintText();
        UpdateVisuals();
    }

    private void ClearSuggestion(bool updateVisuals = true)
    {
        _suggestionTimer.Stop();
        _suggestionChain.Clear();
        _suggestionIndex = -1;
        _suggestionPinnedByWheel = false;
        _pendingSuggestionRect = Rect.Empty;
        if (updateVisuals)
        {
            UpdateHintText();
            UpdateVisuals();
        }
    }

    private void ToggleAutoSuggestion()
    {
        _autoSuggestEnabled = !_autoSuggestEnabled;
        if (!_autoSuggestEnabled)
        {
            ClearSuggestion();
            return;
        }

        UpdateHintText();
        if (_hasLastMouse && !_hasSelection && _dragMode == DragMode.None)
        {
            RefreshSuggestion();
        }
        else
        {
            UpdateVisuals();
        }
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_closed ||
            _hasSelection ||
            _dragMode != DragMode.None ||
            !_autoSuggestEnabled ||
            e.Delta == 0)
        {
            return;
        }

        if (_suggestionTimer.IsEnabled)
        {
            _suggestionTimer.Stop();
            RefreshSuggestion();
        }

        if (_suggestionChain.Count == 0)
        {
            if (_hasLastMouse && _suggestionIndex < 0)
            {
                RefreshSuggestion();
            }

            if (_suggestionChain.Count == 0)
            {
                return;
            }
        }

        int step = e.Delta > 0 ? 1 : -1;
        int target = Math.Clamp(_suggestionIndex + step, 0, _suggestionChain.Count - 1);
        e.Handled = true;
        if (target == _suggestionIndex)
        {
            return;
        }

        _suggestionIndex = target;
        _suggestionPinnedByWheel = true;
        _suggestionTimer.Stop();
        UpdateHintText();
        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var full = new Rect(0, 0, ActualWidth, ActualHeight);
        if (!_hasSelection || _selection.Width <= 0.01 || _selection.Height <= 0.01)
        {
            if (CurrentSuggestion is { } suggestion)
            {
                var suggestionDip = SuggestionDipRect(suggestion.LocalPixelRect);
                _dimLayer.Data = new CombinedGeometry(
                    GeometryCombineMode.Exclude,
                    new RectangleGeometry(full),
                    new RectangleGeometry(suggestionDip));
                _border.Visibility = Visibility.Visible;
                _border.Width = suggestionDip.Width;
                _border.Height = suggestionDip.Height;
                Canvas.SetLeft(_border, suggestionDip.Left);
                Canvas.SetTop(_border, suggestionDip.Top);
                foreach (var handle in _handles)
                {
                    handle.Visibility = Visibility.Collapsed;
                }

                UpdateSizeBadge(
                    suggestionDip,
                    (int)suggestion.LocalPixelRect.Width,
                    (int)suggestion.LocalPixelRect.Height);
                _hintHost.Visibility = Visibility.Visible;
                _toolbarHost.Visibility = Visibility.Collapsed;
                UpdateHintText();
                return;
            }

            _dimLayer.Data = new RectangleGeometry(full);
            _border.Visibility = Visibility.Collapsed;
            foreach (var handle in _handles)
            {
                handle.Visibility = Visibility.Collapsed;
            }

            _sizeBadge.Visibility = Visibility.Collapsed;
            _hintHost.Visibility = Visibility.Visible;
            _toolbarHost.Visibility = Visibility.Collapsed;
            UpdateHintText();
            return;
        }

        var selectionDip = SelectionDipRect();
        _dimLayer.Data = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(full),
            new RectangleGeometry(selectionDip));
        _hintHost.Visibility = Visibility.Collapsed;

        _border.Visibility = Visibility.Visible;
        _border.Width = selectionDip.Width;
        _border.Height = selectionDip.Height;
        Canvas.SetLeft(_border, selectionDip.Left);
        Canvas.SetTop(_border, selectionDip.Top);

        var handleCenters = new (double X, double Y)[]
        {
            (selectionDip.Left, selectionDip.Top),
            (selectionDip.Left + selectionDip.Width / 2, selectionDip.Top),
            (selectionDip.Right, selectionDip.Top),
            (selectionDip.Right, selectionDip.Top + selectionDip.Height / 2),
            (selectionDip.Right, selectionDip.Bottom),
            (selectionDip.Left + selectionDip.Width / 2, selectionDip.Bottom),
            (selectionDip.Left, selectionDip.Bottom),
            (selectionDip.Left, selectionDip.Top + selectionDip.Height / 2),
        };
        bool showHandles = _activeTool == ToolKind.Move && _dragMode != DragMode.NewSelection;
        for (int i = 0; i < _handles.Count; i++)
        {
            var handle = _handles[i];
            handle.Visibility = showHandles ? Visibility.Visible : Visibility.Collapsed;
            Canvas.SetLeft(handle, handleCenters[i].X - HandleSize / 2);
            Canvas.SetTop(handle, handleCenters[i].Y - HandleSize / 2);
        }

        var local = GetSelectionLocalPixelRect();
        UpdateSizeBadge(selectionDip, local.Width, local.Height);

        _toolbarHost.Visibility = _dragMode == DragMode.NewSelection ? Visibility.Collapsed : Visibility.Visible;
        if (_toolbarHost.Visibility == Visibility.Visible)
        {
            // DesiredSize includes Margin. Reset it before measuring, otherwise
            // the previous top/left offset is measured as part of the toolbar
            // and the toolbar drifts after every tool change.
            _toolbarHost.Margin = new Thickness(0);
            _toolbarHost.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var toolbarSize = _toolbarHost.DesiredSize;
            double left = selectionDip.Left + (selectionDip.Width - toolbarSize.Width) / 2;
            left = Math.Clamp(left, ViewportMargin, Math.Max(ViewportMargin, ActualWidth - toolbarSize.Width - ViewportMargin));
            double top = selectionDip.Bottom + ToolbarGap;
            if (top + toolbarSize.Height > ActualHeight - ViewportMargin)
            {
                top = selectionDip.Top - toolbarSize.Height - ToolbarGap;
            }

            top = Math.Clamp(top, ViewportMargin, Math.Max(ViewportMargin, ActualHeight - toolbarSize.Height - ViewportMargin));
            _toolbarHost.Margin = new Thickness(left, top, 0, 0);
        }
    }

    private void SetSelection(Rect rect)
    {
        var bounds = new Rect(0, 0, _image.Width, _image.Height);
        rect = Rect.Intersect(rect, bounds);
        if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
        {
            _hasSelection = false;
            _selection = Rect.Empty;
            return;
        }

        // Snap selection edges to integer physical pixels. The magnifier shows
        // the exact pixel under the cursor, so selection edges should land on
        // those pixel boundaries rather than float between them.
        int left = Math.Clamp((int)Math.Round(rect.Left), 0, _image.Width);
        int top = Math.Clamp((int)Math.Round(rect.Top), 0, _image.Height);
        int right = Math.Clamp((int)Math.Round(rect.Right), 0, _image.Width);
        int bottom = Math.Clamp((int)Math.Round(rect.Bottom), 0, _image.Height);
        if (right < left)
        {
            right = left;
        }

        if (bottom < top)
        {
            bottom = top;
        }

        var snapped = new Rect(left, top, right - left, bottom - top);
        bool valid = snapped.Width > 0 && snapped.Height > 0;
        _hasSelection = valid;
        _selection = valid ? snapped : Rect.Empty;
    }

    private static Rect NormalizeRect(Point a, Point b) => new(
        Math.Min(a.X, b.X),
        Math.Min(a.Y, b.Y),
        Math.Abs(a.X - b.X),
        Math.Abs(a.Y - b.Y));

    private Point ClampPoint(Point point) => new(
        Math.Clamp(point.X, 0, _image.Width),
        Math.Clamp(point.Y, 0, _image.Height));

    private Point ClampPointToSelection(Point point) => new(
        Math.Clamp(point.X, _selection.Left, _selection.Right),
        Math.Clamp(point.Y, _selection.Top, _selection.Bottom));

    private void UpdatePrecisionTools(Point mouseDip, bool overChrome)
    {
        _lastMouseDip = mouseDip;
        _hasLastMouse = true;
        _mouseOverChrome = overChrome;

        bool inside = mouseDip.X >= 0 && mouseDip.Y >= 0 &&
                      mouseDip.X <= ActualWidth && mouseDip.Y <= ActualHeight;
        bool show = !_closed && !overChrome && _activeTool == ToolKind.Move &&
                    _dragMode != DragMode.DrawAnnotation && inside &&
                    ActualWidth > 0 && ActualHeight > 0;
        if (!show)
        {
            _precisionLayer.Visibility = Visibility.Collapsed;
            return;
        }

        var pixel = ClampPoint(ToPixel(mouseDip));
        int pixelX = Math.Clamp((int)Math.Floor(pixel.X), 0, _image.Width - 1);
        int pixelY = Math.Clamp((int)Math.Floor(pixel.Y), 0, _image.Height - 1);
        double guideX = (pixelX + 0.5) / _scaleX;
        double guideY = (pixelY + 0.5) / _scaleY;

        _guideV.Width = 1;
        _guideV.Height = ActualHeight;
        Canvas.SetLeft(_guideV, guideX);
        Canvas.SetTop(_guideV, 0);
        _guideH.Width = ActualWidth;
        _guideH.Height = 1;
        Canvas.SetLeft(_guideH, 0);
        Canvas.SetTop(_guideH, guideY);

        _magnifier.Source = _image;
        _magnifier.CenterX = pixelX;
        _magnifier.CenterY = pixelY;
        _magnifier.Hint = _dragMode switch
        {
            DragMode.NewSelection => "方向键 1px 移动终点",
            DragMode.MoveSelection => "方向键 1px 移动选区",
            DragMode.ResizeSelection => "方向键 1px 调整边/角",
            _ => _hasSelection ? "方向键 1px 移动选区" : "方向键 1px 移动光标",
        };
        _magnifier.InvalidateVisual();

        double mw = PixelMagnifier.ElementWidth;
        double mh = PixelMagnifier.ElementHeight;
        const double gap = 24;
        const double margin = 6;
        var candidates = new (double X, double Y)[]
        {
            (mouseDip.X + gap, mouseDip.Y + gap),
            (mouseDip.X - gap - mw, mouseDip.Y + gap),
            (mouseDip.X + gap, mouseDip.Y - gap - mh),
            (mouseDip.X - gap - mw, mouseDip.Y - gap - mh),
        };

        double left = 0;
        double top = 0;
        bool placed = false;
        foreach (var candidate in candidates)
        {
            if (candidate.X >= margin &&
                candidate.Y >= margin &&
                candidate.X + mw <= ActualWidth - margin &&
                candidate.Y + mh <= ActualHeight - margin)
            {
                left = candidate.X;
                top = candidate.Y;
                placed = true;
                break;
            }
        }

        if (!placed)
        {
            left = Math.Clamp(mouseDip.X + gap, margin, Math.Max(margin, ActualWidth - mw - margin));
            top = Math.Clamp(mouseDip.Y + gap, margin, Math.Max(margin, ActualHeight - mh - margin));
            if (new Rect(left, top, mw, mh).Contains(mouseDip))
            {
                // Near a screen edge the clamped default can land on the
                // pointer. Move to the opposite side instead.
                left = Math.Clamp(mouseDip.X - gap - mw, margin, Math.Max(margin, ActualWidth - mw - margin));
                top = Math.Clamp(mouseDip.Y - gap - mh, margin, Math.Max(margin, ActualHeight - mh - margin));
            }
        }

        Canvas.SetLeft(_magnifier, left);
        Canvas.SetTop(_magnifier, top);
        _precisionLayer.Visibility = Visibility.Visible;
    }

    private void SetActiveTool(ToolKind tool)
    {
        if (_activeTextBox is not null)
        {
            CommitTextEditing();
        }

        _activeTool = tool;
        _annotationLayer.Preview = null;
        _preview = null;
        _annotationLayer.InvalidateLayer();
        UpdateVisuals();

        if (IsLoaded)
        {
            UpdateHoverCursor(ClampPoint(ToPixel(Mouse.GetPosition(this))));
            if (_hasLastMouse)
            {
                UpdatePrecisionTools(_lastMouseDip, _mouseOverChrome);
            }
        }
    }

    private void SelectMoveToolUi()
    {
        _activeTool = ToolKind.Move;
        _settingTool = true;
        _toolButtons[ToolKind.Move].IsChecked = true;
        _settingTool = false;
        _annotationLayer.Preview = null;
        _preview = null;
        _annotationLayer.InvalidateLayer();
        if (_hasLastMouse)
        {
            UpdatePrecisionTools(_lastMouseDip, _mouseOverChrome);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_activeTextBox is not null)
        {
            return;
        }

        bool arrowAvailable = _dragMode == DragMode.None ||
                              _dragMode == DragMode.NewSelection ||
                              _dragMode == DragMode.MoveSelection ||
                              _dragMode == DragMode.ResizeSelection;
        if (arrowAvailable &&
            IsArrowKey(e.Key) &&
            (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
        {
            e.Handled = true;
            if (_dragMode != DragMode.None)
            {
                // 鼠标仍按着：移动真实指针 1 px，并立刻把当前拖动
                // （新选区终点 / 移动选区 / 手柄缩放）推进 1 px。
                NudgeCursorByOnePixel(e.Key);
            }
            else if (_hasSelection)
            {
                MoveSelectionByOnePixel(e.Key);
            }
            else
            {
                NudgeCursorByOnePixel(e.Key);
            }

            return;
        }

        if (e.Key == Key.Tab &&
            _dragMode == DragMode.None &&
            !_hasSelection &&
            (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
        {
            e.Handled = true;
            ToggleAutoSuggestion();
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            Undo();
        }
        else if (e.Key == Key.Enter && _hasSelection)
        {
            e.Handled = true;
            FinishAndCopy();
        }
        else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && _hasSelection)
        {
            e.Handled = true;
            FinishAndCopy();
        }
        else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && _hasSelection)
        {
            e.Handled = true;
            SaveSelection();
        }
    }

    private static bool IsArrowKey(Key key) =>
        key is Key.Left or Key.Right or Key.Up or Key.Down;

    private void MoveSelectionByOnePixel(Key key)
    {
        if (!_hasSelection)
        {
            return;
        }

        var selection = _selection;
        double dx = key == Key.Left ? -1 : key == Key.Right ? 1 : 0;
        double dy = key == Key.Up ? -1 : key == Key.Down ? 1 : 0;
        double left = Math.Clamp(selection.Left + dx, 0, Math.Max(0, _image.Width - selection.Width));
        double top = Math.Clamp(selection.Top + dy, 0, Math.Max(0, _image.Height - selection.Height));
        SetSelection(new Rect(left, top, selection.Width, selection.Height));
        UpdateVisuals();
    }

    private void NudgeCursorByOnePixel(Key key)
    {
        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        int dx = key == Key.Left ? -1 : key == Key.Right ? 1 : 0;
        int dy = key == Key.Up ? -1 : key == Key.Down ? 1 : 0;
        int nextX = (int)Math.Clamp((long)cursor.X + dx, _monitor.Bounds.X, _monitor.Bounds.Right - 1);
        int nextY = (int)Math.Clamp((long)cursor.Y + dy, _monitor.Bounds.Y, _monitor.Bounds.Bottom - 1);
        if (nextX == cursor.X && nextY == cursor.Y)
        {
            return;
        }

        NativeMethods.SetCursorPos(nextX, nextY);

        // Update the crosshair guides and loupe immediately; the synthetic
        // SetCursorPos mouse move may arrive a moment later.
        var dip = new Point(
            (nextX - _monitor.Bounds.X) / _scaleX,
            (nextY - _monitor.Bounds.Y) / _scaleY);
        UpdatePrecisionTools(dip, overChrome: false);
        var point = ClampPoint(ToPixel(dip));
        if (_dragMode is DragMode.NewSelection or DragMode.MoveSelection or DragMode.ResizeSelection)
        {
            ApplyDragPoint(point);
        }

        if (_dragMode == DragMode.None)
        {
            UpdateHoverCursor(point);
        }
    }

    private void ApplyDragPoint(Point point)
    {
        switch (_dragMode)
        {
            case DragMode.PendingSuggestionClick:
            {
                double dx = point.X - _dragStart.X;
                double dy = point.Y - _dragStart.Y;
                double threshold = Math.Max(3, 4 * UniformScale);
                if (Math.Abs(dx) >= threshold || Math.Abs(dy) >= threshold)
                {
                    _dragMode = DragMode.NewSelection;
                    ClearSuggestion(updateVisuals: false);
                    ClearAnnotations();
                    _annotationLayer.Preview = null;
                    _preview = null;
                    _annotationLayer.InvalidateLayer();
                    SetSelection(NormalizeRect(_dragStart, point));
                    UpdateVisuals();
                }

                break;
            }

            case DragMode.NewSelection:
                SetSelection(NormalizeRect(_dragStart, point));
                UpdateVisuals();
                break;

            case DragMode.MoveSelection:
            {
                double dx = point.X - _dragStart.X;
                double dy = point.Y - _dragStart.Y;
                double maxLeft = Math.Max(0, _image.Width - _dragStartRect.Width);
                double maxTop = Math.Max(0, _image.Height - _dragStartRect.Height);
                double left = Math.Clamp(_dragStartRect.X + dx, 0, maxLeft);
                double top = Math.Clamp(_dragStartRect.Y + dy, 0, maxTop);
                SetSelection(new Rect(left, top, _dragStartRect.Width, _dragStartRect.Height));
                UpdateVisuals();
                break;
            }

            case DragMode.ResizeSelection:
            {
                double minimum = Math.Max(1, 4 * UniformScale);
                double left = _dragStartRect.Left;
                double top = _dragStartRect.Top;
                double right = _dragStartRect.Right;
                double bottom = _dragStartRect.Bottom;
                if ((_resizeEdge & ResizeEdge.West) != 0)
                {
                    left = Math.Clamp(point.X, 0, right - minimum);
                }

                if ((_resizeEdge & ResizeEdge.East) != 0)
                {
                    right = Math.Clamp(point.X, left + minimum, _image.Width);
                }

                if ((_resizeEdge & ResizeEdge.North) != 0)
                {
                    top = Math.Clamp(point.Y, 0, bottom - minimum);
                }

                if ((_resizeEdge & ResizeEdge.South) != 0)
                {
                    bottom = Math.Clamp(point.Y, top + minimum, _image.Height);
                }

                SetSelection(new Rect(left, top, right - left, bottom - top));
                UpdateVisuals();
                break;
            }

            case DragMode.DrawAnnotation:
                UpdateAnnotationPreview(point);
                break;
        }
    }

    private void OnRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_closed)
        {
            return;
        }

        var source = e.OriginalSource as DependencyObject;
        if (source is not null && IsDescendantOf(source, _toolbarHost))
        {
            // Keep normal context-menu behavior available for toolbar controls.
            return;
        }

        if (source is not null &&
            _activeTextBox is not null &&
            IsDescendantOf(source, _activeTextBox))
        {
            // Let the text box's own context menu handle right-clicks inside it.
            return;
        }

        // Right-click anywhere on the overlay (including the grey area outside
        // the selection) cancels the screenshot.
        e.Handled = true;
        Close();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_closed || e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        var source = e.OriginalSource as DependencyObject;
        if (source is not null && IsDescendantOf(source, _toolbarHost))
        {
            return;
        }

        if (source is not null && _activeTextBox is not null && IsDescendantOf(source, _activeTextBox))
        {
            return;
        }

        if (_activeTextBox is not null)
        {
            CommitTextEditing();
            e.Handled = true;
            return;
        }

        var point = ClampPoint(ToPixel(e.GetPosition(this)));

        if (_activeTool == ToolKind.Move &&
            _hasSelection &&
            e.ClickCount == 2 &&
            _selection.Contains(point))
        {
            e.Handled = true;
            FinishAndCopy();
            return;
        }

        if (!_hasSelection &&
            _dragMode == DragMode.None &&
            _autoSuggestEnabled &&
            CurrentSuggestion is { } suggestion &&
            suggestion.LocalPixelRect.Contains(point))
        {
            // Do not decide yet whether this is a click on the suggested
            // region or a press-and-drag new selection. Mouse movement beyond
            // a small threshold turns it into the normal drag path; releasing
            // without that movement accepts the suggestion.
            _dragMode = DragMode.PendingSuggestionClick;
            _dragStart = point;
            _pendingSuggestionRect = suggestion.LocalPixelRect;
            _suggestionTimer.Stop();
            CaptureMouse();
            e.Handled = true;
            return;
        }

        if (_hasSelection)
        {
            if (_activeTool == ToolKind.Move)
            {
                var edge = HitTestHandle(point);
                if (edge != ResizeEdge.None)
                {
                    _dragMode = DragMode.ResizeSelection;
                    _dragStart = point;
                    _dragStartRect = _selection;
                    _resizeEdge = edge;
                    CaptureMouse();
                    e.Handled = true;
                    return;
                }

                if (_selection.Contains(point))
                {
                    _dragMode = DragMode.MoveSelection;
                    _dragStart = point;
                    _dragStartRect = _selection;
                    CaptureMouse();
                    e.Handled = true;
                    return;
                }
            }
            else if (_selection.Contains(point))
            {
                if (_activeTool == ToolKind.Text)
                {
                    BeginTextEditing(point);
                }
                else
                {
                    BeginAnnotation(point);
                }

                e.Handled = true;
                return;
            }
        }

        // Starting a new selection discards annotations from the old selection.
        ClearAnnotations();
        ClearSuggestion(updateVisuals: false);
        _dragMode = DragMode.NewSelection;
        _dragStart = point;
        _hasSelection = false;
        _selection = Rect.Empty;
        _annotationLayer.Preview = null;
        _preview = null;
        _annotationLayer.InvalidateLayer();
        CaptureMouse();
        e.Handled = true;
        UpdateVisuals();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_closed)
        {
            return;
        }

        var mouseDip = e.GetPosition(this);
        var point = ClampPoint(ToPixel(mouseDip));
        var source = e.OriginalSource as DependencyObject;
        bool overChrome = source is not null &&
                          (IsDescendantOf(source, _toolbarHost) ||
                           (_activeTextBox is not null && IsDescendantOf(source, _activeTextBox)));
        UpdatePrecisionTools(mouseDip, overChrome);
        if (_dragMode == DragMode.None)
        {
            if (overChrome)
            {
                return;
            }

            UpdateHoverCursor(point);
            RequestSuggestionRefresh(mouseDip);
            return;
        }

        ApplyDragPoint(point);

        e.Handled = true;
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _dragMode == DragMode.None)
        {
            return;
        }

        var mode = _dragMode;
        _dragMode = DragMode.None;
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        if (mode == DragMode.PendingSuggestionClick)
        {
            var suggestion = _pendingSuggestionRect;
            _pendingSuggestionRect = Rect.Empty;
            _suggestionTimer.Stop();
            ClearSuggestion(updateVisuals: false);
            SetSelection(suggestion);
            if (_hasSelection)
            {
                if (_autoStartLongAfterSelection)
                {
                    _autoStartLongAfterSelection = false;
                    if (StartLongCaptureAndClose())
                    {
                        e.Handled = true;
                        return;
                    }
                }

                SelectMoveToolUi();
            }

            UpdateVisuals();
            e.Handled = true;
            return;
        }

        if (mode == DragMode.NewSelection)
        {
            double minimum = Math.Max(2, 4 * UniformScale);
            if (_hasSelection && _selection.Width >= minimum && _selection.Height >= minimum)
            {
                if (_autoStartLongAfterSelection)
                {
                    _autoStartLongAfterSelection = false;
                    if (StartLongCaptureAndClose())
                    {
                        e.Handled = true;
                        return;
                    }
                }

                SelectMoveToolUi();
                UpdateVisuals();
            }
            else
            {
                _hasSelection = false;
                _selection = Rect.Empty;
                UpdateVisuals();
            }
        }
        else if (mode == DragMode.DrawAnnotation)
        {
            FinishAnnotationPreview();
        }
        else
        {
            UpdateVisuals();
        }

        e.Handled = true;
    }

    private void OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_dragMode == DragMode.None)
        {
            return;
        }

        _dragMode = DragMode.None;
        _pendingSuggestionRect = Rect.Empty;
        _preview = null;
        _annotationLayer.Preview = null;
        _annotationLayer.InvalidateLayer();
        UpdateVisuals();
    }

    private ResizeEdge HitTestHandle(Point point)
    {
        if (!_hasSelection || _activeTool != ToolKind.Move)
        {
            return ResizeEdge.None;
        }

        double tolerance = 8 * UniformScale;
        bool nearLeft = Math.Abs(point.X - _selection.Left) <= tolerance;
        bool nearRight = Math.Abs(point.X - _selection.Right) <= tolerance;
        bool nearTop = Math.Abs(point.Y - _selection.Top) <= tolerance;
        bool nearBottom = Math.Abs(point.Y - _selection.Bottom) <= tolerance;
        bool inX = point.X >= _selection.Left - tolerance && point.X <= _selection.Right + tolerance;
        bool inY = point.Y >= _selection.Top - tolerance && point.Y <= _selection.Bottom + tolerance;

        if (nearLeft && nearTop)
        {
            return ResizeEdge.NorthWest;
        }

        if (nearRight && nearTop)
        {
            return ResizeEdge.NorthEast;
        }

        if (nearRight && nearBottom)
        {
            return ResizeEdge.SouthEast;
        }

        if (nearLeft && nearBottom)
        {
            return ResizeEdge.SouthWest;
        }

        if (nearLeft && inY)
        {
            return ResizeEdge.West;
        }

        if (nearRight && inY)
        {
            return ResizeEdge.East;
        }

        if (nearTop && inX)
        {
            return ResizeEdge.North;
        }

        if (nearBottom && inX)
        {
            return ResizeEdge.South;
        }

        return ResizeEdge.None;
    }

    private void UpdateHoverCursor(Point point)
    {
        var cursor = Cursors.Cross;
        if (_hasSelection)
        {
            if (_activeTool == ToolKind.Move)
            {
                var edge = HitTestHandle(point);
                if (edge != ResizeEdge.None)
                {
                    cursor = CursorFor(edge);
                }
                else if (_selection.Contains(point))
                {
                    cursor = Cursors.SizeAll;
                }
            }
            else if (_selection.Contains(point))
            {
                cursor = _activeTool == ToolKind.Text ? Cursors.IBeam : Cursors.Cross;
            }
        }

        if (!ReferenceEquals(Cursor, cursor))
        {
            Cursor = cursor;
        }
    }

    private static Cursor CursorFor(ResizeEdge edge)
    {
        return edge switch
        {
            ResizeEdge.NorthWest or ResizeEdge.SouthEast => Cursors.SizeNWSE,
            ResizeEdge.NorthEast or ResizeEdge.SouthWest => Cursors.SizeNESW,
            ResizeEdge.North or ResizeEdge.South => Cursors.SizeNS,
            ResizeEdge.East or ResizeEdge.West => Cursors.SizeWE,
            _ => Cursors.Cross,
        };
    }

    private void BeginAnnotation(Point point)
    {
        var start = ClampPointToSelection(point);
        double thickness = _strokeDip * UniformScale;
        _dragStart = start;
        _dragMode = DragMode.DrawAnnotation;
        _preview = new Annotation
        {
            Kind = _activeTool,
            Color = _color,
            Thickness = thickness,
            FontSize = 22 * _scaleY,
            BlockSize = Math.Max(2, (int)Math.Round(10 * UniformScale)),
            Start = start,
            End = start,
            Rect = new Rect(start, new Size(0, 0)),
        };

        if (_activeTool == ToolKind.Pen)
        {
            _preview.Points.Add(start);
        }

        _annotationLayer.Preview = _preview;
        _annotationLayer.InvalidateLayer();
        CaptureMouse();
    }

    private void UpdateAnnotationPreview(Point point)
    {
        if (_preview is null)
        {
            return;
        }

        var end = ClampPointToSelection(point);
        switch (_preview.Kind)
        {
            case ToolKind.Rectangle:
            case ToolKind.Ellipse:
            case ToolKind.Mosaic:
                _preview.Rect = NormalizeRect(_dragStart, end);
                break;
            case ToolKind.Arrow:
                _preview.End = end;
                break;
            case ToolKind.Pen:
            {
                var last = _preview.Points[^1];
                if ((end - last).Length >= Math.Max(0.7, 1.0 * UniformScale))
                {
                    _preview.Points.Add(end);
                }

                break;
            }
        }

        _annotationLayer.InvalidateLayer();
    }

    private void FinishAnnotationPreview()
    {
        var preview = _preview;
        _preview = null;
        _annotationLayer.Preview = null;
        if (preview is null)
        {
            return;
        }

        double minimum = 3 * UniformScale;
        bool valid = preview.Kind switch
        {
            ToolKind.Rectangle or ToolKind.Ellipse or ToolKind.Mosaic =>
                preview.Rect.Width >= minimum && preview.Rect.Height >= minimum,
            ToolKind.Arrow => (preview.End - preview.Start).Length >= Math.Max(4, 6 * UniformScale),
            ToolKind.Pen => preview.Points.Count >= 2,
            _ => false,
        };
        if (valid)
        {
            _annotationLayer.Annotations.Add(preview);
        }

        _annotationLayer.InvalidateLayer();
        UpdateToolbarState();
    }

    private void BeginTextEditing(Point point)
    {
        if (_activeTextBox is not null)
        {
            CommitTextEditing();
        }

        _textAnchor = ClampPointToSelection(point);
        var maximumWidth = Math.Max(48, (_selection.Right - _textAnchor.X) / _scaleX);
        var textBox = new TextBox
        {
            Foreground = new SolidColorBrush(_color),
            CaretBrush = new SolidColorBrush(_color),
            Background = new SolidColorBrush(Color.FromArgb(28, 0, 0, 0)),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 1, 2, 1),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 22,
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.NoWrap,
            MinWidth = 48,
            MaxWidth = maximumWidth,
            FocusVisualStyle = null,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        textBox.SetValue(
            System.Windows.Controls.ScrollViewer.HorizontalScrollBarVisibilityProperty,
            ScrollBarVisibility.Hidden);
        textBox.PreviewKeyDown += OnTextEditorKeyDown;
        textBox.LostKeyboardFocus += OnTextEditorLostFocus;
        Canvas.SetLeft(textBox, _textAnchor.X / _scaleX);
        Canvas.SetTop(textBox, _textAnchor.Y / _scaleY);
        _editorLayer.Children.Add(textBox);
        _activeTextBox = textBox;

        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                if (ReferenceEquals(_activeTextBox, textBox))
                {
                    textBox.Focus();
                    Keyboard.Focus(textBox);
                }
            }),
            System.Windows.Threading.DispatcherPriority.Input);
    }

    private void OnTextEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelTextEditing();
        }
        else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
        {
            e.Handled = true;
            CommitTextEditing();
        }
    }

    private void OnTextEditorLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _activeTextBox))
        {
            CommitTextEditing();
        }
    }

    private void CommitTextEditing()
    {
        var textBox = _activeTextBox;
        if (textBox is null)
        {
            return;
        }

        _activeTextBox = null;
        textBox.PreviewKeyDown -= OnTextEditorKeyDown;
        textBox.LostKeyboardFocus -= OnTextEditorLostFocus;
        var text = textBox.Text.TrimEnd('\r', '\n');
        _editorLayer.Children.Remove(textBox);
        if (!string.IsNullOrWhiteSpace(text))
        {
            _annotationLayer.Annotations.Add(new Annotation
            {
                Kind = ToolKind.Text,
                Text = text,
                Start = _textAnchor,
                Color = _color,
                Thickness = _strokeDip * UniformScale,
                FontSize = 22 * _scaleY,
            });
            _annotationLayer.InvalidateLayer();
        }

        UpdateToolbarState();
        if (IsLoaded)
        {
            _root.Focus();
            Keyboard.Focus(_root);
        }
    }

    private void CancelTextEditing()
    {
        var textBox = _activeTextBox;
        if (textBox is null)
        {
            return;
        }

        _activeTextBox = null;
        textBox.PreviewKeyDown -= OnTextEditorKeyDown;
        textBox.LostKeyboardFocus -= OnTextEditorLostFocus;
        _editorLayer.Children.Remove(textBox);
        UpdateToolbarState();
        if (IsLoaded)
        {
            _root.Focus();
            Keyboard.Focus(_root);
        }
    }

    private void Undo()
    {
        CommitTextEditing();
        if (_annotationLayer.Annotations.Count == 0)
        {
            return;
        }

        _annotationLayer.Annotations.RemoveAt(_annotationLayer.Annotations.Count - 1);
        _annotationLayer.InvalidateLayer();
        UpdateToolbarState();
    }

    private void ClearAnnotations()
    {
        if (_annotationLayer.Annotations.Count == 0)
        {
            return;
        }

        _annotationLayer.Annotations.Clear();
        _annotationLayer.Preview = null;
        _preview = null;
        _annotationLayer.InvalidateLayer();
        UpdateToolbarState();
    }

    private void UpdateToolbarState()
    {
        _undoButton.IsEnabled = _annotationLayer.Annotations.Count > 0;
    }

    private void FinishAndCopy()
    {
        if (_isFinishing || _dragMode != DragMode.None || !_hasSelection)
        {
            return;
        }

        CommitTextEditing();
        var region = GetSelectionLocalPixelRect();
        if (region.IsEmpty)
        {
            return;
        }

        try
        {
            _isFinishing = true;
            var composed = AnnotationComposer.Compose(_image, _annotationLayer.Annotations, region);
            if (!ClipboardService.TryCopyImage(composed, out var error))
            {
                _isFinishing = false;
                _app.ShowError(error ?? "复制到剪贴板失败。");
                return;
            }

            Close();
        }
        catch (Exception ex)
        {
            _isFinishing = false;
            Log.Error("Failed to compose or copy the screenshot.", ex);
            _app.ShowError("生成截图失败：" + ex.Message);
        }
    }

    private void SaveSelection()
    {
        if (_isFinishing || _dragMode != DragMode.None || !_hasSelection)
        {
            return;
        }

        CommitTextEditing();
        var region = GetSelectionLocalPixelRect();
        if (region.IsEmpty)
        {
            return;
        }

        try
        {
            _isFinishing = true;
            var composed = AnnotationComposer.Compose(_image, _annotationLayer.Annotations, region);
            bool saved = ImageIo.TrySaveWithDialog(this, composed, Brand.DisplayName, out _, out var error);
            _isFinishing = false;
            if (!string.IsNullOrEmpty(error))
            {
                _app.ShowError(error);
                return;
            }

            if (saved)
            {
                Close();
            }
        }
        catch (Exception ex)
        {
            _isFinishing = false;
            Log.Error("Failed to save the screenshot.", ex);
            _app.ShowError("保存截图失败：" + ex.Message);
        }
    }

    private void PinSelection()
    {
        if (_isFinishing || _dragMode != DragMode.None || !_hasSelection)
        {
            return;
        }

        CommitTextEditing();
        var region = GetSelectionLocalPixelRect();
        if (region.IsEmpty)
        {
            return;
        }

        try
        {
            _isFinishing = true;
            var composed = AnnotationComposer.Compose(_image, _annotationLayer.Annotations, region);
            PinWindow.ShowPinned(composed, GetSelectionScreenPixelRect(), _monitor, _scaleX);
            Close();
        }
        catch (Exception ex)
        {
            _isFinishing = false;
            Log.Error("Failed to pin the screenshot.", ex);
            _app.ShowError("贴图失败：" + ex.Message);
        }
    }

    private bool StartLongCaptureAndClose()
    {
        if (!_hasSelection)
        {
            return false;
        }

        var region = GetSelectionLocalPixelRect();
        if (region.IsEmpty)
        {
            return false;
        }

        try
        {
            var initialFrame = _image.Crop(region);
            var screenRegion = new PixelRect(
                _monitor.Bounds.X + region.X,
                _monitor.Bounds.Y + region.Y,
                region.Width,
                region.Height);
            CancelTextEditing();
            if (_app.StartLongCapture(screenRegion, initialFrame))
            {
                Close();
                return true;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Failed to transition to long screenshot capture.", ex);
            _app.ShowError("无法开始长截图：" + ex.Message);
        }

        return false;
    }

    private static bool IsDescendantOf(DependencyObject source, DependencyObject ancestor)
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }
}
