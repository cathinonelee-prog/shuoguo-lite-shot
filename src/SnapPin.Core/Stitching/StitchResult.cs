namespace SnapPin.Core.Stitching;

public enum StitchStatus
{
    Started,
    Added,
    Duplicate,
    NoOverlap,
    HeightLimitReached,
    InvalidFrame,
}

public readonly record struct StitchResult(
    StitchStatus Status,
    int Overlap,
    int NewRows,
    int TotalHeight,
    int FrameCount)
{
    public bool IsSuccess => Status is StitchStatus.Started or StitchStatus.Added;

    public static StitchResult Invalid { get; } = new(StitchStatus.InvalidFrame, 0, 0, 0, 0);
}
