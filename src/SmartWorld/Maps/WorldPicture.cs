using System.Numerics;
using SmartEngine;
using SmartWorld.Biomes;

namespace SmartWorld.Maps;

/// <summary>
/// A picture of a piece of a world from straight above, as a map maker would draw it: each kind
/// of country in its colour, the relief shaded as if lit from the north-west, water over it. For
/// looking at what a seed gives without walking it.
/// </summary>
public static class WorldPicture
{
    /// <summary>Points along the side of the squares a picture is filled in - on every processor at once, which a map allows: each point of it stands on its own.</summary>
    private const int Strip = 64;

    /// <summary>Draws a square of a world.</summary>
    /// <param name="map">The world.</param>
    /// <param name="middle">The middle of the square (x, z; m).</param>
    /// <param name="span">The length of its side (m).</param>
    /// <param name="pixels">The side of the picture, in dots.</param>
    /// <returns>The picture, row by row from the north, four bytes a dot: red, green, blue, 255.</returns>
    public static byte[] Draw(IWorldMap map, Vector2 middle, float span, int pixels)
    {
        // (One point more all round than the picture has dots: the slope at a dot is read off its neighbours.)
        var tile = new WorldTile(pixels + 2) { Spacing = span / pixels };
        tile.Origin = middle - new Vector2(0.5f * span) - new Vector2(tile.Spacing);
        int rows = tile.Across;
        Parallel.For(0, (rows + Strip - 1) / Strip, () => new WorldTile(Strip), (strip, _, piece) =>
        {
            for (int across = 0; across < rows; across += Strip)
            {
                piece.Spacing = tile.Spacing;
                piece.Origin = tile.Spot(across, strip * Strip);
                map.Fill(piece);
                for (int z = 0; z < Strip && strip * Strip + z < rows; z++)
                {
                    for (int x = 0; x < Strip && across + x < rows; x++)
                    {
                        int from = x + z * Strip, to = across + x + (strip * Strip + z) * rows;
                        (tile.Height[to], tile.Water[to], tile.Biome[to], tile.Other[to], tile.OtherShare[to]) =
                            (piece.Height[from], piece.Water[from], piece.Biome[from], piece.Other[from], piece.OtherShare[from]);
                    }
                }
            }

            return piece;
        }, _ => { });

        byte[] rgba = new byte[pixels * pixels * 4];
        Vector3 toSun = Vector3.Normalize(new Vector3(-0.6f, 0.62f, -0.5f));
        float steep = span > 3000f ? 3.5f : 1.6f;   // (relief is drawn stronger on a map of a wide country, as map makers do)
        for (int z = 0; z < pixels; z++)
        {
            for (int x = 0; x < pixels; x++)
            {
                int at = (x + 1) + (z + 1) * rows;
                float east = tile.Height[at + 1] - tile.Height[at - 1], south = tile.Height[at + rows] - tile.Height[at - rows];
                Vector3 normal = Vector3.Normalize(new Vector3(-east * steep, 2f * tile.Spacing, -south * steep));
                float light = 0.35f + 0.75f * MathF.Max(Vector3.Dot(normal, toSun), 0f);
                Vector3 colour = Vector3.Lerp(Biome.All[tile.Biome[at]].Colour, Biome.All[tile.Other[at]].Colour, tile.OtherShare[at] / 254f) * light;
                if (tile.Water[at] > tile.Height[at])
                {
                    float deep = tile.Water[at] - tile.Height[at];
                    bool sea = tile.Water[at] <= 0.001f && tile.Height[at] < 0f;
                    Vector3 water = sea ? Vector3.Lerp(new(0.10f, 0.30f, 0.42f), new(0.02f, 0.07f, 0.20f), Math.Clamp(deep / 30f, 0f, 1f)) : new Vector3(0.10f, 0.33f, 0.62f);
                    colour = Vector3.Lerp(colour, water, sea ? Math.Clamp(0.55f + deep / 6f, 0f, 1f) : 0.92f);
                }

                Dot(rgba, (x + z * pixels) * 4, colour, 1f);
            }
        }

        if (map is BiomeMap land && tile.Spacing >= 6f)
        {
            Rivers(land, rgba, middle - new Vector2(0.5f * span), tile.Spacing, pixels);
        }

        return rgba;
    }

    /// <summary>Draws a square of a world and writes it to a PNG file.</summary>
    public static void Save(string path, IWorldMap map, Vector2 middle, float span, int pixels) =>
        PngWriter.WriteRgba(path, Draw(map, middle, span, pixels), pixels, pixels);

    /// <summary>On a map of a wide country a river is narrower than a dot of the picture: it is drawn in, from point to point of its way down.</summary>
    private static void Rivers(BiomeMap map, byte[] rgba, Vector2 corner, float spacing, int pixels)
    {
        (int i0, int j0) = map.RiverPointNear(corner);
        (int i1, int j1) = map.RiverPointNear(corner + new Vector2(spacing * pixels));
        var blue = new Vector3(0.10f, 0.33f, 0.62f);
        for (int j = j0 - 2; j <= j1 + 2; j++)
        {
            for (int i = i0 - 2; i <= i1 + 2; i++)
            {
                RiverPoint from = map.RiverPoint(i, j);
                if (from.HalfWidth <= 0f || !from.GoesOn)
                {
                    continue;
                }

                (int toI, int toJ) = map.Downhill(i, j);
                Vector2 a = (from.Spot - corner) / spacing, b = (map.RiverPoint(toI, toJ).Spot - corner) / spacing;
                int steps = (int)(2f * Vector2.Distance(a, b)) + 1;
                float strong = 0.5f * Math.Clamp(0.25f + from.HalfWidth / 9f, 0f, 0.85f);
                for (int n = 0; n <= steps; n++)
                {
                    Vector2 at = Vector2.Lerp(a, b, n / (float)steps);
                    int x = (int)at.X, z = (int)at.Y;
                    if (x >= 0 && z >= 0 && x < pixels && z < pixels)
                    {
                        Dot(rgba, (x + z * pixels) * 4, blue, strong);
                    }
                }
            }
        }
    }

    /// <summary>Puts a colour (linear) on a dot, over what is there, as strongly as told.</summary>
    private static void Dot(byte[] rgba, int at, Vector3 colour, float strong)
    {
        rgba[at] = (byte)(rgba[at] + (Shown(colour.X) - rgba[at]) * strong);
        rgba[at + 1] = (byte)(rgba[at + 1] + (Shown(colour.Y) - rgba[at + 1]) * strong);
        rgba[at + 2] = (byte)(rgba[at + 2] + (Shown(colour.Z) - rgba[at + 2]) * strong);
        rgba[at + 3] = 255;
    }

    private static byte Shown(float light) => (byte)Math.Clamp((int)(255f * MathF.Pow(Math.Clamp(light, 0f, 1f), 1f / 2.2f) + 0.5f), 0, 255);
}
