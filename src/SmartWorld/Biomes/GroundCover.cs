namespace SmartWorld.Biomes;

/// <summary>Kinds of bare ground, where it shows between whatever grows or lies on it.</summary>
public enum Soil : byte
{
    /// <summary>Dark crumbly earth, as under a lawn.</summary>
    Loam,

    /// <summary>Pale sandy clay baked into a crust, as where a dry lawn has worn through.</summary>
    Crust,

    /// <summary>Grey sandy soil, loose and fine, with bits of bark and grit in it.</summary>
    SandySoil,

    /// <summary>Clean pale sand, as on a beach or where turf has gone.</summary>
    Sand,

    /// <summary>Bare rock and scree.</summary>
    Stone,

    /// <summary>Snow and ice.</summary>
    Snow,
}

/// <summary>What the bare ground is: one kind of soil, or two mixed, and how cracked its crust is.</summary>
/// <param name="Main">The kind most of it is.</param>
/// <param name="Other">The kind some of it is.</param>
/// <param name="OtherShare">How much of it is <paramref name="Other"/>, 0 to 0.5.</param>
/// <param name="Cracks">How cracked it is where it has dried to a crust, 0 to 1.</param>
public readonly record struct SoilCover(Soil Main, Soil Other = Soil.Loam, float OtherShare = 0f, float Cracks = 0f)
{
    private const int Kinds = (int)Soil.Snow + 1;

    /// <summary>Some of one and the rest of another: the two kinds that most of both are, and how much of the second.</summary>
    public static SoilCover Mix(in SoilCover from, in SoilCover to, float share)
    {
        Span<float> amount = stackalloc float[Kinds];
        amount[(int)from.Main] += (1f - from.OtherShare) * (1f - share);
        amount[(int)from.Other] += from.OtherShare * (1f - share);
        amount[(int)to.Main] += (1f - to.OtherShare) * share;
        amount[(int)to.Other] += to.OtherShare * share;

        int first = 0, second = 1;
        if (amount[second] > amount[first])
        {
            (first, second) = (second, first);
        }

        for (int kind = 2; kind < Kinds; kind++)
        {
            if (amount[kind] > amount[first])
            {
                (second, first) = (first, kind);
            }
            else if (amount[kind] > amount[second])
            {
                second = kind;
            }
        }

        float both = amount[first] + amount[second];
        float other = both > 0f ? amount[second] / both : 0f;
        return new SoilCover((Soil)first, (Soil)second, other, from.Cracks + (to.Cracks - from.Cracks) * share);
    }

    /// <summary>This soil, with so much of it given over to another kind.</summary>
    public SoilCover Giving(Soil to, float share) => Mix(this, new SoilCover(to, to, 0f, Cracks), share);
}

/// <summary>The grass: how much there is, how much of it is alive, how long it grows.</summary>
/// <param name="Living">Share of it that is alive, 0 to 1; the rest is dead and straw-coloured.</param>
/// <param name="Cover">Share of the ground with grass on it, 0 (bare) to 1.</param>
/// <param name="Patchiness">How unevenly both are spread: 0 the same everywhere, 1 lush patches next to dead ones.</param>
/// <param name="Height">How long a full-grown blade is (m).</param>
/// <param name="Tussocks">Clumps a hand or two across, standing out of the rest, 0 to 1.</param>
public readonly record struct GrassCover(float Living, float Cover, float Patchiness, float Height, float Tussocks = 0f);

/// <summary>What lies on the ground, dead or never alive.</summary>
/// <param name="Thatch">Dead grass, 0 to 1 (a thick mat).</param>
/// <param name="Leaves">Fallen leaves, 0 to 1.</param>
/// <param name="Mulch">Chips of bark and bits of twig, 0 to 1 (covering the ground).</param>
/// <param name="Gravel">Small stones, a few millimetres to a centimetre or two, 0 to 1.</param>
/// <param name="Stones">Stones of a few centimetres, 0 to 1.</param>
public readonly record struct LitterCover(float Thatch = 0f, float Leaves = 0f, float Mulch = 0f, float Gravel = 0f, float Stones = 0f);

