// Geometry.cs
// Small, dependency-free point, size and rectangle types.
//
// Coordinates follow Windows: the origin is the TOP-LEFT corner and y grows
// downwards. Units are device-independent pixels (DIPs, 1/96 inch), the same
// units WPF uses, so a value means the same size at every display scaling.

namespace SpiderNotch.Core;

public readonly record struct PointD(double X, double Y)
{
    public static readonly PointD Zero = new(0, 0);
    public PointD Offset(double dx, double dy) => new(X + dx, Y + dy);
}

public readonly record struct SizeD(double Width, double Height)
{
    public static readonly SizeD Zero = new(0, 0);
}

public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public static readonly RectD Empty = new(0, 0, 0, 0);

    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double MidX => X + Width / 2;
    public double MidY => Y + Height / 2;
    public SizeD Size => new(Width, Height);
    public PointD Location => new(X, Y);

    public static RectD FromEdges(double left, double top, double right, double bottom) =>
        new(left, top, right - left, bottom - top);

    public bool Contains(PointD p) => p.X >= Left && p.X <= Right && p.Y >= Top && p.Y <= Bottom;

    /// <summary>True if <paramref name="other"/> lies completely inside this rectangle.</summary>
    public bool Contains(RectD other) =>
        other.Left >= Left && other.Right <= Right && other.Top >= Top && other.Bottom <= Bottom;

    /// <summary>Grows the rectangle by dx on the left and right, dy on the top and bottom (negative shrinks).</summary>
    public RectD Inflate(double dx, double dy) => new(X - dx, Y - dy, Width + dx * 2, Height + dy * 2);

    public RectD Offset(double dx, double dy) => new(X + dx, Y + dy, Width, Height);

    public RectD Union(RectD other) =>
        FromEdges(Math.Min(Left, other.Left), Math.Min(Top, other.Top),
                  Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

    public bool IntersectsWith(RectD other) =>
        other.Left < Right && other.Right > Left && other.Top < Bottom && other.Bottom > Top;
}

internal static class MathX
{
    public static double Clamp(double value, double low, double high) => Math.Min(Math.Max(value, low), high);
    public static double Clamp01(double value) => Clamp(value, 0, 1);
    public static double Radians(double degrees) => degrees * Math.PI / 180;
}
