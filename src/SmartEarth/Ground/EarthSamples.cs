using System.Numerics;

namespace SmartEarth.Ground;

/// <summary>Ground worked in ways that show what worked ground looks like: for stills, and for trying things out on.</summary>
public static class EarthSamples
{
    /// <summary>
    /// A garden someone has been busy in, all of it within a few metres south of the origin: a bed
    /// raked out of the lawn, a hole with what came out of it heaped beside, a heap of topsoil, a
    /// heap of the gravelly earth from underneath that has been half raked out, and a patch dug over.
    /// </summary>
    public static Earth Garden()
    {
        var earth = new Earth();

        // The raked bed: three metres by two, gone over until the lawn is off.
        for (int pass = 0; pass < 3; pass++)
        {
            for (float z = 2.2f; z <= 3.8f; z += 0.2f)
            {
                for (float x = -1.3f; x <= 1.3f; x += 0.2f)
                {
                    earth.Rake(new Vector2(x, z));
                }
            }
        }

        // The hole, deep enough to be through the topsoil, and what came out of it beside it.
        Spoil spoil = default;
        Vector2 hole = new(-3.1f, 3.0f);
        for (int spadeful = 0; spadeful < 14; spadeful++)
        {
            float turn = spadeful * 2.4f;
            spoil += earth.Dig(hole + 0.07f * new Vector2(MathF.Cos(turn), MathF.Sin(turn)));
        }

        earth.Drop(hole + new Vector2(-0.95f, 0.25f), spoil.Topsoil, Soil.Topsoil);
        earth.Drop(hole + new Vector2(-0.80f, 0.15f), spoil.Gravel, Soil.Gravel);

        // A heap of topsoil, tipped out a barrow at a time.
        for (int barrow = 0; barrow < 4; barrow++)
        {
            earth.Drop(new Vector2(3.4f + 0.12f * barrow, 3.0f - 0.05f * barrow), 22f, Soil.Topsoil);
        }

        // Gravelly earth tipped out and half raked flat.
        Vector2 gravel = new(3.0f, 5.3f);
        earth.Drop(gravel, 45f, Soil.Gravel);
        for (int pull = 0; pull < 14; pull++)
        {
            earth.Rake(gravel + new Vector2(0.25f + 0.04f * pull, 0.1f * MathF.Sin(pull)));
        }

        // A patch dug over: every spadeful lifted and dropped back where it came from.
        for (float z = 5.0f; z <= 6.4f; z += 0.28f)
        {
            for (float x = -1.0f; x <= 1.0f; x += 0.28f)
            {
                Vector2 spot = new(x + 0.11f * MathF.Sin(z * 9f + x * 5f), z + 0.11f * MathF.Cos(x * 7f - z * 3f));
                Spoil lifted = earth.Dig(spot, depth: 0.09f);
                earth.Drop(spot + new Vector2(0.06f, -0.04f), lifted.Topsoil, Soil.Topsoil);
                earth.Drop(spot + new Vector2(0.06f, -0.04f), lifted.Gravel, Soil.Gravel);
            }
        }

        return earth;
    }
}
