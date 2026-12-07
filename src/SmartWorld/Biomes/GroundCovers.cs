using System.Numerics;
using SmartWorld.Generation;

namespace SmartWorld.Biomes;

/// <summary>
/// How much of a kind of country lies in patches of different ground, and what the bare ground of
/// its worn patches is. No country is the same from one step to the next: the ground photographs
/// go from green lawn to crust, to sand with tussocks, to leaves under a tree, to gravel, within a
/// few metres. Each kind of patch is a share of the ground, lying where a field of its own puts it.
/// </summary>
/// <param name="Worn">Share of the ground worn down to bare soil: little grass, less thatch.</param>
/// <param name="WornTo">The soil those patches show.</param>
/// <param name="Shaded">Share under trees: fallen leaves and bits of bark, greener and thinner grass, creepers.</param>
/// <param name="Damp">Share in damp hollows: lush grass, creepers, weeds, little dead grass.</param>
/// <param name="Stony">Share where stones come through: gravel and stones, less of everything else.</param>
public readonly record struct GroundPatches(float Worn = 0f, Soil WornTo = Soil.Crust, float Shaded = 0f, float Damp = 0f, float Stony = 0f);

/// <summary>
/// What covers the ground at any spot: its biomes' covers mixed, then made patchy (<see cref="GroundPatches"/>),
/// then changed by the place - greener near water, barer and stonier on a steep slope, bare under
/// water. A layer of its own: it reads only the biomes and the lie of the land, and the same spot
/// always gives the same answer.
/// </summary>
public sealed class GroundCovers(int seed)
{
    /// <summary>The size (m) of the patches of each kind: the widths they come in.</summary>
    private const float WornSize = 7f, ShadedSize = 22f, DampSize = 12f, StonySize = 4.5f;

    /// <summary>How soft a patch's edge is, in the field that places it.</summary>
    private const float Edge = 0.13f;

    private readonly uint _seed = Noise.Hash(seed, 0x6C0B, 0x85EBCA6Bu);

    /// <param name="spot">Where (x, z; m).</param>
    /// <param name="main">The biome most of the country is.</param>
    /// <param name="other">The biome it is passing into.</param>
    /// <param name="otherShare">How much of it is the second, 0 to 0.5.</param>
    /// <param name="wet">How near water, 0 to 1.</param>
    /// <param name="steep">How steep the ground is: rise over run.</param>
    /// <param name="depth">How deep water stands on it (m).</param>
    /// <param name="spacing">How far apart the spots asked about are (m): patches much smaller than that are taken as their average, not as wherever one happens to fall.</param>
    public GroundCover At(Vector2 spot, Biome main, Biome other, float otherShare, float wet, float steep, float depth, float spacing = 0f)
    {
        GroundCover cover = GroundCover.Mix(main.Ground, other.Ground, otherShare);
        cover = Patchy(cover, spot, main.Patches, 1f - otherShare, spacing);
        if (otherShare > 0.02f)
        {
            cover = Patchy(cover, spot, other.Patches, otherShare, spacing);
        }

        return Placed(cover, wet, steep, depth);
    }

    /// <summary>The patches a country has, where they fall at a spot.</summary>
    private GroundCover Patchy(GroundCover cover, Vector2 spot, in GroundPatches patches, float weight, float spacing)
    {
        float worn = weight * In(spot, WornSize, patches.Worn, 0xE1u, spacing);
        float shaded = weight * In(spot, ShadedSize, patches.Shaded, 0xE2u, spacing);
        float damp = weight * In(spot, DampSize, patches.Damp, 0xE3u, spacing);
        float stony = weight * In(spot, StonySize, patches.Stony, 0xE4u, spacing);
        GrassCover grass = cover.Grass;
        LitterCover litter = cover.Litter;
        HerbCover herbs = cover.Herbs;
        SoilCover soil = cover.Soil;

        if (worn > 0f)
        {
            grass = grass with { Cover = grass.Cover * (1f - 0.65f * worn), Living = grass.Living * (1f - 0.35f * worn) };
            litter = litter with { Thatch = litter.Thatch * (1f - 0.55f * worn), Gravel = litter.Gravel + 0.2f * worn * (patches.WornTo is Soil.Crust or Soil.SandySoil ? 1f : 0f) };
            herbs = herbs with { Creepers = herbs.Creepers * (1f - worn) };
            soil = soil.Giving(patches.WornTo, 0.85f * worn);
        }

        if (shaded > 0f)
        {
            grass = grass with { Cover = grass.Cover * (1f - 0.6f * shaded), Height = grass.Height * (1f - 0.3f * shaded), Living = MathF.Min(grass.Living + 0.25f * shaded, 1f) };
            litter = litter with { Leaves = MathF.Max(litter.Leaves, 0.8f * shaded), Mulch = MathF.Max(litter.Mulch, 0.3f * shaded), Thatch = litter.Thatch * (1f - 0.4f * shaded) };
            herbs = herbs with { Creepers = MathF.Max(herbs.Creepers, 0.35f * shaded) };
            soil = soil.Giving(Soil.Loam, 0.5f * shaded);
        }

        if (damp > 0f)
        {
            grass = grass with { Cover = MathF.Min(grass.Cover + 0.25f * damp, 1f), Living = MathF.Min(grass.Living + 0.35f * damp, 1f) };
            litter = litter with { Thatch = litter.Thatch * (1f - 0.45f * damp) };
            herbs = herbs with { Weeds = MathF.Min(herbs.Weeds + 0.3f * damp, 1f), Creepers = MathF.Max(herbs.Creepers, 0.65f * damp) };
            soil = soil.Giving(Soil.Loam, 0.6f * damp);
        }

        if (stony > 0f)
        {
            grass = grass with { Cover = grass.Cover * (1f - 0.5f * stony) };
            litter = litter with { Gravel = MathF.Max(litter.Gravel, 0.8f * stony), Stones = MathF.Max(litter.Stones, 0.45f * stony), Thatch = litter.Thatch * (1f - 0.3f * stony) };
            soil = soil.Giving(soil.Main is Soil.Loam ? Soil.SandySoil : soil.Main, 0.5f * stony);
        }

        return new GroundCover(soil, grass, litter, herbs);
    }

