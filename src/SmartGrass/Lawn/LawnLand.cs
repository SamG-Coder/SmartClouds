using System.Numerics;
using SmartEngine.Graphics.Vulkan;

namespace SmartGrass.Lawn;

/// <summary>
/// Land for the lawn to grow on, where the ground is not level and not the same lawn everywhere:
/// its shape, and what covers it, kept by whoever makes the land round the camera. The lawn draws
/// the ground from it, stands every plant on it and grows each as what covers it there says.
/// <para>
/// The land is a number of squares of samples, each twice as coarse and twice as wide as the one
/// inside it, side by side in two images (<see cref="Heights"/>, <see cref="Covers"/>), each square
/// <see cref="Side"/> texels square, sample i of a square stored at place i mod <see cref="Side"/>.
/// </para>
/// </summary>
public interface ILawnLand
{
    /// <summary>Samples along the side of a square.</summary>
    int Side { get; }

    /// <summary>How many squares there are.</summary>
    int Levels { get; }

    /// <summary>Two 32-bit floats a texel: the ground's height (m), and how deep water stands on it (m).</summary>
    GpuImage Heights { get; }

    /// <summary>Four 32-bit whole numbers a texel: what covers the ground, packed as <see cref="LawnCover.Pack"/> packs it.</summary>
    GpuImage Covers { get; }

    /// <summary>The highest the ground stands anywhere (m).</summary>
    float Highest { get; }

    /// <summary>What a square holds: x and y its first sample's place in the world's grid of samples at its spacing, z the spacing (m), w 1 if it holds anything.</summary>
    Vector4 Window(int level);

    /// <summary>The ground under one tile of the lawn - the square of <see cref="GrassTileSize"/> metres whose corner is at (x, z) tiles - or false if the land is not known there.</summary>
    bool TryTile(int x, int z, out TileGround ground);

    /// <summary>The side of a tile of the lawn (m).</summary>
    public const float GrassTileSize = 0.4f;
}

/// <summary>The ground under a tile of the lawn, taken as flat.</summary>
/// <param name="Height">The height of the ground at the tile's corner (m).</param>
/// <param name="Slope">How much it rises for every metre along x, and along z.</param>
/// <param name="Cover">What covers it, packed as <see cref="LawnCover.Pack"/> packs it.</param>
/// <param name="Bare">True if nothing grows or lies on it at all: the tile need not be drawn.</param>
public readonly record struct TileGround(float Height, Vector2 Slope, PackedCover Cover, bool Bare);

/// <summary>What covers the ground, as four whole numbers (<see cref="LawnCover.Pack"/>).</summary>
public readonly record struct PackedCover(uint A, uint B, uint C, uint D);

/// <summary>
/// What covers the ground at a spot, as sixteen numbers of a byte each in four whole numbers: what
/// the lawn's shaders read (include/land.glsl, Cover). Whoever makes land hands them on in this
/// layout - the grass, then what lies on the ground, the other plants, and the bare ground.
/// </summary>
public static class LawnCover
{
    /// <summary>The longest grass that can be told (m): what a grass height of 255 means.</summary>
    public const float TallestGrass = 0.4f;

    /// <summary>Where each number is: its byte, counting from the lowest of the first whole number.</summary>
    public const int GrassLiving = 0, GrassCover = 1, GrassPatchiness = 2, GrassHeight = 3,
        Tussocks = 4, Thatch = 5, Leaves = 6, Mulch = 7,
        Gravel = 8, Stones = 9, Weeds = 10, Creepers = 11,
        SoilMain = 12, SoilOther = 13, SoilOtherShare = 14, Cracks = 15;

    /// <summary>The kinds of soil, by the numbers they are told by (include/soils.glsl).</summary>
    public const byte Loam = 0;

    /// <summary>One of the numbers, 0 to 255.</summary>
    public static int Get(in PackedCover cover, int at)
    {
        uint word = (at >> 2) switch { 0 => cover.A, 1 => cover.B, 2 => cover.C, _ => cover.D };
        return (int)((word >> (8 * (at & 3))) & 0xFF);
    }

    /// <summary>The lawn's own cover, the same everywhere: from its settings, on loam.</summary>
    public static PackedCover Of(LawnSettings lawn) => new(
        Bytes(lawn.Vitality, lawn.Cover, lawn.Patchiness, lawn.BladeLength / TallestGrass),
        Bytes(0f, lawn.Thatch, 0f, 0f),
        Bytes(0f, 0f, lawn.Weeds, 0f),
        Loam | Loam << 8);

    private static uint Bytes(float a, float b, float c, float d) => Byte(a) | Byte(b) << 8 | Byte(c) << 16 | Byte(d) << 24;

    private static uint Byte(float share) => (uint)Math.Clamp((int)(share * 255f + 0.5f), 0, 255);
}
