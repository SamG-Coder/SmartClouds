using System.Numerics;
using System.Runtime.InteropServices;
using SmartClouds.Clouds;
using SmartEngine.Scene;

namespace SmartClouds.Rendering;

/// <summary>
/// What the sky looks like right now: the first half of the <c>FrameUniforms</c> block in
/// <c>Shaders/include/frame.glsl</c> — keep both in sync, field for field. Only <see cref="Vector4"/>
/// fields are used so the C# layout and std140 agree without padding surprises.
/// <para>
/// Two frames with identical scene uniforms show exactly the same sky, which is how the renderer
/// knows it may keep refining the image instead of starting over (see <see cref="TemporalAccumulation"/>).
/// </para>
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SceneUniforms
{
    // ---- Camera ----

    /// <summary>xyz = position (m).</summary>
    public Vector4 CameraPosition;

    /// <summary>xyz = right, w = tan(fovY / 2) * aspect.</summary>
    public Vector4 CameraRight;

    /// <summary>xyz = up, w = tan(fovY / 2).</summary>
    public Vector4 CameraUp;

    /// <summary>xyz = forward.</summary>
    public Vector4 CameraForward;

    /// <summary>xy = size in pixels, zw = 1 / size.</summary>
    public Vector4 Resolution;

    /// <summary>x = simulation time (s).</summary>
    public Vector4 Timing;

    // ---- Sun ----

    /// <summary>xyz = unit vector towards the sun.</summary>
    public Vector4 SunDirection;

    /// <summary>rgb = sunlight above the atmosphere.</summary>
    public Vector4 SunIlluminance;

    // ---- Main cloud layer ----

    /// <summary>x = base altitude (m), y = top altitude (m), z = extinction at full density (1/m), w = erosion strength.</summary>
    public Vector4 CloudLayer;

    /// <summary>x = shape noise tile (m), y = detail noise tile (m), z = detail distortion (m).</summary>
    public Vector4 CloudNoise;

    /// <summary>xyz = offset of the shape noise (m).</summary>
    public Vector4 ShapeDrift;

    /// <summary>xyz = offset of the detail noise (m).</summary>
    public Vector4 DetailDrift;

    // ---- Weather map ----

    /// <summary>x = coverage, y = cloud type, z = map tile (m).</summary>
    public Vector4 Weather;

    /// <summary>xy = offset of coverage field A, zw = offset of coverage field B (in map tiles).</summary>
    public Vector4 CoverageDrift;

    // ---- High cloud layer ----

    /// <summary>x = altitude (m), y = cirrus amount, z = ripple amount, w = pattern tile (m).</summary>
    public Vector4 HighClouds;

    /// <summary>xy = offset of the high cloud pattern (m).</summary>
    public Vector4 HighDrift;

    // ---- Ground light maps ----

    /// <summary>xy = world position of the maps' centre (m), z = length of their side (m).</summary>
    public Vector4 GroundLight;

    /// <param name="groundLightCentre">World position (x, z) the ground light maps are centred on.</param>
    public static SceneUniforms Create(
        Camera camera, Sun sun, WeatherSystem weather, float simulationTime, uint width, uint height, Vector2 groundLightCentre)
    {
        CloudSettings clouds = weather.Settings;
        float tanHalfFov = MathF.Tan(camera.FovY * 0.5f);
        float aspect = (float)width / height;

        return new SceneUniforms
        {
            CameraPosition = new Vector4(camera.Position, 0f),
            CameraRight = new Vector4(camera.Right, tanHalfFov * aspect),
            CameraUp = new Vector4(camera.Up, tanHalfFov),
            CameraForward = new Vector4(camera.Forward, 0f),
            Resolution = new Vector4(width, height, 1f / width, 1f / height),
            Timing = new Vector4(simulationTime, 0f, 0f, 0f),

            SunDirection = new Vector4(sun.Direction, 0f),
            SunIlluminance = new Vector4(sun.Illuminance, 0f),

            CloudLayer = new Vector4(clouds.BaseAltitude, clouds.TopAltitude, clouds.Density, clouds.Erosion),
            CloudNoise = new Vector4(clouds.ShapeTile, clouds.DetailTile, clouds.DetailDistortion, 0f),
            ShapeDrift = new Vector4(weather.ShapeDrift, 0f),
            DetailDrift = new Vector4(weather.DetailDrift, 0f),

            Weather = new Vector4(clouds.Coverage, clouds.CloudType, clouds.WeatherTile, 0f),
            CoverageDrift = new Vector4(weather.CoverageDriftA, weather.CoverageDriftB.X, weather.CoverageDriftB.Y),

            HighClouds = new Vector4(clouds.HighAltitude, clouds.CirrusAmount, clouds.RippleAmount, clouds.HighTile),
            HighDrift = new Vector4(weather.HighDrift, 0f, 0f),

            GroundLight = new Vector4(groundLightCentre, Passes.GroundLightPass.AreaSize, 0f),
        };
    }

    /// <summary>True if both describe exactly the same sky, bit for bit.</summary>
    public static bool Identical(in SceneUniforms a, in SceneUniforms b)
    {
        ReadOnlySpan<byte> bytesA = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in a, 1));
        ReadOnlySpan<byte> bytesB = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in b, 1));
        return bytesA.SequenceEqual(bytesB);
    }
}