/// <summary>Plants other than grass.</summary>
/// <param name="Weeds">Rosettes of broad leaves pressed to the ground, 0 to 1.</param>
/// <param name="Creepers">A low mat of small leaves on creeping stems, flowering, 0 to 1 (covering the ground).</param>
public readonly record struct HerbCover(float Weeds = 0f, float Creepers = 0f);

/// <summary>
/// What covers the ground at a spot, as whoever grows the plants on it needs to know - sorted
/// into the bare ground (<see cref="SoilCover"/>), the grass (<see cref="GrassCover"/>), what lies
/// on it (<see cref="LitterCover"/>) and the other plants (<see cref="HerbCover"/>). Every biome
/// has one (<see cref="Biome.Ground"/>); a spot's is its biomes' mixed, then changed by the patches
/// of different ground any country has, and by what is there: water near, a steep slope, a river
/// over it (<see cref="GroundCovers"/>).
/// </summary>
public readonly record struct GroundCover(SoilCover Soil, GrassCover Grass, LitterCover Litter, HerbCover Herbs)
{
    /// <summary>The longest grass that can be told (m): the most a <see cref="GrassCover.Height"/> is packed as.</summary>
    public const float TallestGrass = 0.4f;

    /// <summary>Nothing growing, nothing lying: bare ground of a kind.</summary>
    public static GroundCover Bare(Soil soil) => new(new SoilCover(soil, soil), new GrassCover(0f, 0f, 0f, 0.05f), default, default);

    /// <summary>Some of one and the rest of another.</summary>
    public static GroundCover Mix(in GroundCover from, in GroundCover to, float share)
    {
        GrassCover g = from.Grass, h = to.Grass;
        LitterCover l = from.Litter, m = to.Litter;
        return new GroundCover(
            SoilCover.Mix(from.Soil, to.Soil, share),
            new GrassCover(Lerp(g.Living, h.Living, share), Lerp(g.Cover, h.Cover, share), Lerp(g.Patchiness, h.Patchiness, share),
                Lerp(g.Height, h.Height, share), Lerp(g.Tussocks, h.Tussocks, share)),
            new LitterCover(Lerp(l.Thatch, m.Thatch, share), Lerp(l.Leaves, m.Leaves, share), Lerp(l.Mulch, m.Mulch, share),
                Lerp(l.Gravel, m.Gravel, share), Lerp(l.Stones, m.Stones, share)),
            new HerbCover(Lerp(from.Herbs.Weeds, to.Herbs.Weeds, share), Lerp(from.Herbs.Creepers, to.Herbs.Creepers, share)));
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>
    /// The sixteen numbers as sixteen bytes, four to a whole number - this is how a map of the ground
    /// hands them on to whoever draws it (the lawn reads them back: Lawn/LawnLand.cs, include/land.glsl):
    /// <list type="number">
    /// <item>grass: living, cover, patchiness, height (as a share of <see cref="TallestGrass"/>);</item>
    /// <item>grass: tussocks; litter: thatch, leaves, mulch;</item>
    /// <item>litter: gravel, stones; herbs: weeds, creepers;</item>
    /// <item>soil: the main kind and the other (as their numbers), how much of the other, cracks.</item>
    /// </list>
    /// </summary>
    public Packed Pack() => new(
        Bytes(Grass.Living, Grass.Cover, Grass.Patchiness, Grass.Height / TallestGrass),
        Bytes(Grass.Tussocks, Litter.Thatch, Litter.Leaves, Litter.Mulch),
        Bytes(Litter.Gravel, Litter.Stones, Herbs.Weeds, Herbs.Creepers),
        (uint)Soil.Main | (uint)Soil.Other << 8 | Byte(Soil.OtherShare) << 16 | Byte(Soil.Cracks) << 24);

    /// <summary>A cover as four whole numbers (<see cref="Pack"/>).</summary>
    public readonly record struct Packed(uint A, uint B, uint C, uint D);

    private static uint Bytes(float a, float b, float c, float d) => Byte(a) | Byte(b) << 8 | Byte(c) << 16 | Byte(d) << 24;

    private static uint Byte(float share) => (uint)Math.Clamp((int)(share * 255f + 0.5f), 0, 255);
}
