using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartTrees.Rendering;

/// <summary>
/// The trees' shadow map: the depth of every tree near the camera as seen from the sun. The tree
/// shaders use it for the shade a tree casts on itself, and it is handed out for whatever lies on
/// the ground to be shaded by the trees.
/// <para>
/// It covers a square of ground of a fixed size around the camera, which moves with the camera
/// in whole texels so that shadow edges do not crawl.
/// </para>
/// </summary>
internal sealed class TreeShade : IDisposable
{
    public const Format DepthFormat = Format.D32Sfloat;

    /// <summary>Width and height of the map in texels.</summary>
    public const uint MapSize = 4096;

    /// <summary>Trees whose foot is within this distance of the camera (m) cast shadows.</summary>
    public const float Range = 34f;

    /// <summary>Space (m) left in front of and behind the trees along the sun's direction.</summary>
    private const float DepthMargin = 2f;

    /// <summary>Depth as seen from the sun. Ready for sampling once the frame's shadow pass has been recorded.</summary>
    public GpuImage Map { get; }

    /// <summary>World to the map's clip space, for the last <see cref="Fit"/>.</summary>
    public Matrix4x4 ViewProjection { get; private set; } = Matrix4x4.Identity;

    public TreeShade(VulkanContext ctx)
    {
        Map = new GpuImage(
            ctx, new Extent3D(MapSize, MapSize, 1), DepthFormat,
            ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.SampledBit);
    }

    /// <summary>Aims the map at the ground around a point, for a sun direction.</summary>
    /// <param name="reach">How far beyond <see cref="Range"/> a tree's crown can reach (m).</param>
    /// <param name="height">Height of the tallest tree (m).</param>
    /// <returns>False if the sun is down and there are no shadows to draw.</returns>
    public bool Fit(Vector3 around, Vector3 toSun, float reach, float height)
    {
        if (toSun.Y <= 0.02f)
        {
            ViewProjection = Matrix4x4.Identity;
            return false;
        }

        Vector3 up = MathF.Abs(toSun.Z) < 0.99f ? Vector3.UnitZ : Vector3.UnitX;
        Matrix4x4 view = Matrix4x4.CreateLookAt(toSun, Vector3.Zero, up);

        // The box that holds every tree that casts a shadow, seen from the sun.
        float half = Range + reach;
        Vector3 min = new(float.MaxValue);
        Vector3 max = new(float.MinValue);
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new(
                around.X + ((corner & 1) == 0 ? -half : half),
                (corner & 2) == 0 ? 0f : height,
                around.Z + ((corner & 4) == 0 ? -half : half));
            Vector3 seen = Vector3.Transform(point, view);
            min = Vector3.Min(min, seen);
            max = Vector3.Max(max, seen);
        }

        // A square whose size and position only take values on a grid (see the lawn's SunShadow).
        float size = MathF.Ceiling(MathF.Max(max.X - min.X, max.Y - min.Y) / 4f) * 4f;
        float texel = size / MapSize;
        float left = MathF.Floor(min.X / texel) * texel;
        float bottom = MathF.Floor(min.Y / texel) * texel;

        Matrix4x4 projection = Matrix4x4.CreateOrthographicOffCenter(
            left, left + size, bottom, bottom + size, -max.Z - DepthMargin, -min.Z + DepthMargin);
        ViewProjection = view * projection;
        return true;
    }

    public void Dispose() => Map.Dispose();
}
