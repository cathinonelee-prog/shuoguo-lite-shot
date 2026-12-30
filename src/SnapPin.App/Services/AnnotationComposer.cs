using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapPin.App.Models;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Services;

public static class AnnotationComposer
{
    public static ImageBuffer Compose(
        ImageBuffer source,
        IReadOnlyList<Annotation> annotations,
        PixelRect? crop = null)
    {
        var region = crop ?? new PixelRect(0, 0, source.Width, source.Height);
        if (region.IsEmpty)
        {
            throw new ArgumentException("The output crop must not be empty.", nameof(crop));
        }

        if (region.X < 0 || region.Y < 0 || region.Right > source.Width || region.Bottom > source.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(crop), "The output crop is outside of the image.");
        }

        if (annotations.Count == 0)
        {
            return source.Crop(region);
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            if (crop is not null)
            {
                dc.PushTransform(new TranslateTransform(-region.X, -region.Y));
            }

            dc.DrawImage(
                ScreenCaptureService.ToBitmapSource(source),
                new Rect(0, 0, source.Width, source.Height));

            var mosaicCache = new Dictionary<Annotation, BitmapSource>();
            foreach (var annotation in annotations)
            {
                AnnotationRenderer.Draw(dc, annotation, source, mosaicCache);
            }

            if (crop is not null)
            {
                dc.Pop();
            }
        }

        var result = new RenderTargetBitmap(region.Width, region.Height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        var bytes = new byte[region.Width * region.Height * 4];
        result.CopyPixels(bytes, region.Width * 4, 0);
        for (int i = 3; i < bytes.Length; i += 4)
        {
            bytes[i] = 255;
        }

        return new ImageBuffer(region.Width, region.Height, bytes);
    }
}