    /// <summary>How much a spot is in a patch of a kind that covers so much of the ground, 0 to 1.</summary>
    private float In(Vector2 spot, float size, float share, uint salt, float spacing)
    {
        if (share <= 0f)
        {
            return 0f;
        }

        // Seen from far enough that a patch is smaller than the spots are apart, only how much of the ground they cover counts.
        float averaged = Smooth(0.2f * size, 0.8f * size, spacing);
        if (averaged >= 1f)
        {
            return share;
        }

        // The field is about evenly spread a quarter either side of nothing: so much of it lies above this.
        // Its shapes are pushed about by another, so that no patch is a round blob.
        float above = 0.7f * (0.5f - share);
        Vector2 pushed = spot + 0.45f * size * new Vector2(
            Noise.Layered(spot.X, spot.Y, 1.3f * size, 2, _seed ^ salt ^ 0x51u),
            Noise.Layered(spot.X + 311f, spot.Y - 173f, 1.3f * size, 2, _seed ^ salt ^ 0x52u));
        float field = Noise.Layered(pushed.X, pushed.Y, size, 4, _seed ^ salt);
        float here = Smooth(above - Edge, above + Edge, field);
        return here + (share - here) * averaged;
    }

    /// <summary>What the place does to the ground: water near, a steep slope, water over it.</summary>
    private static GroundCover Placed(GroundCover cover, float wet, float steep, float depth)
    {
        GrassCover grass = cover.Grass;
        LitterCover litter = cover.Litter;
        HerbCover herbs = cover.Herbs;
        SoilCover soil = cover.Soil;

        // Near water the grass is greener and grows more thickly, less of it lies dead, and the ground does not dry to a cracked crust.
        if (wet > 0f)
        {
            grass = grass with { Living = MathF.Min(grass.Living + 0.35f * wet, 1f), Cover = MathF.Min(grass.Cover + 0.15f * wet * grass.Cover, 1f) };
            litter = litter with { Thatch = MathF.Max(litter.Thatch - 0.35f * wet, 0f) };
            herbs = herbs with { Creepers = MathF.Min(herbs.Creepers + 0.3f * wet, 1f) };
            soil = soil with { Cracks = soil.Cracks * (1f - wet) };
        }

        // On a steep slope the soil does not stay: rock shows, and less grows or lies on it.
        float bare = Smooth(0.7f, 1.25f, steep);
        if (bare > 0f)
        {
            grass = grass with { Cover = grass.Cover * (1f - 0.85f * bare) };
            litter = litter with { Thatch = litter.Thatch * (1f - 0.7f * bare), Leaves = litter.Leaves * (1f - bare), Mulch = litter.Mulch * (1f - bare), Stones = MathF.Max(litter.Stones, 0.4f * bare) };
            herbs = herbs with { Creepers = herbs.Creepers * (1f - bare) };
            soil = soil.Giving(Soil.Stone, bare);
        }

        // Under water nothing of it grows or lies but stones, and there is no crust.
        if (depth > 0.02f)
        {
            float under = Smooth(0.02f, 0.15f, depth);
            grass = grass with { Cover = grass.Cover * (1f - under), Patchiness = grass.Patchiness * (1f - under), Tussocks = grass.Tussocks * (1f - under) };
            litter = litter with { Thatch = litter.Thatch * (1f - under), Leaves = litter.Leaves * (1f - under), Mulch = litter.Mulch * (1f - under) };
            herbs = new HerbCover(herbs.Weeds * (1f - under), herbs.Creepers * (1f - under));
            soil = soil with { Cracks = soil.Cracks * (1f - under) };
        }

        return new GroundCover(soil, grass, litter, herbs);
    }

    private static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
