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
    public void Snapshot_ThrowsBeforeAnyFrameIsAppended()
    {
        var stitcher = new LongScreenshotStitcher();
        Assert.Throws<InvalidOperationException>(() => stitcher.Snapshot());
    }

    private static ImageBuffer FrameAt(ImageBuffer page, int offset)
        => page.Crop(new PixelRect(0, offset, Width, FrameHeight));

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
