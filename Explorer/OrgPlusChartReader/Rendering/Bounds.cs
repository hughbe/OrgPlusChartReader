namespace OrgPlusChartReader.Rendering;

/// <summary>A rectangle in view units, kept as the program keeps one: its left, top, right and bottom.</summary>
public struct Bounds(int left, int top, int right, int bottom)
{
    public int Left = left;
    public int Top = top;
    public int Right = right;
    public int Bottom = bottom;

    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;

    /// <summary>Moves the rectangle by (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
    public void Offset(int dx, int dy)
    {
        Left += dx;
        Right += dx;
        Top += dy;
        Bottom += dy;
    }

    public override readonly string ToString() => $"({Left}, {Top}, {Right}, {Bottom})";
}
