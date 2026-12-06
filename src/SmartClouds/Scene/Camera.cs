using System.Numerics;

namespace SmartClouds.Scene;

/// <summary>
/// Free camera. World space is right-handed, +Y up, units are metres.
/// Yaw 0 looks down -Z (north) and increases towards +X (east); pitch is positive looking up.
/// </summary>
internal sealed class Camera
{
    private const float DegreesToRadians = MathF.PI / 180f;

    public Vector3 Position { get; set; } = new(0f, 2f, 0f);

    /// <summary>Radians.</summary>
    public float Yaw { get; set; } = -20f * DegreesToRadians;

    /// <summary>Radians.</summary>
    public float Pitch { get; set; } = 42f * DegreesToRadians;

    /// <summary>Vertical field of view in radians. The default matches a phone's wide lens.</summary>
    public float FovY { get; set; } = 70f * DegreesToRadians;

    /// <summary>Multiplier applied to scene radiance before tone mapping.</summary>
    public float Exposure { get; set; } = 0.30f;

    public Vector3 Forward => new(
        MathF.Sin(Yaw) * MathF.Cos(Pitch),
        MathF.Sin(Pitch),
        -MathF.Cos(Yaw) * MathF.Cos(Pitch));

    public Vector3 Right => Vector3.Normalize(Vector3.Cross(Forward, Vector3.UnitY));

    public Vector3 Up => Vector3.Cross(Right, Forward);
}
