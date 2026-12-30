using System.Windows;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Services;

public static class MosaicRenderer
{
    public static PixelRect ToPixelRect(Rect rect, int width, int height)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return default;
        }

        int left = Math.Clamp((int)Math.Round(rect.Left), 0, width);
        int top = Math.Clamp((int)Math.Round(rect.Top), 0, height);
        int right = Math.Clamp((int)Math.Round(rect.Right), 0, width);
        int bottom = Math.Clamp((int)Math.Round(rect.Bottom), 0, height);
        return PixelRect.FromEdges(left, top, right, bottom);
    }

    public static ImageBuffer PixelateRegion(ImageBuffer source, PixelRect region, int blockSize)
    {
        if (region.IsEmpty)
        {
            throw new ArgumentException("The mosaic region must not be empty.", nameof(region));
        }

        var result = source.Crop(region);
        int block = Math.Max(2, blockSize);

        for (int y = 0; y < result.Height; y += block)
        {
            int blockHeight = Math.Min(block, result.Height - y);
            for (int x = 0; x < result.Width; x += block)
            {
                int blockWidth = Math.Min(block, result.Width - x);
                long sumB = 0;
                long sumG = 0;
                long sumR = 0;
                int count = 0;

                for (int yy = y; yy < y + blockHeight; yy++)
                {
                    int rowOffset = yy * result.Stride;
                    for (int xx = x; xx < x + blockWidth; xx++)
                    {
                        int offset = rowOffset + xx * 4;
                        sumB += result.Pixels[offset];
                        sumG += result.Pixels[offset + 1];
                        sumR += result.Pixels[offset + 2];
                        count++;
                    }
                }

                byte averageB = (byte)(sumB / count);
                byte averageG = (byte)(sumG / count);
                byte averageR = (byte)(sumR / count);

                for (int yy = y; yy < y + blockHeight; yy++)
                {
                    int rowOffset = yy * result.Stride;
                    for (int xx = x; xx < x + blockWidth; xx++)
                    {
                        int offset = rowOffset + xx * 4;
                        result.Pixels[offset] = averageB;
                        result.Pixels[offset + 1] = averageG;
                        result.Pixels[offset + 2] = averageR;
                        result.Pixels[offset + 3] = 255;
                    }
                }
            }
        }

        return result;
    }
}
