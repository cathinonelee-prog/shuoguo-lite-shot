using SnapPin.Core.Imaging;

namespace SnapPin.Core.Stitching;

/// <summary>
/// Incrementally stitches fixed-size viewport captures into one long image.
/// Frames are expected to overlap: the top of each new frame must contain the
/// bottom of the already stitched image.
/// </summary>
public sealed class LongScreenshotStitcher
{
    private const int SignatureBuckets = 32;
    private const int SignatureThreshold = 6;

    private readonly StitchOptions _options;
    private byte[] _pixels = [];
    private int _width;
    private int _height;
    private int _frameHeight;
    private int _frameCount;
    private int _minOverlap;

    public LongScreenshotStitcher(StitchOptions? options = null)
    {
        _options = options ?? new StitchOptions();
        if (_options.MinimumOverlap < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MinimumOverlap must not be negative.");
        }

        if (_options.MaxHeight < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxHeight must not be negative.");
        }

        if (_options.PixelTolerance is < 0 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "PixelTolerance must be between 0 and 255.");
        }

        if (_options.MaxMismatchRatio is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxMismatchRatio must be between 0 and 1.");
        }
    }

    public bool IsInitialized => _frameCount > 0;
    public int Width => _width;
    public int Height => _height;
    public int FrameCount => _frameCount;
    public int MinOverlap => _minOverlap;

    public StitchResult TryAppend(ImageBuffer frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Width <= 0 || frame.Height <= 0)
        {
            return StitchResult.Invalid;
        }

        if (_frameCount == 0)
        {
            return Initialize(frame);
        }

        if (frame.Width != _width || frame.Height != _frameHeight)
        {
            return new StitchResult(StitchStatus.InvalidFrame, 0, 0, _height, _frameCount);
        }

        int width = _width;
        int height = _frameHeight;
        int buckets = Math.Min(SignatureBuckets, width);
        var bucketForColumn = GetBucketMap(width, buckets);
        var frameSignatures = new byte[height * buckets];
        var stitchedSignatures = new byte[height * buckets];

        ComputeSignatures(frame.Pixels, 0, height, width, frame.Stride, buckets, bucketForColumn, frameSignatures);
        ComputeSignatures(_pixels, _height - height, height, width, width * 4, buckets, bucketForColumn, stitchedSignatures);

        // Identical frame: the page did not move, or we are at the bottom.
        if (BandMatches(_height - height, 0, height, stitchedSignatures, 0, frameSignatures, 0, frame.Pixels))
        {
            return new StitchResult(StitchStatus.Duplicate, height, 0, _height, _frameCount);
        }

        // Try the largest overlap first, i.e. append as little new content as possible.
        for (int overlap = height - 1; overlap >= _minOverlap; overlap--)
        {
            int stitchedSignatureStart = height - overlap;
            int stitchedRowStart = _height - overlap;

            if (!BandMatches(stitchedRowStart, 0, overlap, stitchedSignatures, stitchedSignatureStart, frameSignatures, 0, frame.Pixels))
            {
                continue;
            }

            if (!HasEnoughEvidence(frameSignatures, 0, overlap, buckets))
            {
                continue;
            }

            int newRows = height - overlap;
            int newHeight = _height + newRows;
            if (_options.MaxHeight > 0 && newHeight > _options.MaxHeight)
            {
                return new StitchResult(StitchStatus.HeightLimitReached, overlap, 0, _height, _frameCount);
            }

            EnsureCapacity(newHeight);
            Buffer.BlockCopy(
                frame.Pixels,
                overlap * frame.Stride,
                _pixels,
                _height * width * 4,
                newRows * width * 4);
            _height = newHeight;
            _frameCount++;

            return new StitchResult(StitchStatus.Added, overlap, newRows, _height, _frameCount);
        }

        return new StitchResult(StitchStatus.NoOverlap, 0, 0, _height, _frameCount);
    }

    public ImageBuffer Snapshot()
    {
        if (!IsInitialized)
        {
            throw new InvalidOperationException("No frames have been appended yet.");
        }

        int bytes = _height * _width * 4;
        var copy = new byte[bytes];
        Buffer.BlockCopy(_pixels, 0, copy, 0, bytes);
        return new ImageBuffer(_width, _height, copy);
    }

    private StitchResult Initialize(ImageBuffer frame)
    {
        int width = frame.Width;
        int height = frame.Height;
        if (_options.MaxHeight > 0 && height > _options.MaxHeight)
        {
            return new StitchResult(StitchStatus.HeightLimitReached, 0, 0, 0, 0);
        }

        _width = width;
        _height = height;
        _frameHeight = height;
        _frameCount = 1;
        _minOverlap = ResolveMinimumOverlap(height);
        _pixels = new byte[height * width * 4];
        for (int y = 0; y < height; y++)
        {
            Buffer.BlockCopy(frame.Pixels, y * frame.Stride, _pixels, y * width * 4, width * 4);
        }

        return new StitchResult(StitchStatus.Started, 0, height, height, 1);
    }

    private int ResolveMinimumOverlap(int frameHeight)
    {
        // Accept smaller overlaps than before (about 5%, at least 12 px), so a
        // fast manual scroll or a large wheel step has more chances to stitch.
        int auto = Math.Clamp(frameHeight / 20, 12, 80);
        int minimum = _options.MinimumOverlap > 0 ? _options.MinimumOverlap : auto;
        // There must always be room for at least one row of new content.
        return Math.Clamp(minimum, 1, Math.Max(1, frameHeight - 1));
    }

    private bool BandMatches(
        int stitchedRowStart,
        int frameRowStart,
        int rows,
        byte[] stitchedSignatures,
        int stitchedSignatureStart,
        byte[] frameSignatures,
        int frameSignatureStart,
        ReadOnlySpan<byte> framePixels)
    {
        int width = _width;
        int buckets = Math.Min(SignatureBuckets, width);
        int allowedBadRows = Math.Max(1, rows / 50);
        int badRows = 0;

        for (int row = 0; row < rows; row++)
        {
            int stitchedOffset = (stitchedSignatureStart + row) * buckets;
            int frameOffset = (frameSignatureStart + row) * buckets;
            int difference = 0;
            for (int bucket = 0; bucket < buckets; bucket++)
            {
                difference += Math.Abs(stitchedSignatures[stitchedOffset + bucket] - frameSignatures[frameOffset + bucket]);
            }

            if (difference > SignatureThreshold * buckets)
            {
                badRows++;
                if (badRows > allowedBadRows)
                {
                    return false;
                }
            }
        }

        long pixelCount = (long)rows * width;
        long allowedMismatches = Math.Max(12L, (long)(pixelCount * _options.MaxMismatchRatio));
        long mismatches = 0;
        int tolerance = _options.PixelTolerance;
        int frameStride = width * 4;

        for (int row = 0; row < rows; row++)
        {
            int stitchedOffset = (stitchedRowStart + row) * width * 4;
            int frameOffset = (frameRowStart + row) * frameStride;

            for (int x = 0; x < width; x++)
            {
                int pixelOffset = x * 4;
                byte b1 = _pixels[stitchedOffset + pixelOffset];
                byte g1 = _pixels[stitchedOffset + pixelOffset + 1];
                byte r1 = _pixels[stitchedOffset + pixelOffset + 2];
                byte b2 = framePixels[frameOffset + pixelOffset];
                byte g2 = framePixels[frameOffset + pixelOffset + 1];
                byte r2 = framePixels[frameOffset + pixelOffset + 2];

                if (Math.Abs(b1 - b2) > tolerance ||
                    Math.Abs(g1 - g2) > tolerance ||
                    Math.Abs(r1 - r2) > tolerance)
                {
                    mismatches++;
                    if (mismatches > allowedMismatches)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private static bool HasEnoughEvidence(byte[] signatures, int rowStart, int rows, int buckets)
    {
        int informativeRows = 0;
        for (int row = 0; row < rows; row++)
        {
            int offset = (rowStart + row) * buckets;
            int minimum = 255;
            int maximum = 0;
            for (int bucket = 0; bucket < buckets; bucket++)
            {
                int value = signatures[offset + bucket];
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
            }

            if (maximum - minimum >= 16)
            {
                informativeRows++;
                if (informativeRows >= Math.Min(3, rows))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void EnsureCapacity(int requestedHeight)
    {
        long required = (long)requestedHeight * _width * 4;
        if (_pixels.LongLength >= required)
        {
            return;
        }

        long newLength = Math.Max(required, _pixels.LongLength * 2L);
        if (newLength > int.MaxValue)
        {
            throw new OutOfMemoryException("The stitched image is too large.");
        }

        Array.Resize(ref _pixels, (int)newLength);
    }

    private static int[] GetBucketMap(int width, int buckets)
    {
        var map = new int[width];
        for (int x = 0; x < width; x++)
        {
            map[x] = (int)((long)x * buckets / width);
        }

        return map;
    }

    private static void ComputeSignatures(
        byte[] pixels,
        int startRow,
        int rows,
        int width,
        int stride,
        int buckets,
        int[] bucketForColumn,
        byte[] destination)
    {
        var sums = new int[buckets];
        var counts = new int[buckets];
        for (int x = 0; x < width; x++)
        {
            counts[bucketForColumn[x]]++;
        }

        for (int row = 0; row < rows; row++)
        {
            Array.Clear(sums);
            int rowOffset = (startRow + row) * stride;
            for (int x = 0; x < width; x++)
            {
                int offset = rowOffset + x * 4;
                int b = pixels[offset];
                int g = pixels[offset + 1];
                int r = pixels[offset + 2];
                int luminance = (r * 29 + g * 57 + b * 11) >> 7;
                sums[bucketForColumn[x]] += luminance;
            }

            int destinationOffset = row * buckets;
            for (int bucket = 0; bucket < buckets; bucket++)
            {
                destination[destinationOffset + bucket] = (byte)(sums[bucket] / Math.Max(1, counts[bucket]));
            }
        }
    }
}
