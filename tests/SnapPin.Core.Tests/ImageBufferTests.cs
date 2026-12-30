using SnapPin.Core.Imaging;

namespace SnapPin.Core.Tests;

public sealed class ImageBufferTests
{
    [Fact]
    public void Crop_CopiesTheRequestedRegion()
    {
        var source = new ImageBuffer(4, 3);
        for (int i = 0; i < source.Pixels.Length; i++)
        {
            source.Pixels[i] = (byte)(i % 251);
        }

        var crop = source.Crop(new PixelRect(1, 1, 2, 2));

        Assert.Equal(2, crop.Width);
        Assert.Equal(2, crop.Height);
        Assert.Equal(8, crop.Stride);
        int sourceRow = 1 * source.Stride + 1 * 4;
        Assert.Equal(source.Pixels.AsSpan(sourceRow, 8).ToArray(), crop.Pixels.AsSpan(0, 8).ToArray());
        Assert.Equal(source.Pixels.AsSpan(sourceRow + source.Stride, 8).ToArray(), crop.Pixels.AsSpan(8, 8).ToArray());
    }

    [Fact]
    public void Crop_RejectsOutOfBoundsRectangles()
    {
        var source = new ImageBuffer(4, 3);
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Crop(new PixelRect(3, 0, 2, 1)));
        Assert.Throws<ArgumentException>(() => source.Crop(new PixelRect(0, 0, 0, 1)));
    }

    [Fact]
    public void FromPixels_StripsRowPadding()
    {
        var width = 2;
        var height = 2;
        var stride = 12; // 2 pixels (8 bytes) + 4 bytes padding
        var source = new byte[stride * height];
        for (int i = 0; i < source.Length; i++)
        {
            source[i] = (byte)i;
        }

        var image = ImageBuffer.FromPixels(width, height, source, stride);

        Assert.Equal(8, image.Stride);
        Assert.Equal(new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 12, 13, 14, 15, 16, 17, 18, 19 }, image.Pixels);
    }
}
