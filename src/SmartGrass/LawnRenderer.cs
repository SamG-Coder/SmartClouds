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

    private readonly UniformBlock<FrameUniforms> _uniforms;
    private readonly GpuImage _noise;
    private readonly GpuImage? _noWorkedGround;
    private readonly GpuImage? _noLandHeights, _noLandCovers;
    private readonly ILawnLand? _land;
    private readonly LawnMapPass _lawnMapPass;
    private readonly GrassField _field;
    private readonly LawnResources _lawn;
    private readonly SkyInputs _sky;
    private readonly ShadowPass _shadowPass;
    private readonly ScenePass _scenePass;

    /// <param name="samples">Samples per pixel of the scene the lawn will be drawn into.</param>
    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>): what keeps the sun off the lawn besides the lawn itself.</param>
    /// <param name="workedGround">
    /// The picture of the ground that has been worked - dug, heaped up, raked bare - as <see cref="WorkedGround"/>
    /// describes it, or null if none ever is. What it holds may change from frame to frame.
    /// </param>
    public LawnRenderer(VulkanContext ctx, SampleCountFlags samples, in SkyOverLawn sky, GpuImage shadeMap, GpuImage? workedGround = null, ILawnLand? land = null)
    {
        if (land is not null && land.Levels > FrameUniforms.MostLandLevels)
        {
            throw new ArgumentException($"The lawn can be handed at most {FrameUniforms.MostLandLevels} squares of land.", nameof(land));
        }

        // Without land, a texel of each to look at, that is never looked at.
        _land = land;
        GpuImage landHeights = land?.Heights ?? (_noLandHeights = UploadedImage.Create(ctx, new byte[8], 1, 1, Format.R32G32Sfloat));
        GpuImage landCovers = land?.Covers ?? (_noLandCovers = UploadedImage.Create(ctx, new byte[16], 1, 1, Format.R32G32B32A32Uint));

        if (workedGround is null)
        {
            // Something to look at all the same, that is never looked at: one texel.
            ReadOnlySpan<byte> untouched = [0, 255, 0, 0];
            workedGround = _noWorkedGround = UploadedImage.Create(ctx, untouched, 1, 1, Format.R8G8B8A8Unorm);
        }

        _uniforms = new UniformBlock<FrameUniforms>(ctx);
        DescriptorSetLayout frameLayout = _uniforms.Layout;

        _noise = GeneratedImage.Create(
            ctx, LawnShaders.Load("noise.comp.spv"), new Extent3D(NoiseSize, NoiseSize, 1), groupSize: 8);
        _lawnMapPass = new LawnMapPass(ctx, frameLayout, _noise);
        _field = new GrassField(ctx);
        _lawn = new LawnResources(ctx, _lawnMapPass.Map, _noise, _field, workedGround, landHeights, landCovers);
        _sky = new SkyInputs(ctx, in sky);
        _shadowPass = new ShadowPass(ctx, frameLayout, _lawn, shadeMap);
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
    /// <param name="shade">This frame's shade of solid things: what keeps the sun off the lawn besides the lawn itself.</param>
    /// <param name="paved">The strips of ground that are not lawn, if any: at most <see cref="PavedStrip.Most"/>.</param>
    /// <param name="patches">The rectangles of ground that are not lawn, if any: at most <see cref="PavedPatch.Most"/>.</param>
    /// <param name="worked">Where the ground has been worked this frame, in the picture given to the constructor; the default if nowhere.</param>
    /// <param name="drawLawn">False to show the sky's picture alone, with no ground in front of it.</param>
    /// <param name="othersFollow">True if something else is drawn into the scene after the lawn, and needs its depth. (With paved strips something always is.)</param>
    public void Record(
        in Frame frame, SceneTargets targets, Camera camera, Sun sun, LawnSettings lawn, Wind wind, float time,
        in SkyOverLawn sky, in SolidShade shade, ReadOnlySpan<PavedStrip> paved, ReadOnlySpan<PavedPatch> patches = default,
        bool drawLawn = true, bool othersFollow = false, WorkedGround worked = default)
    {
        if (patches.Length > PavedPatch.Most)
        {
            throw new ArgumentException($"The lawn can leave at most {PavedPatch.Most} patches bare.", nameof(patches));
        }

        if (paved.Length > PavedStrip.Most)
        {
            throw new ArgumentException($"The lawn can leave at most {PavedStrip.Most} strips bare.", nameof(paved));
        }

        Extent2D extent = targets.Extent;
        float aspect = (float)extent.Width / extent.Height;
        float tanHalfFov = MathF.Tan(camera.FovY * 0.5f);

        Matrix4x4 viewProjection = camera.ViewProjection(aspect);

        Vector3 toSun = sun.Direction;
        if (drawLawn)
        {
            _field.Update(frame.Slot, camera.Position, in viewProjection, toSun, paved, patches, _land, LawnCover.Of(lawn));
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

        for (int i = 0; i < paved.Length; i++)
        {
            uniforms.Paved[i] = paved[i].AsLine();
        }

        if (_land is not null)
        {
            uniforms.Land = new Vector4(1f, _land.Side, _land.Levels, _land.Highest);
            for (int level = 0; level < _land.Levels; level++)
            {
                uniforms.LandLevels[level] = _land.Window(level);
            }
        }

        uniforms.ShadeToMap = shade.WorldToMap;
        uniforms.Shade = shade.Settings;
        uniforms.ShadeMiddle = shade.Middle;
        bool anyWorked = worked.Reach > 0f && _noWorkedGround is null;
        uniforms.Patching = new Vector4(patches.Length, anyWorked ? worked.Reach : 0f, anyWorked ? 1f / worked.Side : 0f, anyWorked ? 0.5f / worked.Texels : 0f);
        for (int i = 0; i < patches.Length; i++)
        {
            uniforms.Patches[2 * i] = patches[i].Place;
            uniforms.Patches[2 * i + 1] = patches[i].Size;
        }

        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet frameSet = _uniforms.Write(frame.Slot, in uniforms);
        DescriptorSet lawnSet = _lawn.Set(frame.Slot);

        _lawnMapPass.Record(cmd, frameSet);
        _shadowPass.Record(cmd, frameSet, lawnSet, _field, shadowTexel);
        _scenePass.Record(cmd, frameSet, lawnSet, _shadowPass.SampleSet, _sky.Set, targets, _field, othersFollow: othersFollow || paved.Length > 0 || patches.Length > 0 || anyWorked);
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
        _noWorkedGround?.Dispose();
        _noLandHeights?.Dispose();
        _noLandCovers?.Dispose();
        _uniforms.Dispose();
    }
}
