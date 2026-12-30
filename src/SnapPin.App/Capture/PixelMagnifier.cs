using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SnapPin.Core.Imaging;

namespace SnapPin.App.Capture;

/// <summary>
/// Pixel-accurate loupe. Pixels are drawn on an integer grid, the center pixel
/// is outlined but left uncovered by the crosshair, and its actual colour stays
/// visible for precise alignment.
/// </summary>
public sealed class PixelMagnifier : FrameworkElement
{
    public const int Radius = 6;
    public const double CellSize = 11;
    private const double Padding = 6;
    private const double GridSize = (Radius * 2 + 1) * CellSize;
    public const double ElementWidth = GridSize + Padding * 2;
    public const double ElementHeight = GridSize + Padding * 2 + 41;

    private static readonly Typeface UiTypeface = new(
        new FontFamily("Microsoft YaHei UI"),
        FontStyles.Normal,
        FontWeights.Normal,
        FontStretches.Normal);

    public ImageBuffer? Source { get; set; }
    public int CenterX { get; set; }
    public int CenterY { get; set; }
    public string Hint { get; set; } = "方向键 1px 微调";

    public PixelMagnifier()
    {
        Width = ElementWidth;
        Height = ElementHeight;
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        Focusable = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var panelBrush = new SolidColorBrush(Color.FromRgb(20, 23, 30));
        var panelPen = new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 1);
        dc.DrawRoundedRectangle(
            panelBrush,
            panelPen,
            new Rect(0.5, 0.5, ElementWidth - 1, ElementHeight - 1),
            7,
            7);

        if (Source is null)
        {
            return;
        }

        double gridLeft = Padding;
        double gridTop = Padding;
        const int count = Radius * 2 + 1;
        for (int dy = -Radius; dy <= Radius; dy++)
        {
            for (int dx = -Radius; dx <= Radius; dx++)
            {
                int x = CenterX + dx;
                int y = CenterY + dy;
                Brush brush;
                if (x < 0 || y < 0 || x >= Source.Width || y >= Source.Height)
                {
                    brush = new SolidColorBrush(Color.FromRgb(52, 56, 64));
                }
                else
                {
                    int offset = y * Source.Stride + x * 4;
                    brush = new SolidColorBrush(Color.FromRgb(
                        Source.Pixels[offset + 2],
                        Source.Pixels[offset + 1],
                        Source.Pixels[offset]));
                }

                dc.DrawRectangle(
                    brush,
                    null,
                    new Rect(
                        gridLeft + (dx + Radius) * CellSize,
                        gridTop + (dy + Radius) * CellSize,
                        CellSize,
                        CellSize));
            }
        }

        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(58, 255, 255, 255)), 0.5);
        for (int i = 0; i <= count; i++)
        {
            double x = gridLeft + i * CellSize;
            double y = gridTop + i * CellSize;
            dc.DrawLine(gridPen, new Point(x, gridTop), new Point(x, gridTop + GridSize));
            dc.DrawLine(gridPen, new Point(gridLeft, y), new Point(gridLeft + GridSize, y));
        }

        dc.DrawRectangle(
            null,
            new Pen(new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)), 1),
            new Rect(gridLeft - 0.5, gridTop - 0.5, GridSize + 1, GridSize + 1));

        double centerX = gridLeft + (Radius + 0.5) * CellSize;
        double centerY = gridTop + (Radius + 0.5) * CellSize;
        double half = CellSize / 2;

        // Shape the "cursor" as a crosshair whose four arms stop at the center
        // pixel boundary. The center cell stays fully visible.
        var armOutline = new Pen(new SolidColorBrush(Color.FromArgb(225, 0, 0, 0)), 3.2);
        var armFill = new Pen(new SolidColorBrush(Color.FromArgb(250, 255, 255, 255)), 1.35);
        DrawArm(dc, armOutline, armFill, new Point(gridLeft, centerY), new Point(centerX - half, centerY));
        DrawArm(dc, armOutline, armFill, new Point(centerX + half, centerY), new Point(gridLeft + GridSize, centerY));
        DrawArm(dc, armOutline, armFill, new Point(centerX, gridTop), new Point(centerX, centerY - half));
        DrawArm(dc, armOutline, armFill, new Point(centerX, centerY + half), new Point(centerX, gridTop + GridSize));

        var centerPen = new Pen(new SolidColorBrush(Color.FromRgb(0, 200, 255)), 2);
        dc.DrawRectangle(null, centerPen, new Rect(centerX - half, centerY - half, CellSize, CellSize));

        double labelTop = gridTop + GridSize + 5;
        var coordinates = new FormattedText(
            $"X {CenterX}   Y {CenterY}",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            UiTypeface,
            11,
            Brushes.White,
            pixelsPerDip: 1.0);
        dc.DrawText(coordinates, new Point(Padding, labelTop));

        var hint = new FormattedText(
            Hint,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            UiTypeface,
            9.5,
            new SolidColorBrush(Color.FromRgb(165, 177, 195)),
            pixelsPerDip: 1.0);
        dc.DrawText(hint, new Point(Padding, labelTop + 16));
    }

    private static void DrawArm(DrawingContext dc, Pen outline, Pen fill, Point from, Point to)
    {
        dc.DrawLine(outline, from, to);
        dc.DrawLine(fill, from, to);
    }
}
