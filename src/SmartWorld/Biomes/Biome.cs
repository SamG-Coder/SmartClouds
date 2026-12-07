using System.Numerics;

namespace SmartWorld.Biomes;

/// <summary>
/// A kind of country: what grows there, what the ground is like, how rough it lies. A biome is
/// data - a row in <see cref="All"/> - and a new one is one more row: where in the range of
/// climates it belongs, and what it is like. Nothing else in the world needs to know its name.
/// </summary>
/// <param name="Name">What it is called.</param>
/// <param name="Warmth">The mean temperatures it is found between (degrees C).</param>
/// <param name="Rain">The yearly rainfall it is found between (mm).</param>
/// <param name="Colour">Its colour on a map (linear red, green, blue).</param>
/// <param name="Rough">How far its ground rises and falls over a few tens of metres, besides the lie of the land (m).</param>
/// <param name="Lush">How much grows on it, 0 (bare) to 1 (thick): for whoever plants it.</param>
/// <param name="Ground">What covers its ground, near to: the soil where it is bare, the grass, what lies on it, other plants.</param>
/// <param name="Patches">How much of it lies in patches of different ground: worn, shaded, damp, stony.</param>
public sealed record Biome(string Name, Vector2 Warmth, Vector2 Rain, Vector3 Colour, float Rough, float Lush, GroundCover Ground, GroundPatches Patches)
{
    // What covers the ground in each. Grassland is the dry lawn of the first lawn photographs and
    // the couch grass of the later ones - green and dead in patches, with tussocks, worn through to
    // a pale crust where it is driest; woodland has the leaf litter, creepers and bark of the later
    // ones; the desert the crust, sand and gravel. The others are judged from those: wetter is
    // greener and longer, drier is more straw and more bare ground. Taiga, tundra, snow and rock
    // were not photographed.

    // ---- Where the climate decides (after Whittaker's diagram of the world's biomes: warmth one way, rain the other) ----
    public static Biome IceCap { get; } = new("Ice cap", new(-60f, -9f), new(0f, 9000f), new(0.80f, 0.84f, 0.88f), 0.5f, 0.0f,
        GroundCover.Bare(Soil.Snow), default);

    public static Biome Tundra { get; } = new("Tundra", new(-9f, -1f), new(0f, 9000f), new(0.42f, 0.42f, 0.30f), 0.9f, 0.25f,
        new(new SoilCover(Soil.Loam, Soil.Stone, 0.2f),
            new GrassCover(Living: 0.45f, Cover: 0.85f, Patchiness: 0.55f, Height: 0.035f, Tussocks: 0.15f),
            new LitterCover(Thatch: 0.65f, Gravel: 0.15f, Stones: 0.1f),
            new HerbCover(Weeds: 0.15f, Creepers: 0.2f)),
        new(Worn: 0.12f, WornTo: Soil.Stone, Damp: 0.2f, Stony: 0.2f));

    public static Biome Taiga { get; } = new("Taiga", new(-1f, 6f), new(300f, 9000f), new(0.10f, 0.22f, 0.13f), 1.4f, 0.8f,
        new(new SoilCover(Soil.Loam, Soil.SandySoil, 0.3f),
            new GrassCover(Living: 0.70f, Cover: 0.60f, Patchiness: 0.65f, Height: 0.07f),
            new LitterCover(Thatch: 0.7f, Leaves: 0.2f, Mulch: 0.25f),
            new HerbCover(Weeds: 0.3f, Creepers: 0.25f)),
        new(Worn: 0.1f, WornTo: Soil.SandySoil, Shaded: 0.5f, Damp: 0.15f));

    public static Biome ColdSteppe { get; } = new("Cold steppe", new(-1f, 9f), new(0f, 300f), new(0.48f, 0.42f, 0.27f), 0.8f, 0.3f,
        new(new SoilCover(Soil.Crust, Soil.SandySoil, 0.3f, Cracks: 0.5f),
            new GrassCover(Living: 0.30f, Cover: 0.55f, Patchiness: 0.5f, Height: 0.09f, Tussocks: 0.55f),
            new LitterCover(Thatch: 0.85f, Gravel: 0.2f, Stones: 0.08f),
            new HerbCover(Weeds: 0.15f)),
        new(Worn: 0.3f, WornTo: Soil.Crust, Stony: 0.2f));

    public static Biome Grassland { get; } = new("Grassland", new(6f, 21f), new(300f, 700f), new(0.34f, 0.42f, 0.14f), 1.0f, 0.55f,
        new(new SoilCover(Soil.Loam, Soil.Crust, 0.3f, Cracks: 0.3f),
            new GrassCover(Living: 0.58f, Cover: 0.80f, Patchiness: 0.8f, Height: 0.05f, Tussocks: 0.3f),
            new LitterCover(Thatch: 0.9f, Leaves: 0.04f),
            new HerbCover(Weeds: 0.45f, Creepers: 0.08f)),
        new(Worn: 0.2f, WornTo: Soil.Crust, Shaded: 0.08f, Damp: 0.12f, Stony: 0.06f));

