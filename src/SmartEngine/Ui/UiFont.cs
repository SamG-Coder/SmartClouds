using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace SmartEngine.Ui;

/// <summary>One character of a <see cref="UiFont"/>: how far it moves the pen, and its picture in the atlas.</summary>
/// <param name="Advance">How far the pen moves on after it (px at the font's own size).</param>
/// <param name="Offset">Where its picture starts, from the pen and from the top of the line (px).</param>
/// <param name="Size">Size of its picture (px).</param>
/// <param name="Atlas">Where the picture is in the atlas: its left, top, right and bottom, 0 to 1.</param>
public readonly record struct UiGlyph(float Advance, Vector2 Offset, Vector2 Size, Vector4 Atlas);

/// <summary>
/// The font of the user interface: one face baked by <c>tools/make_ui_font.py</c> into a small
/// atlas of distance fields, good for text of any size. Carried inside the engine, so there is
/// no font file to ship or find.
/// </summary>
public sealed class UiFont
{
    private readonly UiGlyph[] _ascii = new UiGlyph[128];
    private readonly Dictionary<char, UiGlyph> _others = [];

    /// <summary>Size (px) the glyphs are stored at: text of another size is scaled from this.</summary>
    public float Em { get; }

    /// <summary>From the top of a line to the line the letters stand on, at <see cref="Em"/> size.</summary>
    public float Ascent { get; }

    /// <summary>Height of a line of text, at <see cref="Em"/> size.</summary>
    public float LineHeight { get; }

    public int AtlasWidth { get; }

    public int AtlasHeight { get; }

    /// <summary>The atlas: one byte a texel, 128 on a glyph's outline, more inside it.</summary>
    public byte[] Atlas { get; }

    /// <summary>The font the engine carries.</summary>
    public static UiFont LoadBuiltIn()
    {
        using Stream stream = typeof(UiFont).Assembly.GetManifestResourceStream("ui_font.bin")
            ?? throw new FileNotFoundException("The user interface's font is missing from the engine (ui_font.bin).");
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new UiFont(bytes);
    }

    private UiFont(ReadOnlySpan<byte> file)
    {
        if (file.Length < 32 || !file[..4].SequenceEqual("SUIF"u8))
        {
            throw new InvalidDataException("Not a font baked by tools/make_ui_font.py.");
        }

        AtlasWidth = BinaryPrimitives.ReadUInt16LittleEndian(file[4..]);
        AtlasHeight = BinaryPrimitives.ReadUInt16LittleEndian(file[6..]);
        Em = BinaryPrimitives.ReadSingleLittleEndian(file[8..]);
        Ascent = BinaryPrimitives.ReadSingleLittleEndian(file[12..]);
        LineHeight = BinaryPrimitives.ReadSingleLittleEndian(file[20..]);
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(file[28..]);

        const int GlyphBytes = 28;
        ReadOnlySpan<byte> glyphs = file.Slice(32, count * GlyphBytes);
        Vector2 texel = new(1f / AtlasWidth, 1f / AtlasHeight);
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> g = glyphs[(i * GlyphBytes)..];
            char character = (char)BinaryPrimitives.ReadUInt32LittleEndian(g);
            Vector2 size = new(BinaryPrimitives.ReadSingleLittleEndian(g[16..]), BinaryPrimitives.ReadSingleLittleEndian(g[20..]));
            Vector2 at = new(BinaryPrimitives.ReadUInt16LittleEndian(g[24..]), BinaryPrimitives.ReadUInt16LittleEndian(g[26..]));
            var glyph = new UiGlyph(
                BinaryPrimitives.ReadSingleLittleEndian(g[4..]),
                new Vector2(BinaryPrimitives.ReadSingleLittleEndian(g[8..]), BinaryPrimitives.ReadSingleLittleEndian(g[12..])),
                size,
                new Vector4(at * texel, (at.X + size.X) * texel.X, (at.Y + size.Y) * texel.Y));

            if (character < 128)
            {
                _ascii[character] = glyph;
            }
            else
            {
                _others[character] = glyph;
            }
        }

        Atlas = file[(32 + count * GlyphBytes)..].ToArray();
        if (Atlas.Length != AtlasWidth * AtlasHeight)
        {
            throw new InvalidDataException("The font's atlas is not the size its header says.");
        }
    }

    /// <summary>The glyph of a character; one it does not have comes out as a question mark.</summary>
    public UiGlyph Glyph(char character) =>
        character < 128 ? (_ascii[character].Advance > 0f ? _ascii[character] : _ascii['?'])
        : _others.TryGetValue(character, out UiGlyph glyph) ? glyph : _ascii['?'];

    /// <summary>Width of a piece of text at a size (px).</summary>
    public float Measure(ReadOnlySpan<char> text, float size)
    {
        float width = 0f;
        foreach (char character in text)
        {
            width += Glyph(character).Advance;
        }

        return width * size / Em;
    }

    /// <summary>Height of a line of text at a size (px).</summary>
    public float LineHeightAt(float size) => LineHeight * size / Em;
}
