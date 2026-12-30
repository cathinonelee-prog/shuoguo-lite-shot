using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Services;

public static class ImageIo
{
    public static string DefaultDirectory
    {
        get
        {
            var overrideDirectory = Environment.GetEnvironmentVariable("SNAPPIN_SAVE_DIR");
            if (!string.IsNullOrWhiteSpace(overrideDirectory))
            {
                return Path.GetFullPath(overrideDirectory);
            }

            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Brand.DisplayName);
        }
    }

    public static string BuildDefaultFileName(string prefix, DateTime timestamp) =>
        $"{prefix}_{timestamp:yyyyMMdd_HHmmss}.png";

    public static void SavePng(ImageBuffer image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(ScreenCaptureService.ToBitmapSource(image)));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    public static byte[] EncodePng(ImageBuffer image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(ScreenCaptureService.ToBitmapSource(image)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public static bool TrySaveWithDialog(
        System.Windows.Window? owner,
        ImageBuffer image,
        string prefix,
        out string? savedPath,
        out string? error)
    {
        savedPath = null;
        error = null;
        try
        {
            var directory = DefaultDirectory;
            Directory.CreateDirectory(directory);
            var dialog = new SaveFileDialog
            {
                Title = "保存截图",
                Filter = "PNG 图片 (*.png)|*.png",
                DefaultExt = ".png",
                AddExtension = true,
                FileName = BuildDefaultFileName(prefix, DateTime.Now),
                InitialDirectory = directory,
            };

            var result = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
            if (result != true)
            {
                return false;
            }

            SavePng(image, dialog.FileName);
            savedPath = dialog.FileName;
            return true;
        }
        catch (Exception ex)
        {
            error = "保存图片失败：" + ex.Message;
            Log.Error("Failed to save PNG.", ex);
            return false;
        }
    }
}
