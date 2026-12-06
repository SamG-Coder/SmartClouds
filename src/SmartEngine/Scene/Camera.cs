using System.Numerics;

namespace SmartEngine.Scene;

/// <summary>
/// Free camera. World space is right-handed, +Y up, units are metres.
/// Yaw 0 looks down -Z (north) and increases towards +X (east); pitch is positive looking up.
/// </summary>
public sealed class Camera
{
    private const float DegreesToRadians = MathF.PI / 180f;

    /// <summary>Eye position; the default is a standing person's eye height.</summary>
    public Vector3 Position { get; set; } = new(0f, 1.7f, 0f);

    /// <summary>Radians.</summary>
    public float Yaw { get; set; }

    /// <summary>Radians.</summary>
    public float Pitch { get; set; }

    /// <summary>Vertical field of view in radians. The default matches a phone's wide lens.</summary>
    public float FovY { get; set; } = 70f * DegreesToRadians;

    /// <summary>Multiplier applied to scene radiance before tone mapping.</summary>
    public float Exposure { get; set; } = 1f;

    public Vector3 Forward => new(
        MathF.Sin(Yaw) * MathF.Cos(Pitch),
        MathF.Sin(Pitch),
        -MathF.Cos(Yaw) * MathF.Cos(Pitch));

    /// <summary>Always level, and well defined even when looking straight up or down.</summary>
    public Vector3 Right => new(MathF.Cos(Yaw), 0f, MathF.Sin(Yaw));

    public Vector3 Up => Vector3.Cross(Right, Forward);
}
