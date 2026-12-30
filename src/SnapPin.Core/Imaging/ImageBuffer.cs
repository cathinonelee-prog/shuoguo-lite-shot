namespace SnapPin.Core.Imaging;

/// <summary>
/// A tightly packed, 32-bit BGRA image buffer. Alpha is not interpreted.
/// </summary>
public sealed class ImageBuffer
{
    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public byte[] Pixels { get; }

    public ImageBuffer(int width, int height)
        : this(width, height, new byte[checked(width * height * 4)])
    {
    }

    public ImageBuffer(int width, int height, byte[] pixels)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height));
        }

        ArgumentNullException.ThrowIfNull(pixels);

        long required = (long)width * height * 4;
        if (pixels.LongLength < required)
        {
            throw new ArgumentException($"Pixel buffer is too small: expected at least {required} bytes, got {pixels.LongLength}.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Stride = width * 4;
        Pixels = pixels;
    }

    public static ImageBuffer FromPixels(int width, int height, ReadOnlySpan<byte> source, int sourceStride)
    {
        if (sourceStride < width * 4)
        {
            throw new ArgumentException($"Source stride {sourceStride} is smaller than a row ({width * 4} bytes).", nameof(sourceStride));
        }

        if (source.Length < sourceStride * (long)height)
        {
            throw new ArgumentException("Source pixel buffer is too small.", nameof(source));
        }

        var result = new ImageBuffer(width, height);
        int rowBytes = width * 4;
        for (int y = 0; y < height; y++)
        {
            source.Slice(y * sourceStride, rowBytes).CopyTo(result.Pixels.AsSpan(y * rowBytes, rowBytes));
        }

        return result;
    }

    public ImageBuffer Crop(PixelRect rect)
    {
        if (rect.IsEmpty)
        {
            throw new ArgumentException("Crop rectangle must not be empty.", nameof(rect));
        }

        if (rect.X < 0 || rect.Y < 0 || rect.Right > Width || rect.Bottom > Height)
        {
            throw new ArgumentOutOfRangeException(nameof(rect), "Crop rectangle is outside of the image.");
        }

        var result = new ImageBuffer(rect.Width, rect.Height);
        int rowBytes = rect.Width * 4;
        for (int y = 0; y < rect.Height; y++)
        {
            Buffer.BlockCopy(
                Pixels,
                (rect.Y + y) * Stride + rect.X * 4,
                result.Pixels,
                y * result.Stride,
                rowBytes);
        }

        return result;
    }

    public ImageBuffer Clone()
    {
        var copy = new byte[Height * Stride];
        Buffer.BlockCopy(Pixels, 0, copy, 0, copy.Length);
        return new ImageBuffer(Width, Height, copy);
    }
}
