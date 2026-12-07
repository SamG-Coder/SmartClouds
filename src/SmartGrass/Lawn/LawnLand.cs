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
/// What covers the ground at a spot, as numbers of a byte each in four whole numbers: what the
/// lawn's shaders read (include/land.glsl, Cover). Whoever makes land hands them on in this layout.
/// </summary>
public static class LawnCover
{
    /// <summary>The longest grass that can be told (m): what a grass height of 255 means.</summary>
    public const float TallestGrass = 0.4f;

    /// <summary>
    /// Packs them a byte each, four to a number, in this order: share of the grass alive, share of
    /// the ground covered, patchiness, thatch; weeds, grass height as a share of <see cref="TallestGrass"/>,
    /// soil (0 loam, 0.25 crust, 0.5 sand, 0.75 stone, 1 snow), fallen leaves; tussocks, pebbles,
    /// cracks in the crust; and the rest kept for kinds of cover to come.
    /// </summary>
    public static PackedCover Pack(
        float living, float cover, float patchiness, float thatch, float weeds, float grassHeight, float soil, float litter,
        float tussocks = 0f, float pebbles = 0f, float cracks = 0f) => new(
        Byte(living) | Byte(cover) << 8 | Byte(patchiness) << 16 | Byte(thatch) << 24,
        Byte(weeds) | Byte(grassHeight / TallestGrass) << 8 | Byte(soil) << 16 | Byte(litter) << 24,
        Byte(tussocks) | Byte(pebbles) << 8 | Byte(cracks) << 16,
        0u);

    /// <summary>The lawn's own cover, the same everywhere: from its settings, on loam.</summary>
    public static PackedCover Of(LawnSettings lawn) =>
        Pack(lawn.Vitality, lawn.Cover, lawn.Patchiness, lawn.Thatch, lawn.Weeds, lawn.BladeLength, 0f, 0f);

    private static uint Byte(float share) => (uint)Math.Clamp((int)(share * 255f + 0.5f), 0, 255);
}
