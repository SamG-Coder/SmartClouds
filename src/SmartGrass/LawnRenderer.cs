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
/// A straight strip of ground that is not lawn, because something else (a road) lies there.
/// Nothing grows on it and the lawn does not draw the ground under it; whoever put it there does.
/// </summary>
/// <param name="Point">A point on the strip's centre line (x, z), in metres.</param>
/// <param name="Along">Unit vector along the strip (x, z).</param>
/// <param name="HalfWidth">Half the strip's width in metres; 0 for no strip at all.</param>
public readonly record struct PavedStrip(Vector2 Point, Vector2 Along, float HalfWidth)
{
    /// <summary>No paving: lawn everywhere.</summary>
    public static readonly PavedStrip None = new(Vector2.Zero, Vector2.UnitX, 0f);

    /// <summary>How far a spot on the ground is from the strip: negative on it, positive on the lawn.</summary>
    public float Beyond(Vector2 ground)
    {
        Vector2 from = ground - Point;
        return MathF.Abs(from.X * Along.Y - from.Y * Along.X) - HalfWidth;
    }

    /// <summary>True if a whole rectangle of ground (given by two opposite corners) lies on the strip.</summary>
    public bool Covers(Vector2 min, Vector2 max) =>
        HalfWidth > 0f
        && Beyond(min) < 0f && Beyond(max) < 0f
        && Beyond(new Vector2(min.X, max.Y)) < 0f && Beyond(new Vector2(max.X, min.Y)) < 0f;
}

/// <summary>
/// The lawn as a module: starts the scene with the ground and everything growing on it, in front
/// of a picture of the sky. It does not put anything on screen; other modules add to the scene and
/// the application tone maps and shows it.
/// <para>Passes, in order:</para>
/// <list type="number">
/// <item><see cref="LawnMapPass"/> - what grows where.</item>
/// <item><see cref="ShadowPass"/> - the lawn as seen from the sun, for shadows.</item>
/// <item><see cref="ScenePass"/> - ground, sky and every blade in view, into the scene.</item>
/// </list>
/// Which blades exist is decided between the first two: <see cref="GrassField"/> lists the tiles of
/// lawn worth drawing, and the vertex shaders grow the plants on them.
/// </summary>
public sealed class LawnRenderer : IDisposable
{
    private const uint NoiseSize = 1024;

    private readonly VulkanContext _ctx;
    private readonly UniformBlock<FrameUniforms> _uniforms;
    private readonly GpuImage _noise;
    private readonly LawnMapPass _lawnMapPass;
    private readonly GrassField _field;
    private readonly LawnResources _lawn;
    private readonly SkyInputs _sky;
    private readonly ShadowPass _shadowPass;
    private readonly ScenePass _scenePass;

    /// <param name="samples">Samples per pixel of the scene the lawn will be drawn into.</param>
    public LawnRenderer(VulkanContext ctx, SampleCountFlags samples, in SkyOverLawn sky)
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
        _scenePass = new ScenePass(ctx, frameLayout, _lawn, _shadowPass.SampleLayout, _sky.Layout, samples);
    }

    /// <summary>Points the lawn at the sky's images again after they were recreated (a resize). The device must be idle.</summary>
    public void SetSky(in SkyOverLawn sky) => _sky.Update(in sky);

    /// <summary>
    /// Records the lawn's passes for one frame, after the sky's. Clears <paramref name="targets"/>
    /// and leaves them open for others to add to.
    /// </summary>
    /// <param name="targets">The scene to start.</param>
    /// <param name="time">Time in seconds; drives the trembling of the blades in the wind.</param>
    /// <param name="sky">This frame's sky. Its images must be the ones last given to the constructor or <see cref="SetSky"/>.</param>
    /// <param name="paved">The strip of ground that is not lawn, if any.</param>
    /// <param name="drawLawn">False to show the sky's picture alone, with no ground in front of it.</param>
    public void Record(
        in Frame frame, SceneTargets targets, Camera camera, Sun sun, LawnSettings lawn, Wind wind, float time,
        in SkyOverLawn sky, in PavedStrip paved, bool drawLawn = true)
    {
        Extent2D extent = targets.Extent;
        float aspect = (float)extent.Width / extent.Height;
        float tanHalfFov = MathF.Tan(camera.FovY * 0.5f);

        Matrix4x4 viewProjection = camera.ViewProjection(aspect);

        Vector3 toSun = sun.Direction;
        if (drawLawn)
        {
            _field.Update(frame.Slot, camera.Position, in viewProjection, toSun, in paved);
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

            Paved = new Vector4(paved.Point, paved.Along.X, paved.Along.Y),
            PavedSize = new Vector4(paved.HalfWidth, 0f, 0f, 0f),
        };

        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet frameSet = _uniforms.Write(frame.Slot, in uniforms);
        DescriptorSet lawnSet = _lawn.Set(frame.Slot);

        _lawnMapPass.Record(cmd, frameSet);
        _shadowPass.Record(cmd, frameSet, lawnSet, _field, shadowTexel);
        _scenePass.Record(cmd, frameSet, lawnSet, _shadowPass.SampleSet, _sky.Set, targets, _field);
    }

    public void Dispose()
    {
        _scenePass.Dispose();
        _shadowPass.Dispose();
        _sky.Dispose();
        _lawn.Dispose();
        _field.Dispose();
        _lawnMapPass.Dispose();
        _noise.Dispose();
        _uniforms.Dispose();
    }
}
