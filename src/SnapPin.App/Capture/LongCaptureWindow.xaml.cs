using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SnapPin.App.Services;
using SnapPin.Core.Imaging;
using SnapPin.Core.Stitching;

namespace SnapPin.App.Capture;

public partial class LongCaptureWindow : Window
{
    private const long PixelBudgetBytes = 150_000_000;

    private readonly PixelRect _region;
    private readonly MonitorInfo _monitor;
    private readonly StitchOptions _options;
    private readonly DispatcherTimer _timer;
    private readonly int _wheelNotches;
    private LongScreenshotStitcher _stitcher;
    private bool _needsFreshFirstFrame = true;
    private ulong _lastObservedHash;
    private ulong _lastProcessedHash;
    private ulong _lastFailedHash;
    private int _stableTicks;
    private int _processedVersion;
    private StitchResult _lastResult;
    private int _captureFailures;
    private bool _autoRunning;
    private bool _closing;
    private LongCaptureFrameWindow? _selectionFrame;
    private CancellationTokenSource? _autoCts;
    private (int X, int Y)? _savedCursor;

    public LongCaptureWindow(PixelRect region, ImageBuffer initialFrame, MonitorInfo monitor)
    {
        _region = region;
        _monitor = monitor;
        long byBudget = PixelBudgetBytes / Math.Max(1L, (long)region.Width * 4);
        int maxHeight = Math.Max(initialFrame.Height, (int)Math.Min(30_000, byBudget));
        _options = new StitchOptions { MaxHeight = maxHeight };
        _stitcher = new LongScreenshotStitcher(_options);
        _stitcher.TryAppend(initialFrame);
        // One wheel notch per automatic step. Larger jumps were the main
        // cause of "no overlap" on apps with a big wheel step; slower but
        // far more reliable.
        _wheelNotches = 1;

        InitializeComponent();
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(140),
        };
        _timer.Tick += OnTimerTick;

