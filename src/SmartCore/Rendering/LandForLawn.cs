using System.Numerics;
using SmartEngine.Graphics.Vulkan;
using SmartEarth;
using SmartGrass.Lawn;
using SmartWorld.Biomes;
using SmartWorld.Land;
using SmartWorld.Rendering;

namespace SmartCore.Rendering;

/// <summary>
/// The land round the camera (Smart World) as the lawn takes it (Smart Grass), and the worked ground
/// that lies on it (Smart Earth): the modules know nothing of each other, and meet here. What covers
/// the ground is packed by the one (<c>GroundCover.Pack</c>) in the layout the other reads (<see cref="LawnCover.Pack"/>).
/// </summary>
internal sealed class LandForLawn(LandAround land, LandImages images) : ILawnLand, IEarthLand
{
    /// <summary>The square of the land whose samples are a tile of the lawn apart.</summary>
    private static readonly int TileLevel = (int)MathF.Round(MathF.Log2(ILawnLand.GrassTileSize / LandAround.FinestSpacing));

    public int Side => LandAround.Side;

    public int Levels => land.Levels;

    public GpuImage Heights => images.Heights;

    public GpuImage Covers => images.Covers;

    public float Highest => land.Highest;

    public Vector4 Window(int level) => land.Window(level);

    public bool TryTile(int x, int z, out TileGround ground)
    {
        float corner, alongX, alongZ;
        GroundCover.Packed cover;
        if (land.TrySample(TileLevel, x, z, out corner, out _, out cover)
            && land.TrySample(TileLevel, x + 1, z, out alongX, out _, out _)
            && land.TrySample(TileLevel, x, z + 1, out alongZ, out _, out _))
        {
            ground = Tile(corner, alongX, alongZ, cover);
            return true;
        }

        // Out of that square's reach, for now (it follows the camera a moment behind): between the samples of whichever holds it.
        const float Size = ILawnLand.GrassTileSize;
        bool held = land.TrySample(new Vector2(x, z) * Size, out corner, out _, out cover);
        held &= land.TrySample(new Vector2(x + 1, z) * Size, out alongX, out _, out _);
        held &= land.TrySample(new Vector2(x, z + 1) * Size, out alongZ, out _, out _);
        ground = Tile(corner, alongX, alongZ, cover);
        return held;
    }

    private static TileGround Tile(float corner, float alongX, float alongZ, GroundCover.Packed cover)
    {
        // Nothing grows or lies there, nor can: no grass and no patchiness to make some; nothing lying, no other plants.
        bool bare = ((cover.A >> 8) & 0xFFFF) == 0 && cover.B == 0 && cover.C == 0;
        var slope = new Vector2(alongX - corner, alongZ - corner) / ILawnLand.GrassTileSize;
        return new TileGround(corner, slope, new PackedCover(cover.A, cover.B, cover.C, cover.D), bare);
    }
}
