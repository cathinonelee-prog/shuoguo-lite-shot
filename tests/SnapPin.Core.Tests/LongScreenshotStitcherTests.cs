using SnapPin.Core.Imaging;
using SnapPin.Core.Stitching;

namespace SnapPin.Core.Tests;

public sealed class LongScreenshotStitcherTests
{
    private const int Width = 240;
    private const int FrameHeight = 120;

    [Fact]
    public void Append_StitchesScrollStepsIntoTheOriginalPage()
    {
        var page = CreateNoisyPage(Width, 560, seed: 42);
        var stitcher = new LongScreenshotStitcher();
        var first = stitcher.TryAppend(FrameAt(page, 0));

        Assert.Equal(StitchStatus.Started, first.Status);
        Assert.Equal(FrameHeight, first.TotalHeight);
        Assert.Equal(1, first.FrameCount);

        var results = new List<StitchResult>();
        foreach (var offset in new[] { 70, 140, 210, 280, 350, 420 })
        {
            var result = stitcher.TryAppend(FrameAt(page, offset));
            results.Add(result);
            Assert.Equal(StitchStatus.Added, result.Status);
            Assert.Equal(offset + FrameHeight, result.TotalHeight);
        }

        Assert.All(results, result => Assert.Equal(50, result.Overlap));
        Assert.All(results, result => Assert.Equal(70, result.NewRows));
        Assert.Equal(540, stitcher.Height);
        Assert.Equal(7, stitcher.FrameCount);

        var expected = page.Crop(new PixelRect(0, 0, Width, 540));
        Assert.Equal(expected.Pixels, stitcher.Snapshot().Pixels);
    }

    [Fact]
    public void Append_IdenticalFrameIsReportedAsDuplicate()
    {
        var page = CreateNoisyPage(Width, 400, seed: 7);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(FrameAt(page, 0));
        stitcher.TryAppend(FrameAt(page, 60));

        var duplicate = stitcher.TryAppend(FrameAt(page, 60));
        var duplicateAgain = stitcher.TryAppend(FrameAt(page, 60));

        Assert.Equal(StitchStatus.Duplicate, duplicate.Status);
        Assert.Equal(StitchStatus.Duplicate, duplicateAgain.Status);
        Assert.Equal(180, stitcher.Height);
        Assert.Equal(2, stitcher.FrameCount);
        Assert.Equal(0, duplicate.NewRows);
    }

    [Fact]
    public void Append_TooLargeScrollIsReportedWithoutChangingState()
    {
        var page = CreateNoisyPage(Width, 500, seed: 3);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(FrameAt(page, 0));

        // The automatic minimum overlap for a 120 px viewport is 12 px, so a
        // 115 px jump leaves only 5 px of overlap and must be rejected.
        var result = stitcher.TryAppend(FrameAt(page, 115));

        Assert.Equal(StitchStatus.NoOverlap, result.Status);
        Assert.Equal(120, stitcher.Height);
        Assert.Equal(1, stitcher.FrameCount);
    }

    [Fact]
    public void Append_RejectsOverlapThatConsistsOnlyOfBlankRows()
    {
        var first = new ImageBuffer(Width, 100);
        var second = new ImageBuffer(Width, 100);
        FillWithNoise(first, 0, 60, seed: 11);
        Fill(first, 60, 100, 255, 255, 255);
        Fill(second, 0, 40, 255, 255, 255);
        FillWithNoise(second, 40, 100, seed: 12);

        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(first);

        var result = stitcher.TryAppend(second);

        Assert.Equal(StitchStatus.NoOverlap, result.Status);
        Assert.Equal(100, stitcher.Height);
    }

    [Fact]
    public void Append_ToleratesSmallTransientDifferencesInOverlap()
    {
        var page = CreateNoisyPage(Width, 500, seed: 21);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(FrameAt(page, 0));
        var next = FrameAt(page, 60);

        // Simulate something like a caret or a small blinking indicator inside
        // the overlap region: a couple of columns changing for a few rows.
        for (int y = 10; y < 24; y++)
        {
            for (int x = 20; x < 22; x++)
            {
                int offset = y * next.Stride + x * 4;
                next.Pixels[offset] = 255;
                next.Pixels[offset + 1] = 255;
                next.Pixels[offset + 2] = 255;
            }
        }

        var result = stitcher.TryAppend(next);

        Assert.Equal(StitchStatus.Added, result.Status);
        Assert.Equal(60, result.Overlap);
        Assert.Equal(180, stitcher.Height);
    }

