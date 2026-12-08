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

    /// <summary>
    /// How far the picture is moved on the screen this frame, in clip space (2 is the width or height
    /// of the screen; +y down): a fraction of a pixel, different each frame, for an upscaler that
    /// gathers detail across frames. Zero otherwise. The renderer sets it while it draws the scene and
    /// clears it after, so that whatever else asks the camera (the interface, aiming) sees it still.
    /// </summary>
    public Vector2 Jitter { get; set; }

    public Vector3 Forward => new(
        MathF.Sin(Yaw) * MathF.Cos(Pitch),
        MathF.Sin(Pitch),
        -MathF.Cos(Yaw) * MathF.Cos(Pitch));

    /// <summary>Always level, and well defined even when looking straight up or down.</summary>
    public Vector3 Right => new(MathF.Cos(Yaw), 0f, MathF.Sin(Yaw));

    public Vector3 Up => Vector3.Cross(Right, Forward);

    /// <summary>Nearest and furthest distance (m) the camera can see.</summary>
    public const float NearPlane = 0.02f;

    /// <inheritdoc cref="NearPlane"/>
    public const float FarPlane = 2000f;

    /// <summary>
    /// World space to Vulkan clip space (+Y down, depth 0 to 1). Every renderer that draws into the
    /// same depth buffer has to use this one matrix, or their depths would not agree.
    /// </summary>
    /// <param name="aspect">Width of the picture divided by its height.</param>
    public Matrix4x4 ViewProjection(float aspect) => View() * Projection(aspect);

    /// <summary>World space to the camera's view space (right-handed, looking down -Z).</summary>
    public Matrix4x4 View() => Matrix4x4.CreateLookAt(Position, Position + Forward, Up);

    /// <summary>The camera's view space to Vulkan clip space (+Y down, depth 0 to 1), moved by <see cref="Jitter"/>.</summary>
    public Matrix4x4 Projection(float aspect)
    {
        Matrix4x4 projection = Unjittered(aspect);

        // Clip x and y gain z times these, and w is -z: the picture moves by the jitter.
        projection.M31 = -Jitter.X;
        projection.M32 = -Jitter.Y;
        return projection;
    }

    /// <summary>The camera's view space to Vulkan clip space, without <see cref="Jitter"/>.</summary>
    public Matrix4x4 Unjittered(float aspect)
    {
        Matrix4x4 projection = Matrix4x4.CreatePerspectiveFieldOfView(FovY, aspect, NearPlane, FarPlane);
        projection.M22 = -projection.M22; // Vulkan's clip space has +Y pointing down
        return projection;
    }
}