    public static Biome Woodland { get; } = new("Woodland", new(6f, 21f), new(700f, 1500f), new(0.13f, 0.30f, 0.09f), 1.6f, 0.85f,
        new(new SoilCover(Soil.Loam, Soil.SandySoil, 0.2f),
            new GrassCover(Living: 0.85f, Cover: 0.85f, Patchiness: 0.55f, Height: 0.06f, Tussocks: 0.08f),
            new LitterCover(Thatch: 0.45f, Leaves: 0.35f, Mulch: 0.05f),
            new HerbCover(Weeds: 0.55f, Creepers: 0.2f)),
        new(Worn: 0.12f, WornTo: Soil.SandySoil, Shaded: 0.45f, Damp: 0.15f));

    public static Biome Rainforest { get; } = new("Temperate rainforest", new(6f, 21f), new(1500f, 9000f), new(0.05f, 0.21f, 0.10f), 1.8f, 1.0f,
        new(new SoilCover(Soil.Loam),
            new GrassCover(Living: 1.00f, Cover: 0.90f, Patchiness: 0.35f, Height: 0.14f),
            new LitterCover(Thatch: 0.25f, Leaves: 0.5f, Mulch: 0.15f),
            new HerbCover(Weeds: 0.75f, Creepers: 0.35f)),
        new(Shaded: 0.6f, Damp: 0.3f));

    public static Biome Desert { get; } = new("Desert", new(9f, 60f), new(0f, 300f), new(0.66f, 0.50f, 0.28f), 2.2f, 0.05f,
        new(new SoilCover(Soil.Crust, Soil.Sand, 0.35f, Cracks: 0.8f),
            new GrassCover(Living: 0.20f, Cover: 0.10f, Patchiness: 0.65f, Height: 0.05f, Tussocks: 0.2f),
            new LitterCover(Thatch: 0.25f, Gravel: 0.35f, Stones: 0.15f),
            new HerbCover(Weeds: 0.06f)),
        new(Worn: 0.5f, WornTo: Soil.Sand, Stony: 0.3f));

    public static Biome Savanna { get; } = new("Savanna", new(21f, 60f), new(300f, 1100f), new(0.52f, 0.46f, 0.17f), 0.9f, 0.4f,
        new(new SoilCover(Soil.Crust, Soil.Loam, 0.3f, Cracks: 0.5f),
            new GrassCover(Living: 0.30f, Cover: 0.75f, Patchiness: 0.55f, Height: 0.16f, Tussocks: 0.6f),
            new LitterCover(Thatch: 0.95f, Leaves: 0.05f, Gravel: 0.08f),
            new HerbCover(Weeds: 0.2f)),
        new(Worn: 0.25f, WornTo: Soil.Crust, Shaded: 0.12f, Stony: 0.1f));

    public static Biome Monsoon { get; } = new("Monsoon forest", new(21f, 60f), new(1100f, 2200f), new(0.17f, 0.34f, 0.07f), 1.5f, 0.9f,
        new(new SoilCover(Soil.Loam),
            new GrassCover(Living: 0.90f, Cover: 0.90f, Patchiness: 0.45f, Height: 0.12f),
            new LitterCover(Thatch: 0.35f, Leaves: 0.4f, Mulch: 0.1f),
            new HerbCover(Weeds: 0.7f, Creepers: 0.3f)),
        new(Shaded: 0.4f, Damp: 0.25f));

    public static Biome Jungle { get; } = new("Jungle", new(21f, 60f), new(2200f, 9000f), new(0.03f, 0.25f, 0.05f), 1.9f, 1.0f,
        new(new SoilCover(Soil.Loam),
            new GrassCover(Living: 1.00f, Cover: 1.00f, Patchiness: 0.3f, Height: 0.2f),
            new LitterCover(Thatch: 0.2f, Leaves: 0.5f, Mulch: 0.15f),
            new HerbCover(Weeds: 0.9f, Creepers: 0.4f)),
        new(Shaded: 0.6f, Damp: 0.3f));

    // ---- Where the ground decides, whatever the climate ----
    public static Biome Sea { get; } = new("Sea", default, default, new(0.03f, 0.10f, 0.22f), 0.3f, 0f,
        GroundCover.Bare(Soil.Sand), default);

    public static Biome Beach { get; } = new("Beach", default, default, new(0.70f, 0.62f, 0.42f), 0.25f, 0.05f,
        new(new SoilCover(Soil.Sand, Soil.Sand),
            new GrassCover(Living: 0.40f, Cover: 0.04f, Patchiness: 0.7f, Height: 0.06f, Tussocks: 0.3f),
            new LitterCover(Thatch: 0.06f, Gravel: 0.1f, Stones: 0.05f),
            new HerbCover(Weeds: 0.02f)),
        new(Worn: 0.6f, WornTo: Soil.Sand, Stony: 0.1f));

