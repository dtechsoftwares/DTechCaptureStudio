namespace DTechCaptureStudio.Core.Capture;

/// <summary>
/// A rectangle in physical (not DPI-scaled) screen pixels. X and Y may be negative for monitors
/// placed left of or above the primary monitor.
/// </summary>
public readonly record struct ScreenRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Creates a rectangle from edges.</summary>
    public static ScreenRect FromEdges(int left, int top, int right, int bottom) => new(left, top, right - left, bottom - top);

    /// <summary>The overlap of two rectangles, or an empty rectangle when they do not overlap.</summary>
    public ScreenRect Intersect(ScreenRect other)
    {
        int left = Math.Max(X, other.X);
        int top = Math.Max(Y, other.Y);
        int right = Math.Min(Right, other.Right);
        int bottom = Math.Min(Bottom, other.Bottom);
        return right > left && bottom > top ? FromEdges(left, top, right, bottom) : default;
    }

    /// <summary>The smallest rectangle containing both.</summary>
    public ScreenRect Union(ScreenRect other)
    {
        if (IsEmpty)
        {
            return other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        return FromEdges(Math.Min(X, other.X), Math.Min(Y, other.Y), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
    }

    /// <summary>True when <paramref name="other"/> lies entirely inside this rectangle.</summary>
    public bool Contains(ScreenRect other) =>
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>This rectangle moved by the given offset.</summary>
    public ScreenRect Offset(int dx, int dy) => this with { X = X + dx, Y = Y + dy };

    /// <inheritdoc />
    public override string ToString() => $"{Width}x{Height} at ({X},{Y})";
}