    [Fact]
    public void Append_AcceptsSmallerOverlapAfterThresholdWasLowered()
    {
        const int width = 120;
        const int frameHeight = 400;
        var page = CreateNoisyPage(width, 800, seed: 91);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(page.Crop(new PixelRect(0, 0, width, frameHeight)));

        // 30 px is 7.5% of the 400 px viewport; the old 10% threshold (40 px)
        // rejected this, the current threshold (20 px) accepts it.
        var result = stitcher.TryAppend(page.Crop(new PixelRect(0, 370, width, frameHeight)));

        Assert.Equal(StitchStatus.Added, result.Status);
        Assert.Equal(30, result.Overlap);
        Assert.Equal(770, stitcher.Height);
        Assert.Equal(page.Crop(new PixelRect(0, 0, width, 770)).Pixels, stitcher.Snapshot().Pixels);
    }

    [Fact]
    public void Append_RespectsMaximumHeightAndLeavesStateUntouched()
    {
        var page = CreateNoisyPage(Width, 500, seed: 5);
        var stitcher = new LongScreenshotStitcher(new StitchOptions { MaxHeight = 170 });
        stitcher.TryAppend(FrameAt(page, 0));

        var result = stitcher.TryAppend(FrameAt(page, 60));

        Assert.Equal(StitchStatus.HeightLimitReached, result.Status);
        Assert.Equal(120, stitcher.Height);
        Assert.Equal(1, stitcher.FrameCount);
        Assert.Equal(120, stitcher.Snapshot().Height);
    }

    [Fact]
    public void Append_RejectsFramesWithADifferentSize()
    {
        var page = CreateNoisyPage(Width, 500, seed: 8);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(FrameAt(page, 0));

        var invalid = stitcher.TryAppend(new ImageBuffer(Width, FrameHeight + 1));

        Assert.Equal(StitchStatus.InvalidFrame, invalid.Status);
        Assert.Equal(120, stitcher.Height);
    }

    [Fact]
    public void Append_RecoversFromFixedHeaderAndFooter()
    {
        const int frameHeight = 240;
        const int headerRows = 40;
        const int footerRows = 20;
        var page = CreateNoisyPage(Width, 700, seed: 61);
        var header = CreateNoisyPage(Width, headerRows, seed: 62);
        var footer = CreateNoisyPage(Width, footerRows, seed: 63);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(ComposeFixedBandFrame(page, 0, frameHeight, header, footer));

        // With browser chrome and a sticky footer in the frame, the normal
        // "previous bottom = new top" overlap search cannot match.
        var result = stitcher.TryAppend(ComposeFixedBandFrame(page, 80, frameHeight, header, footer));

        Assert.Equal(StitchStatus.Added, result.Status);
        Assert.Equal(headerRows, stitcher.FixedTopRows);
        Assert.Equal(footerRows, stitcher.FixedBottomRows);
        Assert.Equal(80, result.NewRows);
        Assert.Equal(headerRows + 260 + footerRows, stitcher.Height);
        Assert.Equal(
            ComposeFixedBandResult(page, 260, header, footer).Pixels,
            stitcher.Snapshot().Pixels);

        // Sticky rows must stay ignored on all later frames.
        var next = stitcher.TryAppend(ComposeFixedBandFrame(page, 160, frameHeight, header, footer));
        Assert.Equal(StitchStatus.Added, next.Status);
        Assert.Equal(80, next.NewRows);
        Assert.Equal(headerRows + 340 + footerRows, stitcher.Height);
        Assert.Equal(
            ComposeFixedBandResult(page, 340, header, footer).Pixels,
            stitcher.Snapshot().Pixels);
    }

