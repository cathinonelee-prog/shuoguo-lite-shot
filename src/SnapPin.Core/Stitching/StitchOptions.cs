namespace SnapPin.Core.Stitching;

public sealed record StitchOptions
{
    /// <summary>
    /// Minimum number of rows that must overlap, or 0 to choose a value automatically.
    /// </summary>
    public int MinimumOverlap { get; init; }

    /// <summary>
    /// Maximum stitched height. 0 means unlimited.
    /// </summary>
    public int MaxHeight { get; init; } = 30_000;

    /// <summary>
    /// Per-channel difference at or below which two pixels are considered equal.
    /// </summary>
    public int PixelTolerance { get; init; } = 16;

    /// <summary>
    /// Fraction of pixels in the overlap band that may differ (for example, a blinking caret).
    /// </summary>
    public double MaxMismatchRatio { get; init; } = 0.005;
}
