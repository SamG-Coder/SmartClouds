namespace SmartClouds.Rendering;

/// <summary>How the main cloud layer is rendered.</summary>
internal enum RenderQuality
{
    /// <summary>One ray-march per pixel; multiple scattering is approximated by a formula. No noise, no history.</summary>
    Fast,

    /// <summary>
    /// Light is followed through many bounces inside the clouds and the result is averaged over
    /// frames. Uses hardware ray queries to skip empty sky. Needs a GPU with ray-tracing support.
    /// </summary>
    PathTraced,
}