    [Fact]
    public void Append_RecoversFromFixedHeaderOnly()
    {
        const int frameHeight = 200;
        const int headerRows = 60;
        var page = CreateNoisyPage(Width, 500, seed: 64);
        var header = CreateNoisyPage(Width, headerRows, seed: 65);
        ImageBuffer? footer = null;
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(ComposeFixedBandFrame(page, 0, frameHeight, header, footer));

        var result = stitcher.TryAppend(ComposeFixedBandFrame(page, 50, frameHeight, header, footer));

        Assert.Equal(StitchStatus.Added, result.Status);
        Assert.Equal(headerRows, stitcher.FixedTopRows);
        Assert.Equal(0, stitcher.FixedBottomRows);
        Assert.Equal(50, result.NewRows);
        Assert.Equal(headerRows + 190, stitcher.Height);
        Assert.Equal(
            ComposeFixedBandResult(page, 190, header, footer).Pixels,
            stitcher.Snapshot().Pixels);
    }

    [Fact]
    public void Append_PrefersFixedBandRecoveryOnSparseTextPage()
    {
        const int frameHeight = 300;
        const int headerRows = 60;
        const int footerRows = 20;
        var page = CreateSparseTextPage(Width, 800);
        var header = CreateNoisyPage(Width, headerRows, seed: 73);
        var footer = CreateNoisyPage(Width, footerRows, seed: 74);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(ComposeFixedBandFrame(page, 0, frameHeight, header, footer));

        // Roughly one text row worth of scroll. A page that is mostly white
        // can fool the relaxed/hover-tolerant pass into accepting a wrong,
        // much larger overlap; fixed-band detection must win before that pass.
        var result = stitcher.TryAppend(ComposeFixedBandFrame(page, 48, frameHeight, header, footer));

        Assert.Equal(StitchStatus.Added, result.Status);
        Assert.Equal(headerRows, stitcher.FixedTopRows);
        Assert.Equal(footerRows, stitcher.FixedBottomRows);
        Assert.Equal(48, result.NewRows);
        Assert.Equal(headerRows + 268 + footerRows, stitcher.Height);
        Assert.Equal(
            ComposeFixedBandResult(page, 268, header, footer).Pixels,
            stitcher.Snapshot().Pixels);
    }

    [Fact]
    public void Append_RelaxedPassToleratesHoverPatchInOverlap()
    {
        const int frameHeight = 300;
        var page = CreateNoisyPage(Width, 800, seed: 71);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(FrameAtSize(page, 0, frameHeight));
        var next = FrameAtSize(page, 60, frameHeight);

        // A tooltip / hover highlight inside the would-be overlap: 50 rows
        // (21% of the overlap) and 160 columns wide. This fails the strict
        // pass but must not require scrolling back.
        PaintRect(next, 30, 40, 190, 90, 250, 250, 250);

        var result = stitcher.TryAppend(next);

        Assert.Equal(StitchStatus.Added, result.Status);
        Assert.Equal(240, result.Overlap);
        Assert.Equal(360, stitcher.Height);
        Assert.Equal(page.Crop(new PixelRect(0, 0, Width, 360)).Pixels, stitcher.Snapshot().Pixels);
    }

    [Fact]
    public void Append_RelaxedDuplicateIgnoresHoverOnlyChange()
    {
        const int frameHeight = 300;
        var page = CreateNoisyPage(Width, 800, seed: 72);
        var stitcher = new LongScreenshotStitcher();
        stitcher.TryAppend(FrameAtSize(page, 0, frameHeight));
        var unchanged = FrameAtSize(page, 0, frameHeight);
        PaintRect(unchanged, 30, 40, 190, 90, 250, 250, 250);

        var result = stitcher.TryAppend(unchanged);

        Assert.Equal(StitchStatus.Duplicate, result.Status);
        Assert.Equal(1, stitcher.FrameCount);
        Assert.Equal(300, stitcher.Height);
    }

    [Fact]
    public void Snapshot_ThrowsBeforeAnyFrameIsAppended()
    {
        var stitcher = new LongScreenshotStitcher();
        Assert.Throws<InvalidOperationException>(() => stitcher.Snapshot());
    }