        UpdatePreviewAndStats();
        AutoScrollButton.IsEnabled = false;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!PlaceOutsideRegion())
        {
            Close();
            return;
        }

        _selectionFrame = new LongCaptureFrameWindow(_region, _monitor);
        _selectionFrame.Show();

        // Make sure the toolbar stays above the click-through selection frame.
        var toolbarHandle = new WindowInteropHelper(this).Handle;
        if (toolbarHandle != IntPtr.Zero)
        {
            NativeMethods.SetWindowPos(
                toolbarHandle,
                NativeMethods.HWND_TOPMOST,
                0,
                0,
                0,
                0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }

        _timer.Start();
        Activate();
        Focus();
    }

    private bool PlaceOutsideRegion()
    {
        UpdateLayout();
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || !NativeMethods.GetWindowRect(handle, out var rect))
        {
            return true;
        }

        int width = rect.Width;
        int height = rect.Height;
        const int margin = 12;
        const int edge = 8;

        foreach (var bounds in new[] { _monitor.WorkArea, _monitor.Bounds })
        {
            var candidates = new (int X, int Y)[]
            {
                // Below and above the selection, horizontally centered.
                (Math.Clamp(_region.X + (_region.Width - width) / 2, bounds.X + edge, Math.Max(bounds.X + edge, bounds.Right - width - edge)),
                    _region.Bottom + margin),
                (Math.Clamp(_region.X + (_region.Width - width) / 2, bounds.X + edge, Math.Max(bounds.X + edge, bounds.Right - width - edge)),
                    _region.Y - height - margin),
                // To the right and left, vertically centered.
                (_region.Right + margin,
                    Math.Clamp(_region.Y + (_region.Height - height) / 2, bounds.Y + edge, Math.Max(bounds.Y + edge, bounds.Bottom - height - edge))),
                (_region.X - width - margin,
                    Math.Clamp(_region.Y + (_region.Height - height) / 2, bounds.Y + edge, Math.Max(bounds.Y + edge, bounds.Bottom - height - edge))),
            };

            foreach (var candidate in candidates)
            {
                var candidateRect = new PixelRect(candidate.X, candidate.Y, width, height);
                if (candidateRect.X < bounds.X + edge ||
                    candidateRect.Y < bounds.Y + edge ||
                    candidateRect.Right > bounds.Right - edge ||
                    candidateRect.Bottom > bounds.Bottom - edge)
                {
                    continue;
                }

                if (!candidateRect.Intersect(_region).IsEmpty)
                {
                    continue;
                }

                NativeMethods.SetWindowPos(
                    handle,
                    NativeMethods.HWND_TOPMOST,
                    candidate.X,
                    candidate.Y,
                    width,
                    height,
                    NativeMethods.SWP_NOACTIVATE);
                return true;
            }
        }

        var app = (App)Application.Current;
        app.ShowError("当前选区几乎占满屏幕，长截图工具条没有可用位置。请缩小选区后重试。");
        return false;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_closing)
        {
            return;
        }

        ImageBuffer frame;
        try
        {
            frame = ScreenCaptureService.Capture(_region);
            _captureFailures = 0;
        }
        catch (Exception ex)
        {
            _captureFailures++;
            if (_captureFailures == 1 || _captureFailures % 20 == 0)
            {
                Log.Error($"Failed to capture the long screenshot region ({_captureFailures}).", ex);
            }

            if (_captureFailures >= 12)
            {
                _timer.Stop();
                SetStatus("屏幕捕获失败：" + ex.Message, warning: true);
                _autoCts?.Cancel();
            }

            return;
        }

        if (_needsFreshFirstFrame)
        {
            ResetWithFreshFrame(frame);
            return;
        }

        ulong hash = HashPixels(frame);
        if (hash == _lastObservedHash)
        {
            _stableTicks++;
        }
        else
        {
            _lastObservedHash = hash;
            _stableTicks = 1;
        }

        bool stable = _stableTicks >= 2;
        if (hash == _lastProcessedHash)
        {
            return;
        }

        if (hash == _lastFailedHash)
        {
            // The frame was already tried while it was still moving. Report
            // the failure only once the page actually settles on it.
            if (stable && _stableTicks == 2)
            {
                SetStatus("未识别到稳定的重叠区域。请将页面往回滚动一点再停下，或减少滚动幅度。", warning: true);
            }

            return;
        }

        // Automatic scrolling waits for a settled frame (one small wheel
        // notch at a time). Manual scrolling processes every changed frame,
        // so intermediate frames during smooth scrolling are not lost.
        if (_autoRunning && !stable)
        {
            return;
        }

        StitchResult result;
        try
        {
            result = _stitcher.TryAppend(frame);
        }
        catch (Exception ex)
        {
            Log.Error("Stitcher failed while appending a frame.", ex);
            SetStatus("拼接失败：" + ex.Message, warning: true);
            _timer.Stop();
            _autoCts?.Cancel();
            return;
        }

        _lastResult = result;
        _processedVersion++;

        switch (result.Status)
        {
            case StitchStatus.Added:
                _lastProcessedHash = hash;
                _lastFailedHash = 0;
                UpdatePreviewAndStats();
                string fixedBands = _stitcher.FixedTopRows > 0 || _stitcher.FixedBottomRows > 0
                    ? $"（已忽略固定条带：上 {_stitcher.FixedTopRows} px / 下 {_stitcher.FixedBottomRows} px）"
                    : string.Empty;
                SetStatus($"已拼接 {result.FrameCount} 屏{fixedBands}，继续滚动页面，停止后会自动捕获。");
                break;
            case StitchStatus.NoOverlap:
                _lastFailedHash = hash;
                if (stable)
                {
                    SetStatus("未识别到稳定的重叠区域。请将页面往回滚动一点再停下，或减少滚动幅度。", warning: true);
                }

                break;
            case StitchStatus.HeightLimitReached:
                _lastFailedHash = hash;
                SetStatus("已达到长截图长度上限，点击「完成」保存当前结果。", warning: true);
                _autoCts?.Cancel();
                break;
            case StitchStatus.Duplicate:
                _lastProcessedHash = hash;
                break;
            default:
                _lastFailedHash = hash;
                SetStatus("画面尺寸发生了变化，请重新开始长截图。", warning: true);
                _autoCts?.Cancel();
                break;
        }
    }

    private void ResetWithFreshFrame(ImageBuffer frame)
    {
        _needsFreshFirstFrame = false;
        _stitcher = new LongScreenshotStitcher(_options);
        var result = _stitcher.TryAppend(frame);
        if (result.Status != StitchStatus.Started)
        {
            SetStatus("无法初始化长截图。", warning: true);
            _timer.Stop();
            return;
        }

        _lastObservedHash = HashPixels(frame);
        _lastProcessedHash = _lastObservedHash;
        _lastFailedHash = 0;
        _lastResult = result;
        _stableTicks = 1;
        _processedVersion++;
        AutoScrollButton.IsEnabled = true;
        UpdatePreviewAndStats();
        SetStatus("准备就绪。在选区内滚动页面，或点击「自动滚动」。");
    }

    private static ulong HashPixels(ImageBuffer image)
    {
        ReadOnlySpan<byte> bytes = image.Pixels;
        var words = MemoryMarshal.Cast<byte, ulong>(bytes);
        ulong hash = 14695981039346656037UL;
        foreach (ulong word in words)
        {
            hash ^= word;
            hash *= 1099511628211UL;
        }

        for (int i = words.Length * 8; i < bytes.Length; i++)
        {
            hash ^= bytes[i];
            hash *= 1099511628211UL;
        }

        return hash;
    }

    private void UpdatePreviewAndStats()
    {
        try
        {
            var snapshot = _stitcher.Snapshot();
            PreviewImage.Source = ScreenCaptureService.ToBitmapSource(snapshot);
            double targetWidth = Math.Min(348, snapshot.Width);
            PreviewImage.Width = targetWidth;
            PreviewImage.Height = snapshot.Height * targetWidth / snapshot.Width;
            StatsText.Text = $"{snapshot.Width} × {snapshot.Height} px   ·   已拼接 {_stitcher.FrameCount} 屏";

            // Follow the newest content: the thumbnails used to stay pinned at
            // the top after each appended frame.
            PreviewScroll.ScrollToEnd();
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    if (!_closing)
                    {
                        PreviewScroll.ScrollToEnd();
                    }
                }),
                DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            Log.Error("Failed to update long screenshot preview.", ex);
        }
    }

    private void SetStatus(string text, bool warning = false)
    {
        StatusText.Text = text;
        StatusText.Foreground = new SolidColorBrush(
            warning ? Color.FromRgb(255, 214, 10) : Color.FromRgb(149, 197, 255));
    }

    private async void OnAutoScrollClick(object sender, RoutedEventArgs e)
    {
        if (_closing)
        {
            return;
        }

        if (_autoRunning)
        {
            _autoCts?.Cancel();
            return;
        }

        if (_needsFreshFirstFrame)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _autoCts = cts;
        _autoRunning = true;
        AutoScrollButton.Content = "停止滚动";
        FinishButton.IsEnabled = false;
        if (NativeMethods.GetCursorPos(out var cursor))
        {
            _savedCursor = (cursor.X, cursor.Y);
        }

        SetStatus("自动滚动中… 请勿移动鼠标，点击「停止滚动」可随时暂停。");
        try
        {
            await AutoScrollLoopAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // The user paused auto-scroll or closed the window.
        }
        catch (Exception ex)
        {
            Log.Error("Auto-scroll failed.", ex);
            SetStatus("自动滚动出错：" + ex.Message, warning: true);
        }
        finally
        {
            if (!_closing)
            {
                _autoRunning = false;
                FinishButton.IsEnabled = true;
                AutoScrollButton.Content = "自动滚动";
            }

            if (ReferenceEquals(_autoCts, cts))
            {
                _autoCts = null;
            }

            cts.Dispose();
            RestoreCursor();
        }
    }

    private async Task AutoScrollLoopAsync(CancellationToken cancellationToken)
    {
        int idleRounds = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            int versionBefore = _processedVersion;
            int centerX = _region.X + _region.Width / 2;
            int centerY = _region.Y + _region.Height / 2;
            NativeMethods.SetCursorPos(centerX, centerY);
            NativeMethods.mouse_event(
                NativeMethods.MOUSEEVENTF_WHEEL,
                0,
                0,
                -NativeMethods.WHEEL_DELTA * _wheelNotches,
                UIntPtr.Zero);

            long started = Environment.TickCount64;
            bool noChange = false;
            while (Environment.TickCount64 - started < 3200 && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(80, cancellationToken);
                if (_processedVersion != versionBefore)
                {
                    break;
                }

                if (Environment.TickCount64 - started > 900 &&
                    _stableTicks >= 2 &&
                    _lastObservedHash == _lastProcessedHash)
                {
                    noChange = true;
                    break;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (_processedVersion != versionBefore)
            {
                switch (_lastResult.Status)
                {
                    case StitchStatus.Added:
                        idleRounds = 0;
                        continue;
                    case StitchStatus.NoOverlap:
                        SetStatus("页面滚动幅度过大，未能拼接。请手动回滚一点后重试，或减少每次滚动量。", warning: true);
                        return;
                    case StitchStatus.HeightLimitReached:
                        SetStatus("已达到长截图长度上限，点击「完成」保存当前结果。", warning: true);
                        return;
                    case StitchStatus.InvalidFrame:
                        SetStatus("画面尺寸发生了变化，自动滚动已停止。", warning: true);
                        return;
                    default:
                        idleRounds++;
                        break;
                }
            }
            else if (noChange)
            {
                idleRounds++;
            }
            else
            {
                idleRounds++;
            }

            if (idleRounds >= 2)
            {
                SetStatus(
                    noChange
                        ? "已到达页面底部（或当前窗口不响应滚动），点击「完成」保存结果。"
                        : "未能通过自动滚动获得新内容，请改用手动滚动。",
                    warning: !noChange);
                return;
            }
        }
    }

    private void RestoreCursor()
    {
        if (_savedCursor is { } cursor)
        {
            NativeMethods.SetCursorPos(cursor.X, cursor.Y);
            _savedCursor = null;
        }
    }

    private void OnFinishClick(object sender, RoutedEventArgs e) => FinishNow();

    private void FinishNow()
    {
        if (_closing)
        {
            return;
        }

        _autoCts?.Cancel();
        try
        {
            var snapshot = _stitcher.Snapshot();
            var preview = new ImagePreviewWindow(snapshot, _monitor);
            preview.Show();
            Close();
        }
        catch (Exception ex)
        {
            Log.Error("Failed to open the long screenshot preview.", ex);
            ((App)Application.Current).ShowError("打开长截图预览失败：" + ex.Message);
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Enter && !_autoRunning)
        {
            e.Handled = true;
            FinishNow();
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _closing = true;
        _timer.Stop();
        _autoCts?.Cancel();
        _autoRunning = false;
        RestoreCursor();
        PreviewImage.Source = null;
        _selectionFrame?.Close();
        _selectionFrame = null;
    }
}
