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

    /// <summary>
    /// Second-pass pixel mismatch allowance. Hover highlights, tooltips,
    /// selection backgrounds and other localized changes can temporarily
    /// cover part of an overlap without meaning that the page moved further.
    /// This pass is only tried after the strict pass fails.
    /// </summary>
    public double RelaxedMaxMismatchRatio { get; init; } = 0.20;

    /// <summary>
    /// Fraction of rows allowed to differ in the relaxed second pass.
    /// </summary>
    public double RelaxedMaxBadRowRatio { get; init; } = 0.33;
}
