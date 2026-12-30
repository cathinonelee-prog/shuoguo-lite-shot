using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapPin.App.Models;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Services;

public static class AnnotationRenderer
{
    private static readonly Typeface UiTypeface = new(
        new FontFamily("Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal,
        FontWeights.Normal,
        FontStretches.Normal);

    public static void Draw(
        DrawingContext dc,
        Annotation annotation,
        ImageBuffer baseImage,
        IDictionary<Annotation, BitmapSource>? mosaicCache = null)
    {
        var brush = new SolidColorBrush(annotation.Color);
        double thickness = Math.Max(1, annotation.Thickness);
        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };

        switch (annotation.Kind)
        {
            case ToolKind.Rectangle:
            {
                var rect = annotation.Rect;
                if (rect.Width <= 0 || rect.Height <= 0)
                {
                    return;
                }

                double radius = Math.Min(6, Math.Min(rect.Width, rect.Height) / 5);
                dc.DrawRoundedRectangle(null, pen, rect, radius, radius);
                return;
            }
            case ToolKind.Ellipse:
            {
                var rect = annotation.Rect;
                if (rect.Width <= 0 || rect.Height <= 0)
                {
                    return;
                }

                dc.DrawEllipse(
                    null,
                    pen,
                    new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2),
                    rect.Width / 2,
                    rect.Height / 2);
                return;
            }
            case ToolKind.Arrow:
                DrawArrow(dc, annotation, brush, thickness);
                return;
            case ToolKind.Pen:
            {
                if (annotation.Points.Count < 2)
                {
                    return;
                }

                var geometry = new StreamGeometry();
                using (var context = geometry.Open())
                {
                    context.BeginFigure(annotation.Points[0], isFilled: false, isClosed: false);
                    for (int i = 1; i < annotation.Points.Count; i++)
                    {
                        context.LineTo(annotation.Points[i], isStroked: true, isSmoothJoin: true);
                    }
                }

                geometry.Freeze();
                dc.DrawGeometry(null, pen, geometry);
                return;
            }
            case ToolKind.Text:
                DrawText(dc, annotation);
                return;
            case ToolKind.Mosaic:
            {
                if (mosaicCache is null)
                {
                    return;
                }

                var region = MosaicRenderer.ToPixelRect(annotation.Rect, baseImage.Width, baseImage.Height);
                if (region.IsEmpty)
                {
                    return;
                }

                if (!mosaicCache.TryGetValue(annotation, out var bitmap))
                {
                    var pixelated = MosaicRenderer.PixelateRegion(baseImage, region, annotation.BlockSize);
                    bitmap = ScreenCaptureService.ToBitmapSource(pixelated);
                    mosaicCache[annotation] = bitmap;
                }

                var drawing = new ImageDrawing(bitmap, new Rect(region.X, region.Y, region.Width, region.Height));
                RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.NearestNeighbor);
                dc.DrawDrawing(drawing);
                return;
            }
        }
    }

    private static void DrawArrow(DrawingContext dc, Annotation annotation, Brush brush, double thickness)
    {
        var start = annotation.Start;
        var end = annotation.End;
        var direction = end - start;
        if (direction.Length < 0.01)
        {
            return;
        }

        direction.Normalize();
        var perpendicular = new Vector(-direction.Y, direction.X);
        double headLength = Math.Clamp(thickness * 4.5, 12, 48);
        double headWidth = headLength * 0.75;
        var basePoint = end - direction * headLength;

        var linePen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Flat,
            LineJoin = PenLineJoin.Round,
        };
        dc.DrawLine(linePen, start, basePoint);

        var head = new StreamGeometry();
        using (var context = head.Open())
        {
            context.BeginFigure(end, isFilled: true, isClosed: true);
            context.LineTo(basePoint + perpendicular * (headWidth / 2), isStroked: false, isSmoothJoin: false);
            context.LineTo(basePoint - perpendicular * (headWidth / 2), isStroked: false, isSmoothJoin: false);
        }

        head.Freeze();
        dc.DrawGeometry(brush, null, head);
    }

    private static void DrawText(DrawingContext dc, Annotation annotation)
    {
        if (string.IsNullOrEmpty(annotation.Text))
        {
            return;
        }

        var color = annotation.Color;
        double luminance = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;
        var outlineColor = luminance > 0.62
            ? Color.FromArgb(215, 0, 0, 0)
            : Color.FromArgb(230, 255, 255, 255);
        var fill = new SolidColorBrush(color);
        var outlinePen = new Pen(new SolidColorBrush(outlineColor), Math.Max(2.0, annotation.Thickness * 0.55))
        {
            LineJoin = PenLineJoin.Round,
        };

        var lines = annotation.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        double y = annotation.Start.Y;
        double emptyLineHeight = annotation.FontSize * 1.32;

        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                y += emptyLineHeight;
                continue;
            }

            var formatted = new FormattedText(
                line,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                UiTypeface,
                annotation.FontSize,
                fill,
                pixelsPerDip: 1.0);
            var geometry = formatted.BuildGeometry(new Point(annotation.Start.X, y));
            dc.DrawGeometry(null, outlinePen, geometry);
            dc.DrawGeometry(fill, null, geometry);
            y += formatted.Height;
        }
    }
}
