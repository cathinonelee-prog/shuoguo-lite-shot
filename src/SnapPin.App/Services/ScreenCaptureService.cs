using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapPin.Core.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace SnapPin.App.Services;

public static class ScreenCaptureService
{
    public static ImageBuffer Capture(PixelRect rect)
    {
        if (rect.IsEmpty)
        {
            throw new ArgumentException("The capture rectangle must not be empty.", nameof(rect));
        }

        using var bitmap = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(
                rect.X,
                rect.Y,
                0,
                0,
                new Size(rect.Width, rect.Height),
                CopyPixelOperation.SourceCopy);
        }

        var data = bitmap.LockBits(
            new Rectangle(0, 0, rect.Width, rect.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            var image = new ImageBuffer(rect.Width, rect.Height);
            int rowBytes = rect.Width * 4;
            for (int y = 0; y < rect.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), image.Pixels, y * rowBytes, rowBytes);
            }

            ForceOpaque(image);
            return image;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    public static void ForceOpaque(ImageBuffer image)
    {
        for (int i = 3; i < image.Pixels.Length; i += 4)
        {
            image.Pixels[i] = 255;
        }
    }

    public static BitmapSource ToBitmapSource(ImageBuffer image)
    {
        var source = BitmapSource.Create(
            image.Width,
            image.Height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            image.Pixels,
            image.Stride);
        source.Freeze();
        return source;
    }
}
