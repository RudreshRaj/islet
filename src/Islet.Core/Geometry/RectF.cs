namespace Islet.Core.Geometry;

public readonly record struct RectF(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public float CenterX => X + Width / 2f;
    public float CenterY => Y + Height / 2f;

    public bool Contains(float px, float py) => px >= X && px < Right && py >= Y && py < Bottom;

    public RectF Inflate(float d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);
}
