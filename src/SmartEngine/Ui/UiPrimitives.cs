using System.Numerics;

namespace SmartEngine.Ui;

/// <summary>
/// A colour of the user interface, with how opaque it is. Held as light (linear), which is what
/// the screen's picture is made in; <see cref="Rgb"/> takes the screen values a designer thinks in.
/// </summary>
public readonly record struct UiColour(float R, float G, float B, float A)
{
    public static UiColour Clear => default;

    public static UiColour White => new(1f, 1f, 1f, 1f);

    /// <summary>A colour from its screen values, 0 to 255 each.</summary>
    public static UiColour Rgb(byte red, byte green, byte blue, float alpha = 1f) =>
        new(ToLight(red), ToLight(green), ToLight(blue), alpha);

    /// <summary>The same colour, more or less opaque.</summary>
    public UiColour WithAlpha(float alpha) => this with { A = alpha };

    /// <summary>Part of the way from this colour to another.</summary>
    public UiColour Towards(UiColour other, float share) =>
        new(float.Lerp(R, other.R, share), float.Lerp(G, other.G, share), float.Lerp(B, other.B, share), float.Lerp(A, other.A, share));

    internal Vector4 AsVector => new(R, G, B, A);

    private static float ToLight(byte value)
    {
        float v = value / 255f;
        return v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
    }
}

/// <summary>A rectangle on the screen, in pixels from its top left corner.</summary>
public readonly record struct UiRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;

    public float Bottom => Y + Height;

    public Vector2 Centre => new(X + 0.5f * Width, Y + 0.5f * Height);

    public bool Contains(Vector2 point) => point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;

    /// <summary>The rectangle smaller by so much on every side.</summary>
    public UiRect Inset(float by) => new(X + by, Y + by, MathF.Max(Width - 2f * by, 0f), MathF.Max(Height - 2f * by, 0f));

    /// <summary>What two rectangles have in common (possibly nothing: zero size).</summary>
    public UiRect Within(UiRect other)
    {
        float left = MathF.Max(X, other.X);
        float top = MathF.Max(Y, other.Y);
        return new UiRect(left, top, MathF.Max(MathF.Min(Right, other.Right) - left, 0f), MathF.Max(MathF.Min(Bottom, other.Bottom) - top, 0f));
    }
}

/// <summary>What the pointer is doing this frame: all a user interface needs to know of the mouse.</summary>
/// <param name="Pointer">Where it is, in pixels from the top left of the window.</param>
/// <param name="Down">True while its main button is held.</param>
/// <param name="Present">False if there is no pointer to speak of (it belongs to the camera, say): nothing is then under it.</param>
public readonly record struct UiInput(Vector2 Pointer, bool Down, bool Present = true);
