using System.Numerics;

namespace SmartClouds.Scene;

/// <summary>
/// The sun, positioned from the time of day, the date and the observer's latitude.
/// World axes: +X east, +Y up, -Z north.
/// </summary>
internal sealed class Sun
{
    private const float DegreesToRadians = MathF.PI / 180f;

    /// <summary>Local solar time in hours, 0-24. 12 is solar noon.</summary>
    public float TimeOfDay { get; set; } = 13.2f;

    /// <summary>Observer latitude in degrees, negative in the southern hemisphere.</summary>
    public float Latitude { get; set; } = -36f;

    /// <summary>Day of the year, 1-365. Sets how high the sun climbs.</summary>
    public int DayOfYear { get; set; } = 340;

    /// <summary>Sunlight arriving at the top of the atmosphere (linear RGB, arbitrary units; see Camera.Exposure).</summary>
    public Vector3 Illuminance { get; set; } = new(20f);

    /// <summary>Unit vector pointing from the scene towards the sun.</summary>
    public Vector3 Direction
    {
        get
        {
            float declination = 23.44f * DegreesToRadians * MathF.Sin(2f * MathF.PI * (284 + DayOfYear) / 365f);
            float hourAngle = (TimeOfDay - 12f) * 15f * DegreesToRadians;
            float latitude = Latitude * DegreesToRadians;

            float east = -MathF.Cos(declination) * MathF.Sin(hourAngle);
            float north = MathF.Cos(latitude) * MathF.Sin(declination)
                        - MathF.Sin(latitude) * MathF.Cos(declination) * MathF.Cos(hourAngle);
            float up = MathF.Sin(latitude) * MathF.Sin(declination)
                     + MathF.Cos(latitude) * MathF.Cos(declination) * MathF.Cos(hourAngle);

            return Vector3.Normalize(new Vector3(east, up, -north));
        }
    }

    /// <summary>Moves the clock by a number of hours (may be negative), wrapping around midnight.</summary>
    public void AdvanceHours(float hours)
    {
        TimeOfDay = ((TimeOfDay + hours) % 24f + 24f) % 24f;
    }
}
