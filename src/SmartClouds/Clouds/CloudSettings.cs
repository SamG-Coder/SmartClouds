namespace SmartClouds.Clouds;

/// <summary>
/// The cloud state that is rendered right now. The weather-driven values are animated by
/// <see cref="WeatherSystem"/>; the rest describe the layers and the noise that shapes them.
/// Everything is uploaded each frame, so any change is visible immediately.
/// </summary>
internal sealed class CloudSettings
{
    // ---- Driven by the weather ------------------------------------------------------------

    /// <summary>Fraction of the sky covered by the main cloud layer, 0 (clear) to 1 (overcast).</summary>
    public float Coverage { get; set; }

    /// <summary>0 = thin flat sheets (altocumulus, stratocumulus), 1 = tall heaped cumulus.</summary>
    public float CloudType { get; set; }

    /// <summary>Extinction per metre where the cloud is fully dense. Higher = more opaque, darker cores.</summary>
    public float Density { get; set; }

    /// <summary>Wind speed at cloud level in metres per second.</summary>
    public float WindSpeed { get; set; }

    /// <summary>Direction the clouds travel towards, in radians (0 = +X / east, increasing towards +Z / south).</summary>
    public float WindDirection { get; set; }

    /// <summary>Amount of fibrous cirrus in the high layer, 0 to 1.</summary>
    public float CirrusAmount { get; set; }

    /// <summary>Amount of rippled cirrocumulus ("mackerel sky") in the high layer, 0 to 1.</summary>
    public float RippleAmount { get; set; }

    // ---- Main (volumetric) layer -----------------------------------------------------------

    /// <summary>Altitude of the cloud base in metres.</summary>
    public float BaseAltitude { get; set; } = 3000f;

    /// <summary>Highest altitude the tallest clouds can reach, in metres.</summary>
    public float TopAltitude { get; set; } = 4200f;

    /// <summary>World size of one repeat of the shape noise in metres. Sets the size of the cloud lumps.</summary>
    public float ShapeTile { get; set; } = 4200f;

    /// <summary>World size of one repeat of the detail noise in metres. Sets the size of the wisps and curdles.</summary>
    public float DetailTile { get; set; } = 600f;

    /// <summary>How strongly the detail noise folds and tears the cloud shapes: 0 = smooth blobs, 1 = shredded.</summary>
    public float Erosion { get; set; } = 0.5f;

    /// <summary>How far (metres) the detail lookup is swirled, which turns round blobs into ragged wisps.</summary>
    public float DetailDistortion { get; set; } = 60f;

    /// <summary>World size of one repeat of the weather map in metres.</summary>
    public float WeatherTile { get; set; } = 60000f;

    // ---- High (thin) layer -----------------------------------------------------------------

    /// <summary>Altitude of the cirrus sheet in metres.</summary>
    public float HighAltitude { get; set; } = 8500f;

    /// <summary>World size of one repeat of the high-cloud pattern in metres.</summary>
    public float HighTile { get; set; } = 90000f;
}
