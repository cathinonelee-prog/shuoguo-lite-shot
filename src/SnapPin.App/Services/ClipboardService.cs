using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Services;

public static class ClipboardService
{
    public static bool TryGetImage(out ImageBuffer? image, out string? error)
    {
        image = null;
        error = null;
        Exception? lastError = null;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                var source = Clipboard.GetImage();
                if (source is null)
                {
                    error = "剪贴板里没有图片。";
                    return false;
                }

                BitmapSource bgraSource = source.Format == PixelFormats.Bgra32
                    ? source
                    : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                int width = bgraSource.PixelWidth;
                int height = bgraSource.PixelHeight;
                if (width <= 0 || height <= 0)
                {
                    error = "剪贴板图片尺寸无效。";
                    return false;
                }

                int stride = width * 4;
                var pixels = new byte[checked(stride * height)];
                bgraSource.CopyPixels(pixels, stride, 0);
                image = new ImageBuffer(width, height, pixels);
                return true;
            }
            catch (ExternalException ex)
            {
                lastError = ex;
                Thread.Sleep(60 + attempt * 30);
            }
            catch (Exception ex)
            {
                error = "读取剪贴板图片失败：" + ex.Message;
                Log.Error("Failed to read an image from the clipboard.", ex);
                return false;
            }
        }

        error = "读取剪贴板图片失败，剪贴板可能正被其他程序占用。";
        Log.Error("Clipboard was busy while reading an image.", lastError);
        return false;
    }

    public static bool TryCopyImage(ImageBuffer image, out string? error)
    {
        error = null;
        try
        {
            var bitmap = ScreenCaptureService.ToBitmapSource(image);
            var png = ImageIo.EncodePng(image);

            Exception? lastError = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    // A MemoryStream (rather than byte[]) is the format WPF
                    // exposes to native clipboard consumers as the raw PNG
                    // payload. A byte[] would be BinaryFormatter-serialized.
                    var data = new DataObject();
                    data.SetImage(bitmap);
                    data.SetData("PNG", new MemoryStream(png, writable: false), autoConvert: false);
                    Clipboard.SetDataObject(data, copy: true);
                    return true;
                }
                catch (ExternalException ex)
                {
                    lastError = ex;
                    Thread.Sleep(60 + attempt * 30);
                }
            }

            error = "复制到剪贴板失败，剪贴板可能正被其他程序占用，请稍后重试。";
            Log.Error("Clipboard was busy while copying the image.", lastError);
            return false;
        }
        catch (Exception ex)
        {
            error = "复制到剪贴板失败：" + ex.Message;
            Log.Error("Failed to copy image to clipboard.", ex);
            return false;
        }
    }
}