    public static Biome Marsh { get; } = new("Marsh", default, default, new(0.16f, 0.26f, 0.12f), 0.2f, 0.9f,
        new(new SoilCover(Soil.Loam),
            new GrassCover(Living: 1.00f, Cover: 1.00f, Patchiness: 0.35f, Height: 0.22f),
            new LitterCover(Thatch: 0.3f, Leaves: 0.1f),
            new HerbCover(Weeds: 0.8f, Creepers: 0.4f)),
        new(Damp: 0.6f));

    public static Biome Rock { get; } = new("Rock", default, default, new(0.33f, 0.31f, 0.29f), 3.5f, 0.05f,
        new(new SoilCover(Soil.Stone, Soil.SandySoil, 0.2f),
            new GrassCover(Living: 0.45f, Cover: 0.08f, Patchiness: 0.7f, Height: 0.04f, Tussocks: 0.2f),
            new LitterCover(Thatch: 0.1f, Gravel: 0.5f, Stones: 0.5f),
            new HerbCover(Weeds: 0.05f)),
        new(Worn: 0.3f, WornTo: Soil.Stone, Stony: 0.6f));

    public static Biome Snow { get; } = new("Snow", default, default, new(0.88f, 0.90f, 0.93f), 1.2f, 0f,
        GroundCover.Bare(Soil.Snow), default);

    /// <summary>The biomes the climate chooses between. One more row here is one more biome in every world.</summary>
    public static IReadOnlyList<Biome> Climatic { get; } =
        [IceCap, Tundra, Taiga, ColdSteppe, Grassland, Woodland, Rainforest, Desert, Savanna, Monsoon, Jungle];

    private static readonly Biome[] Every = [.. Climatic, Sea, Beach, Marsh, Rock, Snow];

    /// <summary>Every biome, climatic ones first: a biome's place here is the number it is known by in a world's data.</summary>
    public static IReadOnlyList<Biome> All => Every;

    /// <summary>The number a biome is known by.</summary>
    public byte Number => (byte)Array.IndexOf(Every, this);

    /// <summary>
    /// How well a climate suits the biome: 1 well inside its range of warmth and rain, falling
    /// away over a few degrees and a few hundred millimetres past its edges. Between two biomes
    /// both suit a little, and the country is some of each.
    /// </summary>
    public float Suits(float warmth, float rain)
    {
        const float Degrees = 2.5f;
        float warm = MathF.Min(warmth - Warmth.X, Warmth.Y - warmth) / Degrees;
        float margin = 60f + 0.12f * rain;   // (a hundred millimetres matters in a desert and not in a jungle)
        float wet = MathF.Min(rain - Rain.X, Rain.Y - rain) / margin;
        return Math.Clamp(0.5f + 0.5f * warm, 0f, 1f) * Math.Clamp(0.5f + 0.5f * wet, 0f, 1f);
    }
}

/// <summary>What grows at a spot: the biome that prevails, the one that comes next, and how much of the second there is.</summary>
/// <param name="Main">The biome most of the country there is.</param>
/// <param name="Other">The biome it is passing into - or the same, well inside one.</param>
/// <param name="OtherShare">How much of the country is the second, 0 to 0.5.</param>
public readonly record struct BiomeMix(Biome Main, Biome Other, float OtherShare)
{
    /// <summary>Something that every biome has a number for, as it is at this spot: the two weighed together.</summary>
    public float Mixed(Func<Biome, float> of) => of(Main) + (of(Other) - of(Main)) * OtherShare;

    public Vector3 Colour => Vector3.Lerp(Main.Colour, Other.Colour, OtherShare);

    /// <summary>The country a climate gives: the biome it suits best, and the next.</summary>
    public static BiomeMix For(float warmth, float rain)
    {
        Biome best = Biome.Grassland, next = Biome.Grassland;
        float bestSuits = -1f, nextSuits = -1f;
        foreach (Biome biome in Biome.Climatic)
        {
            float suits = biome.Suits(warmth, rain);
            if (suits > bestSuits)
            {
                (next, nextSuits) = (best, bestSuits);
                (best, bestSuits) = (biome, suits);
            }
            else if (suits > nextSuits)
            {
                (next, nextSuits) = (biome, suits);
            }
        }

        float share = nextSuits <= 0f ? 0f : nextSuits / (bestSuits + nextSuits);
        return new BiomeMix(best, share > 0f ? next : best, share);
    }

    /// <summary>The same country with so much of it given over to another biome: where the ground has its say.</summary>
    public BiomeMix Giving(Biome to, float share) =>
        share <= 0f ? this : share >= 0.5f ? new BiomeMix(to, Main, 1f - share) : new BiomeMix(Main, to, share);
}
