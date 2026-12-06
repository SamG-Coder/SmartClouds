using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartGrass.Lawn;
using SmartGrass.Rendering;
using SmartGrass.Rendering.Passes;
using SmartGrass.Rendering.Resources;

namespace SmartGrass;

/// <summary>
/// The sky as the lawn needs it: three images that whoever draws the sky hands over each frame
/// (described in <c>Shaders/include/daylight.glsl</c>). The lawn knows nothing else about the sky.
/// </summary>
/// <param name="Image">The sky as the camera sees it: radiance for every pixel of the screen.</param>
/// <param name="SunOnGround">Top-down map of the sunlight arriving on the ground, cloud shadows included.</param>
/// <param name="SkyOnGround">Top-down map of the light arriving on the ground from the rest of the sky.</param>
/// <param name="LightCentre">World position (x, z) of the middle of the two maps, in metres.</param>
/// <param name="LightSize">Length of the maps' side in metres.</param>
public readonly record struct SkyOverLawn(
    GpuImage Image, GpuImage SunOnGround, GpuImage SkyOnGround, Vector2 LightCentre, float LightSize);

/// <summary>
/// The lawn as a module: draws the ground and everything growing on it, in front of a picture of
/// the sky, into <see cref="Scene"/>. It does not put anything on screen; the application tone maps
/// the scene and shows it.
/// <para>Passes, in order:</para>
/// <list type="number">
/// <item><see cref="LawnMapPass"/> - what grows where.</item>
/// <item><see cref="ShadowPass"/> - the lawn as seen from the sun, for shadows.</item>
/// <item><see cref="ScenePass"/> - ground, sky and every blade in view, multisampled.</item>
/// </list>
/// Which blades exist is decided between the first two: <see cref="GrassField"/> lists the tiles of
/// lawn worth drawing, and the vertex shaders grow the plants on them.
/// </summary>
public sealed class LawnRenderer : IDisposable
{
    /// <summary>Nearest and furthest distance (m) the camera can see.</summary>
    private const float NearPlane = 0.02f;
    private const float FarPlane = 2000f;

    private const uint NoiseSize = 1024;

    private readonly VulkanContext _ctx;
    private readonly UniformBlock<FrameUniforms> _uniforms;
    private readonly GpuImage _noise;
    private readonly LawnMapPass _lawnMapPass;
    private readonly GrassField _field;
    private readonly LawnResources _lawn;
    private readonly SkyInputs _sky;
    private readonly ShadowPass _shadowPass;
    private readonly SceneTargets _targets;
    private readonly ScenePass _scenePass;

    /// <summary>Samples per pixel of <see cref="Scene"/>.</summary>
    public SampleCountFlags Samples => _targets.Samples;

    /// <summary>
    /// The finished scene: a multisampled image of radiance, before exposure and tone mapping.
    /// Ready for sampling once <see cref="Record"/> has been recorded for the frame.
    /// </summary>
    public GpuImage Scene => _targets.Color;

    /// <param name="extent">Size of the scene in pixels.</param>
    /// <param name="samples">Samples per pixel; must be more than one and supported by the GPU.</param>
    public LawnRenderer(VulkanContext ctx, Extent2D extent, SampleCountFlags samples, in SkyOverLawn sky)
    {
        _ctx = ctx;
        _uniforms = new UniformBlock<FrameUniforms>(ctx);
        DescriptorSetLayout frameLayout = _uniforms.Layout;

        _noise = GeneratedImage.Create(
            ctx, LawnShaders.Load("noise.comp.spv"), new Extent3D(NoiseSize, NoiseSize, 1), groupSize: 8);
        _lawnMapPass = new LawnMapPass(ctx, frameLayout, _noise);
        _field = new GrassField(ctx);
        _lawn = new LawnResources(ctx, _lawnMapPass.Map, _noise, _field);
        _sky = new SkyInputs(ctx, in sky);
        _shadowPass = new ShadowPass(ctx, frameLayout, _lawn);
        _targets = new SceneTargets(ctx, extent, samples);
        _scenePass = new ScenePass(ctx, frameLayout, _lawn, _shadowPass.SampleLayout, _sky.Layout, samples);
    }

