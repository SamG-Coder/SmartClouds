using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Scene;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// The shade of solid things for one frame, as a module that is lit by the sun needs it: the map,
/// and where a point of the world falls in it. Sampling is in <c>Shaders/shared/solid_shade.glsl</c>.
/// </summary>
/// <param name="Map">Depth of everything solid as the sun sees it (<see cref="SolidShadows.Map"/>).</param>
/// <param name="WorldToMap">World to the map's clip space.</param>
/// <param name="TexelSize">Metres of the world one texel of the map covers.</param>
/// <param name="Centre">Middle of the ground the map covers (x, z), in metres.</param>
/// <param name="Reach">How far from that middle it reaches (m): beyond, nothing is shaded.</param>
/// <param name="Cast">False if nothing casts any shade this frame (no sun, or nothing solid): the map is then not to be looked at.</param>
public readonly record struct SolidShade(GpuImage Map, Matrix4x4 WorldToMap, float TexelSize, Vector2 Centre, float Reach, bool Cast)
{
    /// <summary>For the shaders: x = 1 / the map's size in texels, y = metres a texel covers, z = the reach (m), w = 1 if anything is cast, else 0.</summary>
    public Vector4 Settings => new(1f / SolidShadows.MapSize, TexelSize, Reach, Cast ? 1f : 0f);

    /// <summary>For the shaders: xy = the middle of the ground the map covers (m).</summary>
    public Vector4 Middle => new(Centre, 0f, 0f);
}

/// <summary>
/// The shadows of solid things - walls, slabs, whatever a module builds - on everything else: one
/// picture of the scene taken from the sun each frame, in depth only. Whoever has something solid
/// draws it into the picture between <see cref="Begin"/> and <see cref="End"/>; whoever is lit by
/// the sun asks the picture whether the sun reaches a point (<see cref="SolidShade"/>).
/// <para>
/// The picture covers the ground round the camera, a little further ahead of it than behind, and
/// moves with it in whole texels, so that the edges of shadows do not crawl.
/// </para>
/// </summary>
public sealed unsafe class SolidShadows : IDisposable
{
    /// <summary>Width and height of the map in texels.</summary>
    public const uint MapSize = 4096;

    public const Format DepthFormat = Format.D32Sfloat;

    /// <summary>
    /// Depth added per unit of a surface's slope when drawing into the map, so that a surface does
    /// not shade itself where the map's texels cut across it: for the pipelines that draw into it.
    /// </summary>
    public const float DepthBiasSlope = 2f;

    /// <summary>How far from its middle the map reaches (m). A texel is twice this over <see cref="MapSize"/>: 3 cm.</summary>
    private const float Reach = 60f;

    /// <summary>How far ahead of the camera the middle lies, as a share of the reach.</summary>
    private const float Ahead = 0.45f;

    /// <summary>Room along the sun's rays, either side of the middle (m): enough for what is tall, and for a low sun.</summary>
    private const float Depth = 2f * Reach + 60f;

    /// <summary>Below this height of the sun (as the sine of its elevation) no shade is cast: there is next to no sunlight to keep off.</summary>
    private const float LowestSun = 0.03f;

    private readonly VulkanContext _ctx;

    /// <summary>The map: depth of everything solid as the sun sees it. Sample it with <see cref="SamplerSet.ShadowCompare"/>.</summary>
    public GpuImage Map { get; }

    public SolidShadows(VulkanContext ctx)
    {
        _ctx = ctx;
        Map = new GpuImage(
            ctx, new Extent3D(MapSize, MapSize, 1), DepthFormat,
            ImageUsageFlags.DepthStencilAttachmentBit | ImageUsageFlags.SampledBit);
    }

    /// <summary>
    /// Empties the map, fits it round the camera and starts drawing into it. Until <see cref="End"/>,
    /// draw whatever is solid with a depth-only pipeline and the returned <see cref="SolidShade.WorldToMap"/>.
    /// </summary>
    public SolidShade Begin(CommandBuffer cmd, Camera camera, Sun sun)
    {
        Vector3 toSun = sun.Direction;
        Vector2 ahead = new(camera.Forward.X, camera.Forward.Z);
        ahead = ahead.LengthSquared() > 1e-6f ? Vector2.Normalize(ahead) : Vector2.Zero;
        Vector2 centre = new Vector2(camera.Position.X, camera.Position.Z) + ahead * (Reach * Ahead);
        float texelSize = 2f * Reach / MapSize;

        Matrix4x4 worldToMap = Matrix4x4.Identity;
        bool sunUp = toSun.Y > LowestSun;
        if (sunUp)
        {
            // Look along the sunlight; any 'up' will do as long as it is fixed in the world and
            // not parallel to the light. A square whose position only takes values on the grid of
            // its own texels: as the camera moves, the map shifts by whole texels.
            Vector3 up = MathF.Abs(toSun.Z) < 0.99f ? Vector3.UnitZ : Vector3.UnitX;
            Matrix4x4 view = Matrix4x4.CreateLookAt(toSun, Vector3.Zero, up);
            Vector3 middle = Vector3.Transform(new Vector3(centre.X, 0f, centre.Y), view);
            float left = MathF.Floor((middle.X - Reach) / texelSize) * texelSize;
            float bottom = MathF.Floor((middle.Y - Reach) / texelSize) * texelSize;
            worldToMap = view * Matrix4x4.CreateOrthographicOffCenter(
                left, left + 2f * Reach, bottom, bottom + 2f * Reach, -middle.Z - Depth, -middle.Z + Depth);
        }

        Map.Transition(cmd, ImageLayout.DepthStencilAttachmentOptimal);
        SceneTarget.Begin(_ctx.Vk, cmd, new Extent2D(MapSize, MapSize), color: null, Map, clear: true, keepDepth: true);
        return new SolidShade(Map, worldToMap, texelSize, centre, Reach, sunUp);
    }

    /// <summary>Finishes the map: after this it can be sampled.</summary>
    public void End(CommandBuffer cmd)
    {
        SceneTarget.End(_ctx.Vk, cmd);
        Map.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
    }

    public void Dispose() => Map.Dispose();
}
