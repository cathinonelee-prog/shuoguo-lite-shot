namespace SnapPin.Core.Imaging;

/// <summary>
/// A rectangle in physical screen pixels.
/// </summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    public PixelRect Intersect(PixelRect other)
    {
        int left = Math.Max(X, other.X);
        int top = Math.Max(Y, other.Y);
        int right = Math.Min(Right, other.Right);
        int bottom = Math.Min(Bottom, other.Bottom);
        return new PixelRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    public static PixelRect FromEdges(int left, int top, int right, int bottom)
    {
        if (right < left || bottom < top)
        {
            return new PixelRect(left, top, 0, 0);
        }

        return new PixelRect(left, top, right - left, bottom - top);
    }
}
