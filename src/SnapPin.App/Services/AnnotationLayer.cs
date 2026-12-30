using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapPin.App.Models;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Services;

/// <summary>
/// Renders annotations in a WPF element using pixel coordinates, scaled down to
/// device-independent units by the overlay.
/// </summary>
public sealed class AnnotationLayer : FrameworkElement
{
    private readonly Dictionary<Annotation, BitmapSource> _mosaicCache = [];

    public ImageBuffer? Source { get; set; }
    public double PixelScaleX { get; set; } = 1;
    public double PixelScaleY { get; set; } = 1;
    public List<Annotation> Annotations { get; } = [];
    public Annotation? Preview { get; set; }

    public void InvalidateLayer() => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        if (Source is null || PixelScaleX <= 0 || PixelScaleY <= 0)
        {
            return;
        }

        dc.PushTransform(new ScaleTransform(1.0 / PixelScaleX, 1.0 / PixelScaleY));
        foreach (var annotation in Annotations)
        {
            AnnotationRenderer.Draw(dc, annotation, Source, _mosaicCache);
        }

        if (Preview is not null)
        {
            if (Preview.Kind == ToolKind.Mosaic)
            {
                DrawMosaicPreview(dc, Preview);
            }
            else
            {
                AnnotationRenderer.Draw(dc, Preview, Source, _mosaicCache);
            }
        }

        dc.Pop();
    }

    private void DrawMosaicPreview(DrawingContext dc, Annotation preview)
    {
        if (preview.Rect.Width <= 0 || preview.Rect.Height <= 0)
        {
            return;
        }

        var accent = Color.FromRgb(10, 132, 255);
        var fill = new SolidColorBrush(Color.FromArgb(48, accent.R, accent.G, accent.B));
        double scale = Math.Max(1, Math.Max(PixelScaleX, PixelScaleY));
        double thickness = 1.5 * scale;
        var pen = new Pen(new SolidColorBrush(accent), thickness)
        {
            DashStyle = new DashStyle([4 * scale, 3 * scale], 0),
        };
        dc.DrawRectangle(fill, pen, preview.Rect);
    }
}
