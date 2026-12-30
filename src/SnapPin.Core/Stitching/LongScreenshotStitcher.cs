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
    private int _sourceFrameHeight;
    private int _cropTop;
    private int _cropBottom;
    private byte[]? _headerPixels;
    private byte[]? _footerPixels;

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

        if (_options.RelaxedMaxMismatchRatio is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "RelaxedMaxMismatchRatio must be between 0 and 1.");
        }

        if (_options.RelaxedMaxBadRowRatio is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "RelaxedMaxBadRowRatio must be between 0 and 1.");
        }
    }

    public bool IsInitialized => _frameCount > 0;
    public int Width => _width;
    /// <summary>
    /// Height of the composed result, including a detected fixed header and
    /// footer (which are stored once, not once per frame).
    /// </summary>
    public int Height => _cropTop + _height + _cropBottom;
    public int FrameCount => _frameCount;
    public int MinOverlap => _minOverlap;
    public int FixedTopRows => _cropTop;
    public int FixedBottomRows => _cropBottom;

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

        if (frame.Width != _width || frame.Height != _sourceFrameHeight)
        {
            return new StitchResult(StitchStatus.InvalidFrame, 0, 0, Height, _frameCount);
        }

        if (_cropTop > 0 || _cropBottom > 0)
        {
            return TryAppendContent(
                CropRows(frame, _cropTop, _sourceFrameHeight - _cropTop - _cropBottom));
        }

        // First try strict matching. Do not jump to the relaxed/hover-tolerant
        // pass yet, otherwise a browser toolbar can look like a small
        // "mismatch block" and produce a deceptively valid small scroll.
        var strict = TryAppendContent(frame, allowRelaxed: false);
        if (strict.Status != StitchStatus.NoOverlap)
        {
            return strict;
        }

        if (_frameCount == 1)
        {
            // A browser window includes stationary chrome, or a page has a
            // sticky header/footer. Those rows never move between frames, so
            // the normal "bottom of previous frame = top of new frame" search
            // cannot match. Recover once, using the first two frames to
            // identify rows that stay fixed while the middle scrolls.
            var recovered = TryRecoverWithFixedBands(frame);
            if (recovered is { } recovery)
            {
                return recovery;
            }
        }

        return TryAppendContent(frame);
    }

    private StitchResult TryAppendContent(ImageBuffer frame, bool allowRelaxed = true)
    {
        int width = _width;
        int height = _frameHeight;
        if (frame.Width != width || frame.Height != height)
        {
            return new StitchResult(StitchStatus.InvalidFrame, 0, 0, Height, _frameCount);
        }

        int buckets = Math.Min(SignatureBuckets, width);
        var bucketForColumn = GetBucketMap(width, buckets);
        var frameSignatures = new byte[height * buckets];
        var stitchedSignatures = new byte[height * buckets];

        ComputeSignatures(frame.Pixels, 0, height, width, frame.Stride, buckets, bucketForColumn, frameSignatures);
        ComputeSignatures(_pixels, _height - height, height, width, width * 4, buckets, bucketForColumn, stitchedSignatures);

        // Identical frame: the page did not move, or we are at the bottom.
        if (BandMatches(
                _height - height,
                0,
                height,
                stitchedSignatures,
                0,
                frameSignatures,
                0,
                frame.Pixels,
                Math.Max(1, height / 50),
                _options.MaxMismatchRatio,
                requireLocalizedMismatch: false))
        {
            return new StitchResult(StitchStatus.Duplicate, height, 0, Height, _frameCount);
        }

        // Strict pass: preserve the original high precision.
        if (TryFindOverlap(frame, frameSignatures, stitchedSignatures, buckets, relaxed: false, out int overlap))
        {
            return AppendContentFrame(frame, overlap);
        }

        if (!allowRelaxed)
        {
            return new StitchResult(StitchStatus.NoOverlap, 0, 0, Height, _frameCount);
        }

        // The viewport can change without the page scrolling (hover highlight,
        // tooltip, caret, selection tint). Treat a relaxed full-height match
        // as a duplicate instead of a failed stitch.
        int relaxedBadRows = Math.Max(1, (int)Math.Ceiling(height * _options.RelaxedMaxBadRowRatio));
        if (BandMatches(
                _height - height,
                0,
                height,
                stitchedSignatures,
                0,
                frameSignatures,
                0,
                frame.Pixels,
                relaxedBadRows,
                _options.RelaxedMaxMismatchRatio,
                requireLocalizedMismatch: true))
        {
            return new StitchResult(StitchStatus.Duplicate, height, 0, Height, _frameCount);
        }

        // Relaxed pass: tolerate a localized hover/tooltip patch in the
        // overlap. It is only used when the strict pass found nothing.
        if (TryFindOverlap(frame, frameSignatures, stitchedSignatures, buckets, relaxed: true, out overlap))
        {
            return AppendContentFrame(frame, overlap);
        }

        return new StitchResult(StitchStatus.NoOverlap, 0, 0, Height, _frameCount);
    }

    private bool TryFindOverlap(
        ImageBuffer frame,
        byte[] frameSignatures,
        byte[] stitchedSignatures,
        int buckets,
        bool relaxed,
        out int overlap)
    {
        int height = _frameHeight;
        for (int candidate = height - 1; candidate >= _minOverlap; candidate--)
        {
            int stitchedSignatureStart = height - candidate;
            int stitchedRowStart = _height - candidate;
            int allowedBadRows = relaxed
                ? Math.Max(1, (int)Math.Ceiling(candidate * _options.RelaxedMaxBadRowRatio))
                : Math.Max(1, candidate / 50);
            double maxMismatch = relaxed ? _options.RelaxedMaxMismatchRatio : _options.MaxMismatchRatio;

            if (!BandMatches(
                    stitchedRowStart,
                    0,
                    candidate,
                    stitchedSignatures,
                    stitchedSignatureStart,
                    frameSignatures,
                    0,
                    frame.Pixels,
                    allowedBadRows,
                    maxMismatch,
                    requireLocalizedMismatch: relaxed))
            {
                continue;
            }

            int minimumEvidenceRows = relaxed
                ? Math.Max(6, (int)Math.Ceiling(candidate * 0.20))
                : Math.Min(3, candidate);
            if (!HasEnoughEvidence(frameSignatures, 0, candidate, buckets, minimumEvidenceRows))
            {
                continue;
            }

            overlap = candidate;
            return true;
        }

        overlap = 0;
        return false;
    }

    private StitchResult AppendContentFrame(ImageBuffer frame, int overlap)
    {
        int newRows = _frameHeight - overlap;
        int newContentHeight = _height + newRows;
        int newTotalHeight = _cropTop + newContentHeight + _cropBottom;
        if (_options.MaxHeight > 0 && newTotalHeight > _options.MaxHeight)
        {
            return new StitchResult(StitchStatus.HeightLimitReached, overlap, 0, Height, _frameCount);
        }

        EnsureCapacity(newContentHeight);
        Buffer.BlockCopy(
            frame.Pixels,
            overlap * frame.Stride,
            _pixels,
            _height * _width * 4,
            newRows * _width * 4);
        _height = newContentHeight;
        _frameCount++;
        return new StitchResult(StitchStatus.Added, overlap, newRows, Height, _frameCount);
    }

    public ImageBuffer Snapshot()
    {
        if (!IsInitialized)
        {
            throw new InvalidOperationException("No frames have been appended yet.");
        }

        var snapshot = new ImageBuffer(_width, Height);
        int offset = 0;
        if (_cropTop > 0 && _headerPixels is not null)
        {
            Buffer.BlockCopy(_headerPixels, 0, snapshot.Pixels, 0, _headerPixels.Length);
            offset += _headerPixels.Length;
        }

        int contentBytes = _height * _width * 4;
        Buffer.BlockCopy(_pixels, 0, snapshot.Pixels, offset, contentBytes);
        offset += contentBytes;
        if (_cropBottom > 0 && _footerPixels is not null)
        {
            Buffer.BlockCopy(_footerPixels, 0, snapshot.Pixels, offset, _footerPixels.Length);
        }

        return snapshot;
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
        _sourceFrameHeight = height;
        _frameHeight = height;
        _frameCount = 1;
        _cropTop = 0;
        _cropBottom = 0;
        _headerPixels = null;
        _footerPixels = null;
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

    /// <summary>
    /// Tries to recover when the first two frames show a stationary top
    /// and/or bottom band (browser chrome, sticky header/footer) while the
    /// middle scrolls. The band rows are stored once and only the scrollable
    /// middle enters the normal overlap search.
    /// </summary>
    private StitchResult? TryRecoverWithFixedBands(ImageBuffer frame)
    {
        int originalHeight = _sourceFrameHeight;
        if (_frameCount != 1 || _cropTop != 0 || _cropBottom != 0 || _height != originalHeight)
        {
            return null;
        }

        var baseline = new ImageBuffer(_width, originalHeight);
        Buffer.BlockCopy(_pixels, 0, baseline.Pixels, 0, baseline.Pixels.Length);
        int top = FindStaticBand(baseline, frame, fromTop: true);
        int bottom = FindStaticBand(baseline, frame, fromTop: false);
        if (top == 0 && bottom == 0)
        {
            return null;
        }

        var topCandidates = new List<int> { 0 };
        topCandidates.AddRange(BuildBandCandidates(baseline, top, fromTop: true));
        var bottomCandidates = new List<int> { 0 };
        bottomCandidates.AddRange(BuildBandCandidates(baseline, bottom, fromTop: false));
        int minimumContentHeight = Math.Max(32, originalHeight / 3);
        LongScreenshotStitcher? bestTemporary = null;
        StitchResult bestAppended = default;
        int bestTop = 0;
        int bestBottom = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            int bestOverlap = -1;
            bestTemporary = null;
            foreach (int candidateTop in topCandidates)
            {
                foreach (int candidateBottom in bottomCandidates)
                {
                    if (candidateTop == 0 && candidateBottom == 0)
                    {
                        continue;
                    }

                    int contentHeight = originalHeight - candidateTop - candidateBottom;
                    if (contentHeight < minimumContentHeight)
                    {
                        continue;
                    }

                    // First accept only strict candidates. Relaxed matching
                    // can mistake a stationary footer for a localized hover
                    // change when it is left inside the content region.
                    var baselineContent = CropRows(baseline, candidateTop, contentHeight);
                    var frameContent = CropRows(frame, candidateTop, contentHeight);
                    var temporary = new LongScreenshotStitcher(_options);
                    temporary.Initialize(baselineContent);
                    var appended = temporary.TryAppendContent(frameContent, allowRelaxed: pass == 1);
                    if (appended.Status != StitchStatus.Added || appended.Overlap <= bestOverlap)
                    {
                        continue;
                    }

                    int totalHeight = candidateTop + temporary._height + candidateBottom;
                    if (_options.MaxHeight > 0 && totalHeight > _options.MaxHeight)
                    {
                        continue;
                    }

                    // The true scrollable region is the largest one that still
                    // yields a valid overlap. A larger--but over-cropped--band
                    // can also match; picking the candidate with the largest
                    // overlap avoids swallowing rows that merely happen to look
                    // stationary between two frames.
                    bestTemporary = temporary;
                    bestAppended = appended;
                    bestTop = candidateTop;
                    bestBottom = candidateBottom;
                    bestOverlap = appended.Overlap;
                }
            }

            if (bestTemporary is not null)
            {
                break;
            }
        }

        if (bestTemporary is null)
        {
            return null;
        }

        _pixels = bestTemporary._pixels;
        _height = bestTemporary._height;
        _frameHeight = bestTemporary._frameHeight;
        _frameCount = bestTemporary._frameCount;
        _minOverlap = bestTemporary._minOverlap;
        _sourceFrameHeight = originalHeight;
        _cropTop = bestTop;
        _cropBottom = bestBottom;
        _headerPixels = bestTop > 0
            ? CopyRows(baseline, 0, bestTop)
            : null;
        _footerPixels = bestBottom > 0
            ? CopyRows(baseline, originalHeight - bestBottom, bestBottom)
            : null;

        return bestAppended with
        {
            TotalHeight = Height,
        };
    }

    private List<int> BuildBandCandidates(ImageBuffer baseline, int maxRows, bool fromTop)
    {
        var candidates = new List<int>();
        if (maxRows <= 0)
        {
            return candidates;
        }

        candidates.Add(maxRows);
        int start = fromTop ? 0 : _sourceFrameHeight - maxRows;
        int buckets = Math.Min(SignatureBuckets, _width);
        var signatures = new byte[maxRows * buckets];
        ComputeSignatures(
            baseline.Pixels,
            start,
            maxRows,
            _width,
            baseline.Stride,
            buckets,
            GetBucketMap(_width, buckets),
            signatures);

        // Strip only the leading/trailing rows inside the band that carry no
        // visual information. A blank margin above a footer (or below a
        // header) is indistinguishable from blank page content by the static
        // comparison alone; the candidate with the largest valid overlap wins.
        int trim;
        if (fromTop)
        {
            int lastInformative = -1;
            for (int row = 0; row < maxRows; row++)
            {
                if (IsInformativeRow(signatures, row, buckets))
                {
                    lastInformative = row;
                }
            }

            trim = lastInformative + 1;
        }
        else
        {
            int firstInformative = -1;
            for (int row = 0; row < maxRows; row++)
            {
                if (IsInformativeRow(signatures, row, buckets))
                {
                    firstInformative = row;
                    break;
                }
            }

            trim = firstInformative < 0 ? 0 : maxRows - firstInformative;
        }

        if (trim >= 8 && trim < maxRows)
        {
            candidates.Add(trim);
        }

        return candidates.Distinct().ToList();
    }

    private static bool IsInformativeRow(byte[] signatures, int row, int buckets)
    {
        int minimum = 255;
        int maximum = 0;
        int offset = row * buckets;
        for (int bucket = 0; bucket < buckets; bucket++)
        {
            int value = signatures[offset + bucket];
            minimum = Math.Min(minimum, value);
            maximum = Math.Max(maximum, value);
        }

        return maximum - minimum >= 16;
    }

    private int FindStaticBand(ImageBuffer baseline, ImageBuffer current, bool fromTop)
    {
        int height = _sourceFrameHeight;
        int run = 0;
        for (int i = 0; i < height; i++)
        {
            int y = fromTop ? i : height - 1 - i;
            if (!RowLooksStatic(baseline, current, y))
            {
                break;
            }

            run++;
        }

        if (run < 8)
        {
            return 0;
        }

        int start = fromTop ? 0 : height - run;
        return BandHasEvidence(baseline, start, run) ? run : 0;
    }

    private bool RowLooksStatic(ImageBuffer baseline, ImageBuffer current, int y)
    {
        int width = _width;
        int allowedMismatches = Math.Max(2, width / 100);
        int mismatches = 0;
        int baselineOffset = y * baseline.Stride;
        int currentOffset = y * current.Stride;
        int tolerance = _options.PixelTolerance;
        for (int x = 0; x < width; x++)
        {
            int a = baselineOffset + x * 4;
            int b = currentOffset + x * 4;
            if (Math.Abs(baseline.Pixels[a] - current.Pixels[b]) > tolerance ||
                Math.Abs(baseline.Pixels[a + 1] - current.Pixels[b + 1]) > tolerance ||
                Math.Abs(baseline.Pixels[a + 2] - current.Pixels[b + 2]) > tolerance)
            {
                mismatches++;
                if (mismatches > allowedMismatches)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool BandHasEvidence(ImageBuffer image, int startRow, int rows)
    {
        int buckets = Math.Min(SignatureBuckets, _width);
        var signatures = new byte[rows * buckets];
        ComputeSignatures(
            image.Pixels,
            startRow,
            rows,
            _width,
            image.Stride,
            buckets,
            GetBucketMap(_width, buckets),
            signatures);
        return HasEnoughEvidence(signatures, 0, rows, buckets);
    }

    private static ImageBuffer CropRows(ImageBuffer source, int startRow, int rows)
    {
        var cropped = new ImageBuffer(source.Width, rows);
        for (int y = 0; y < rows; y++)
        {
            Buffer.BlockCopy(
                source.Pixels,
                (startRow + y) * source.Stride,
                cropped.Pixels,
                y * cropped.Stride,
                source.Width * 4);
        }

        return cropped;
    }

    private static byte[] CopyRows(ImageBuffer source, int startRow, int rows)
    {
        var copy = new byte[rows * source.Width * 4];
        for (int y = 0; y < rows; y++)
        {
            Buffer.BlockCopy(
                source.Pixels,
                (startRow + y) * source.Stride,
                copy,
                y * source.Width * 4,
                source.Width * 4);
        }

        return copy;
    }

    private bool BandMatches(
        int stitchedRowStart,
        int frameRowStart,
        int rows,
        byte[] stitchedSignatures,
        int stitchedSignatureStart,
        byte[] frameSignatures,
        int frameSignatureStart,
        ReadOnlySpan<byte> framePixels,
        int allowedBadRows,
        double maxMismatchRatio,
        bool requireLocalizedMismatch)
    {
        int width = _width;
        int buckets = Math.Min(SignatureBuckets, width);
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
        long allowedMismatches = Math.Max(12L, (long)(pixelCount * maxMismatchRatio));
        long mismatches = 0;
        int tolerance = _options.PixelTolerance;
        int frameStride = width * 4;
        int changedRowThreshold = Math.Max(2, width / 200);
        List<int>? changedRows = requireLocalizedMismatch ? new List<int>() : null;

        for (int row = 0; row < rows; row++)
        {
            int stitchedOffset = (stitchedRowStart + row) * width * 4;
            int frameOffset = (frameRowStart + row) * frameStride;
            int rowMismatches = 0;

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
                    rowMismatches++;
                    if (mismatches > allowedMismatches)
                    {
                        return false;
                    }
                }
            }

            if (changedRows is not null && rowMismatches > changedRowThreshold)
            {
                changedRows.Add(row);
            }
        }

        // A real scroll shift makes mismatches appear in many separated rows
        // (for example sparse text on an otherwise white page). A hover or
        // tooltip creates one or two localized blocks. Only the latter is
        // allowed to use the relaxed thresholds.
        if (changedRows is not null && !HasLocalizedMismatchRuns(changedRows))
        {
            return false;
        }

        return true;
    }

    private static bool HasLocalizedMismatchRuns(List<int> rows)
    {
        if (rows.Count == 0)
        {
            return true;
        }

        int runs = 1;
        for (int i = 1; i < rows.Count; i++)
        {
            if (rows[i] - rows[i - 1] > 4)
            {
                runs++;
                if (runs > 4)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool HasEnoughEvidence(byte[] signatures, int rowStart, int rows, int buckets) =>
        HasEnoughEvidence(signatures, rowStart, rows, buckets, Math.Min(3, rows));

    private static bool HasEnoughEvidence(
        byte[] signatures,
        int rowStart,
        int rows,
        int buckets,
        int minimumInformativeRows)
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
                if (informativeRows >= minimumInformativeRows)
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