    private static ImageBuffer FrameAt(ImageBuffer page, int offset)
        => page.Crop(new PixelRect(0, offset, Width, FrameHeight));

    private static ImageBuffer FrameAtSize(ImageBuffer page, int offset, int frameHeight)
        => page.Crop(new PixelRect(0, offset, Width, frameHeight));

    private static ImageBuffer ComposeFixedBandFrame(
        ImageBuffer page,
        int offset,
        int frameHeight,
        ImageBuffer header,
        ImageBuffer? footer)
    {
        var frame = new ImageBuffer(Width, frameHeight);
        int footerHeight = footer?.Height ?? 0;
        CopyRows(header, 0, frame, 0, header.Height);
        int contentHeight = frameHeight - header.Height - footerHeight;
        CopyRows(page, offset, frame, header.Height, contentHeight);
        if (footerHeight > 0)
        {
            CopyRows(footer!, 0, frame, header.Height + contentHeight, footerHeight);
        }

        return frame;
    }

    private static ImageBuffer ComposeFixedBandResult(
        ImageBuffer page,
        int pageRows,
        ImageBuffer header,
        ImageBuffer? footer)
    {
        int footerHeight = footer?.Height ?? 0;
        var result = new ImageBuffer(Width, header.Height + pageRows + footerHeight);
        CopyRows(header, 0, result, 0, header.Height);
        CopyRows(page, 0, result, header.Height, pageRows);
        if (footerHeight > 0)
        {
            CopyRows(footer!, 0, result, header.Height + pageRows, footerHeight);
        }

        return result;
    }

    private static void CopyRows(
        ImageBuffer source,
        int sourceStartRow,
        ImageBuffer destination,
        int destinationStartRow,
        int rows)
    {
        for (int y = 0; y < rows; y++)
        {
            Buffer.BlockCopy(
                source.Pixels,
                (sourceStartRow + y) * source.Stride,
                destination.Pixels,
                (destinationStartRow + y) * destination.Stride,
                Width * 4);
        }
    }

    private static void PaintRect(
        ImageBuffer image,
        int left,
        int top,
        int right,
        int bottom,
        byte b,
        byte g,
        byte r)
    {
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                int offset = y * image.Stride + x * 4;
                image.Pixels[offset] = b;
                image.Pixels[offset + 1] = g;
                image.Pixels[offset + 2] = r;
                image.Pixels[offset + 3] = 255;
            }
        }
    }

    private static ImageBuffer CreateNoisyPage(int width, int height, int seed)
    {
        var random = new Random(seed);
        var page = new ImageBuffer(width, height);
        random.NextBytes(page.Pixels);
        for (int i = 3; i < page.Pixels.Length; i += 4)
        {
            page.Pixels[i] = 255;
        }

        return page;
    }

    private static ImageBuffer CreateSparseTextPage(int width, int height)
    {
        var page = new ImageBuffer(width, height);
        Fill(page, 0, height, 255, 255, 255);
        for (int row = 0; row * 44 < height; row++)
        {
            int top = row * 44 + 18;
            int bottom = Math.Min(height, top + 12);
            if (top >= height)
            {
                break;
            }

            byte shade = (byte)(row % 2 == 0 ? 40 : 200);
            PaintRect(page, 18, top, width - 18, bottom, shade, shade, shade);
        }

        return page;
    }

    private static void FillWithNoise(ImageBuffer image, int startRow, int endRow, int seed)
    {
        var random = new Random(seed);
        int start = startRow * image.Stride;
        int length = (endRow - startRow) * image.Stride;
        random.NextBytes(image.Pixels.AsSpan(start, length));
        for (int y = startRow; y < endRow; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                image.Pixels[y * image.Stride + x * 4 + 3] = 255;
            }
        }
    }

    private static void Fill(ImageBuffer image, int startRow, int endRow, byte b, byte g, byte r)
    {
        for (int y = startRow; y < endRow; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                int offset = y * image.Stride + x * 4;
                image.Pixels[offset] = b;
                image.Pixels[offset + 1] = g;
                image.Pixels[offset + 2] = r;
                image.Pixels[offset + 3] = 255;
            }
        }
    }
}