    /// <summary>
    /// Changes the size of the scene. The device must be idle. <see cref="Scene"/> is a new image
    /// afterwards, so whoever samples it has to be pointed at it again.
    /// </summary>
    /// <param name="sky">The sky's images, which may have been recreated for the new size as well.</param>
    public void Resize(Extent2D extent, in SkyOverLawn sky)
    {
        _targets.Resize(extent);
        _sky.Update(in sky);
    }

    /// <summary>Records the lawn's passes for one frame, after the sky's.</summary>
    /// <param name="time">Time in seconds; drives the trembling of the blades in the wind.</param>
    /// <param name="sky">This frame's sky. Its images must be the ones last given to the constructor or <see cref="Resize"/>.</param>
    /// <param name="drawLawn">False to show the sky's picture alone, with no ground in front of it.</param>
    public void Record(
        in Frame frame, Camera camera, Sun sun, LawnSettings lawn, Wind wind, float time, in SkyOverLawn sky, bool drawLawn = true)
    {
        Extent2D extent = _targets.Extent;
        float aspect = (float)extent.Width / extent.Height;
        float tanHalfFov = MathF.Tan(camera.FovY * 0.5f);

        Matrix4x4 view = Matrix4x4.CreateLookAt(camera.Position, camera.Position + camera.Forward, camera.Up);
        Matrix4x4 projection = Matrix4x4.CreatePerspectiveFieldOfView(camera.FovY, aspect, NearPlane, FarPlane);
        projection.M22 = -projection.M22; // Vulkan's clip space has +Y pointing down
        Matrix4x4 viewProjection = view * projection;

        Vector3 toSun = sun.Direction;
        if (drawLawn)
        {
            _field.Update(frame.Slot, camera.Position, in viewProjection, toSun);
        }
        else
        {
            _field.Clear();
        }

        Matrix4x4 sunViewProjection = SunShadow.Fit(toSun, _field.ShadowBoundsMin, _field.ShadowBoundsMax, out float shadowTexel);

        FrameUniforms uniforms = new()
        {
            ViewProjection = viewProjection,
            SunViewProjection = sunViewProjection,

            CameraPosition = new Vector4(camera.Position, 0f),
            CameraRight = new Vector4(camera.Right, tanHalfFov * aspect),
            CameraUp = new Vector4(camera.Up, tanHalfFov),
            CameraForward = new Vector4(camera.Forward, 0f),
            Resolution = new Vector4(extent.Width, extent.Height, 1f / extent.Width, 1f / extent.Height),
            Timing = new Vector4(time, 0f, 2f * tanHalfFov / extent.Height, 0f),

            SunDirection = new Vector4(toSun, 0f),
            GroundLight = new Vector4(sky.LightCentre, 1f / sky.LightSize, drawLawn ? 1f : 0f),
            Shadow = new Vector4(1f / SunShadow.MapSize, GrassField.ShadowFadeStart, GrassField.ShadowEnd, 0f),

            Wind = new Vector4(wind.Direction, wind.Speed, wind.Gustiness),
            WindDrift = new Vector4(wind.Drift, 0f, 0f),

            Lawn = new Vector4(lawn.Vitality, lawn.Cover, lawn.Patchiness, lawn.MapTile),
            Growth = new Vector4(lawn.BladeLength, lawn.Thatch, lawn.Weeds, GrassLayer.Tufts.CellSize),
            Detail = new Vector4(
                GrassField.ThinningStart, GrassField.DrawDistance, GrassLayer.Thatch.FadeStart, GrassLayer.Thatch.FadeEnd),
        };

        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet frameSet = _uniforms.Write(frame.Slot, in uniforms);
        DescriptorSet lawnSet = _lawn.Set(frame.Slot);

        _lawnMapPass.Record(cmd, frameSet);
        _shadowPass.Record(cmd, frameSet, lawnSet, _field, shadowTexel);
        _scenePass.Record(cmd, frameSet, lawnSet, _shadowPass.SampleSet, _sky.Set, _targets, _field);
    }

    public void Dispose()
    {
        _scenePass.Dispose();
        _targets.Dispose();
        _shadowPass.Dispose();
        _sky.Dispose();
        _lawn.Dispose();
        _field.Dispose();
        _lawnMapPass.Dispose();
        _noise.Dispose();
        _uniforms.Dispose();
    }
}
