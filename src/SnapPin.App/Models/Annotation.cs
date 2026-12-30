using System.Windows;
using System.Windows.Media;

namespace SnapPin.App.Models;

public enum ToolKind
{
    Move,
    Rectangle,
    Ellipse,
    Arrow,
    Pen,
    Text,
    Mosaic,
}

/// <summary>
/// An annotation whose coordinates are physical pixels inside the screenshot.
/// </summary>
public sealed class Annotation
{
    public ToolKind Kind { get; set; }
    public Rect Rect { get; set; }
    public Point Start { get; set; }
    public Point End { get; set; }
    public List<Point> Points { get; } = [];
    public string Text { get; set; } = string.Empty;
    public Color Color { get; set; } = Colors.Red;
    public double Thickness { get; set; } = 4;
    public double FontSize { get; set; } = 28;
    public int BlockSize { get; set; } = 12;
}
