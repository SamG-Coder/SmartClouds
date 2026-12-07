using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartEngine.Ui;

/// <summary>
/// One shape of the user interface as the GPU is handed it: a box, a line or a letter. Mirrors
/// <c>Shaders/ui.vert</c> - keep both in sync, field for field (std430, 96 bytes).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct UiQuad
{
    /// <summary>xy = middle of the shape (px), zw = half its size (px).</summary>
    public Vector4 Place;

    /// <summary>For a letter: its picture in the font's atlas - left, top, right, bottom, 0 to 1.</summary>
    public Vector4 Atlas;

    /// <summary>Its colour (light, not screen values) and how opaque it is.</summary>
    public Vector4 Colour;

    /// <summary>The colour of its border, if it has one.</summary>
    public Vector4 Border;

    /// <summary>
    /// x = radius of its corners (px), y = width of its border (px), z = what it is: 0 a box, 1 a letter, 2 a piece of a ring;
    /// w = how far it is turned (radians). For a piece of a ring <see cref="Atlas"/> holds instead its inner and outer
    /// radius (px), the angle of its middle and half the angle it spans (radians), and x here the gap left round it (px).
    /// </summary>
    public Vector4 Shape;

    /// <summary>What it may be drawn within: left, top, right, bottom (px).</summary>
    public Vector4 Clip;
}

/// <summary>
/// Everything the user interface draws in one frame, as one list of shapes: boxes with rounded
/// corners and borders, lines, text. The list is all there is to draw - the GPU takes it in one
/// call - and it is refilled every frame, in an array that is kept, so drawing costs no memory.
/// </summary>
public sealed class UiDrawList(UiFont font)
{
    private UiQuad[] _quads = new UiQuad[2048];
    private UiRect[] _clips = new UiRect[16];
    private int _count;
    private int _clipDepth;
    private Vector4 _clip;

    public UiFont Font { get; } = font;

    /// <summary>Size of what is drawn on (px).</summary>
    public Vector2 Size { get; private set; }

    public ReadOnlySpan<UiQuad> Quads => _quads.AsSpan(0, _count);

    /// <summary>Empties the list for a new frame.</summary>
    public void Clear(Vector2 size)
    {
        Size = size;
        _count = 0;
        _clipDepth = 0;
        _clip = new Vector4(0f, 0f, size.X, size.Y);
    }

    /// <summary>From now until <see cref="PopClip"/>, nothing is drawn outside a rectangle (nor outside the one before it).</summary>
    public void PushClip(UiRect rect)
    {
        if (_clipDepth == _clips.Length)
        {
            Array.Resize(ref _clips, _clips.Length * 2);
        }

        UiRect current = new(_clip.X, _clip.Y, _clip.Z - _clip.X, _clip.W - _clip.Y);
        _clips[_clipDepth++] = current;
        UiRect within = rect.Within(current);
        _clip = new Vector4(within.X, within.Y, within.Right, within.Bottom);
    }

    public void PopClip()
    {
        UiRect before = _clips[--_clipDepth];
        _clip = new Vector4(before.X, before.Y, before.Right, before.Bottom);
    }

    /// <summary>A box: filled, its corners rounded, with a border if wanted.</summary>
    public void Box(UiRect rect, UiColour fill, float radius = 0f, float border = 0f, UiColour borderColour = default) =>
        Add() = MakeBox(rect, fill, radius, border, borderColour);

    /// <summary>Keeps a place in the list for a box that is drawn under what comes next but whose size is not known yet; <see cref="SetBox"/> fills it in.</summary>
    public int ReserveBox()
    {
        Add() = default;
        return _count - 1;
    }

    public void SetBox(int reserved, UiRect rect, UiColour fill, float radius = 0f, float border = 0f, UiColour borderColour = default)
    {
        _quads[reserved] = MakeBox(rect, fill, radius, border, borderColour);
    }

    /// <summary>
    /// A piece of a ring round a point: what a wheel of choices is made of. Angles are in radians,
    /// clockwise from the right as the screen has them.
    /// </summary>
    /// <param name="gap">Room left between this piece and its neighbours (px).</param>
    public void Sector(Vector2 centre, float inner, float outer, float middle, float halfSpan, UiColour fill, float gap = 3f) =>
        Add() = new UiQuad
        {
            Place = new Vector4(centre, outer, outer),
            Atlas = new Vector4(inner, outer, middle, halfSpan),
            Colour = fill.AsVector,
            Shape = new Vector4(gap, 0f, 2f, 0f),
            Clip = _clip,
        };

    /// <summary>A straight line from one point to another.</summary>
    public void Line(Vector2 from, Vector2 to, float thickness, UiColour colour)
    {
        Vector2 run = to - from;
        float length = run.Length();
        if (length < 1e-3f)
        {
            return;
        }

        Vector2 middle = 0.5f * (from + to);
        Add() = new UiQuad
        {
            Place = new Vector4(middle, 0.5f * length, 0.5f * thickness),
            Colour = colour.AsVector,
            Shape = new Vector4(0f, 0f, 0f, MathF.Atan2(run.Y, run.X)),
            Clip = _clip,
        };
    }

    /// <summary>A line of text, its top left corner at a point. Returns its width.</summary>
    /// <param name="size">Size of the letters (px): the height of a line is a little more.</param>
    public float Text(Vector2 topLeft, ReadOnlySpan<char> text, float size, UiColour colour)
    {
        float scale = size / Font.Em;
        float pen = topLeft.X;
        Vector4 tint = colour.AsVector;
        foreach (char character in text)
        {
            UiGlyph glyph = Font.Glyph(character);
            if (character != ' ')
            {
                Vector2 half = 0.5f * scale * glyph.Size;
                Vector2 corner = new Vector2(pen, topLeft.Y) + glyph.Offset * scale;
                Add() = new UiQuad
                {
                    Place = new Vector4(corner + half, half.X, half.Y),
                    Atlas = glyph.Atlas,
                    Colour = tint,
                    Shape = new Vector4(0f, 0f, 1f, 0f),
                    Clip = _clip,
                };
            }

            pen += glyph.Advance * scale;
        }

        return pen - topLeft.X;
    }

    private UiQuad MakeBox(UiRect rect, UiColour fill, float radius, float border, UiColour borderColour) => new()
    {
        Place = new Vector4(rect.Centre, 0.5f * rect.Width, 0.5f * rect.Height),
        Colour = fill.AsVector,
        Border = borderColour.AsVector,
        Shape = new Vector4(MathF.Min(radius, 0.5f * MathF.Min(rect.Width, rect.Height)), border, 0f, 0f),
        Clip = _clip,
    };

    private ref UiQuad Add()
    {
        if (_count == _quads.Length)
        {
            Array.Resize(ref _quads, _quads.Length * 2);
        }

        return ref _quads[_count++];
    }
}
