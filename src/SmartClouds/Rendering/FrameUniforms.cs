using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartClouds.Rendering;

/// <summary>
/// How a frame relates to the one before it: the second half of the <c>FrameUniforms</c> block in
/// <c>Shaders/include/frame.glsl</c>. The path-traced renderer uses it to find where each pixel's
/// cloud was on screen a frame ago, so that it can keep averaging instead of starting from noise.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TemporalUniforms
{
    /// <summary>The previous frame's <see cref="SceneUniforms.CameraPosition"/>.</summary>
    public Vector4 PreviousCameraPosition;

    /// <summary>The previous frame's <see cref="SceneUniforms.CameraRight"/>.</summary>
    public Vector4 PreviousCameraRight;

    /// <summary>The previous frame's <see cref="SceneUniforms.CameraUp"/>.</summary>
    public Vector4 PreviousCameraUp;

    /// <summary>The previous frame's <see cref="SceneUniforms.CameraForward"/>.</summary>
    public Vector4 PreviousCameraForward;

    /// <summary>xyz = how far the clouds have moved since the previous frame (m).</summary>
    public Vector4 CloudMotion;

    /// <summary>x = weight of this frame in the accumulated image (1 = no usable history), y = frame number.</summary>
    public Vector4 Temporal;
}

/// <summary>
/// The whole per-frame uniform block (set 0, binding 0), shared by every shader.
/// Mirrors <c>Shaders/include/frame.glsl</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FrameUniforms
{
    public SceneUniforms Scene;
    public TemporalUniforms Temporal;
}
