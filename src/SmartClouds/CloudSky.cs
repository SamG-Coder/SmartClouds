using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartClouds.Clouds;
using SmartClouds.Rendering;
using SmartClouds.Rendering.Passes;
using SmartClouds.Rendering.Resources;

namespace SmartClouds;

/// <summary>
/// The light that reaches the ground through the sky: two top-down maps of a square of ground,
/// described in <c>Shaders/ground_light.comp</c>. Sample them at
/// (position.xz - <see cref="Centre"/>) / <see cref="Size"/> + 0.5.
/// </summary>
/// <param name="Sun">Sunlight arriving on the ground, cloud shadows included.</param>
/// <param name="Sky">Light arriving on the ground from the rest of the sky.</param>
/// <param name="Centre">World position (x, z) of the middle of the maps, in metres.</param>
/// <param name="Size">Length of the maps' side in metres.</param>
public readonly record struct GroundLight(GpuImage Sun, GpuImage Sky, Vector2 Centre, float Size);

/// <summary>
/// The sky as a module: draws the atmosphere and the clouds for a camera into <see cref="Image"/>,
/// and works out the <see cref="GroundLight"/> under them. It does not put anything on screen;
/// the application shows the picture behind whatever else it draws.
/// <para>Passes, in order:</para>
/// <list type="number">
/// <item><see cref="WeatherMapPass"/> - where the clouds are.</item>
/// <item><see cref="SkyViewPass"/> - what the clear sky looks like.</item>
/// <item>A cloud integrator draws the main cloud layer into a <see cref="CloudTargets"/> image:
/// <see cref="CloudMarchPass"/> (fast) or <see cref="CloudPathTracePass"/> (path traced, which first
/// needs this frame's <see cref="CloudBoxScene"/>).</item>
/// <item><see cref="CompositePass"/> - sky + clouds + glare, into <see cref="Image"/>.</item>
/// <item><see cref="GroundLightPass"/> - sunlight and skylight on the ground.</item>
/// </list>
/// </summary>
public sealed unsafe class CloudSky : IDisposable
{
    /// <summary>Radiance, not screen colour: cloud next to the sun is far brighter than white.</summary>
    private const Format ImageFormat = Format.R16G16B16A16Sfloat;

    /// <summary>
    /// The path tracer draws the cloud layer at 1/N of the picture's width and height, and the
    /// composite pass stretches it back. Clouds are soft, so little is lost, and it is N² times
    /// cheaper; sub-pixel jitter and averaging over frames win back most of the difference.
    /// </summary>
    private const uint PathTraceDownscale = 2;

    private readonly VulkanContext _ctx;
    private readonly UniformBlock<FrameUniforms> _uniforms;
    private readonly TemporalAccumulation _accumulation = new();

    private readonly NoiseTextures _noise;
    private readonly WeatherMapPass _weatherPass;
    private readonly SkyViewPass _skyViewPass;
    private readonly CloudResources _cloudResources;
    private readonly CloudTargets _cloudTargets;
    private readonly CloudMarchPass _marchPass;
    private readonly CompositePass _compositePass;
    private readonly GroundLightPass _groundLightPass;

    // Only on GPUs with ray-tracing support.
    private readonly CloudBoxScene? _boxScene;
    private readonly CloudPathTracePass? _pathTracePass;

    private Extent2D _extent;
    private RenderQuality _lastQuality;
    private Vector2 _groundLightCentre;

    /// <summary>Whether <see cref="RenderQuality.PathTraced"/> is available on this GPU.</summary>
    public bool SupportsPathTracing => _pathTracePass is not null;

    /// <summary>
    /// The picture of the sky as the camera sees it: radiance per pixel, before exposure and tone
    /// mapping. Ready for sampling once <see cref="Record"/> has been recorded for the frame.
    /// </summary>
    public GpuImage Image { get; private set; }

    /// <summary>
    /// The sky without its clouds: radiance by direction, as a table (heading across, elevation down;
    /// Shaders/include/sky_view.glsl). What far land fades into, through the air - the clouds are
    /// behind it. Ready when <see cref="Image"/> is.
    /// </summary>
    public GpuImage ClearSky => _skyViewPass.Lut;

    /// <summary>The light reaching the ground. Ready when <see cref="Image"/> is.</summary>
    public GroundLight GroundLight =>
        new(_groundLightPass.Sun, _groundLightPass.Sky, _groundLightCentre, GroundLightPass.AreaSize);

    /// <param name="extent">Size of the picture in pixels.</param>
    public CloudSky(VulkanContext ctx, Extent2D extent)
    {
        _ctx = ctx;
        _extent = extent;
        _uniforms = new UniformBlock<FrameUniforms>(ctx);
        DescriptorSetLayout frameLayout = _uniforms.Layout;

        Image = CreateImage(extent);

        _noise = new NoiseTextures(ctx);
        _weatherPass = new WeatherMapPass(ctx, frameLayout, _noise);
        _skyViewPass = new SkyViewPass(ctx, frameLayout);

        _cloudResources = new CloudResources(ctx, _noise, _weatherPass.Map, _skyViewPass.Lut);
        _cloudTargets = new CloudTargets(ctx, extent);
        _marchPass = new CloudMarchPass(ctx, frameLayout, _cloudResources);
        _compositePass = new CompositePass(ctx, frameLayout, _cloudResources, _cloudTargets, ImageFormat);
        _groundLightPass = new GroundLightPass(ctx, frameLayout, _cloudResources);

        if (ctx.SupportsRayQuery)
        {
            _boxScene = new CloudBoxScene(ctx, frameLayout, _weatherPass.Map);
            _pathTracePass = new CloudPathTracePass(ctx, frameLayout, _cloudResources, _boxScene, _cloudTargets);
        }
    }

    /// <summary>
    /// Changes the size of the picture. The device must be idle. <see cref="Image"/> is a new image
    /// afterwards, so whoever samples it has to be pointed at it again.
    /// </summary>
    public void Resize(Extent2D extent)
    {
        _extent = extent;
        Image.Dispose();
        Image = CreateImage(extent);
        ResizeCloudTargets();
    }

    /// <summary>
    /// Records the sky's passes for one frame. Call it before anything else is recorded in the
    /// frame: switching between the integrators rebuilds images, which needs an idle device.
    /// </summary>
    /// <param name="simulationTime">Simulation time in seconds.</param>
    /// <param name="quality">Which cloud integrator to use. Falls back to fast if path tracing is not supported.</param>
    public void Record(
        in Frame frame, Camera camera, Sun sun, WeatherSystem weather, float simulationTime, RenderQuality quality)
    {
        if (!SupportsPathTracing)
        {
            quality = RenderQuality.Fast;
        }

        if (quality != _lastQuality)
        {
            // The integrators draw at different resolutions, and one's image must not be blended into the other's.
            _ctx.WaitIdle();
            _lastQuality = quality;
            ResizeCloudTargets();
        }

        _groundLightCentre = GroundLightPass.CentreFor(camera.Position);
        SceneUniforms scene = SceneUniforms.Create(
            camera, sun, weather, simulationTime, _extent.Width, _extent.Height, _groundLightCentre);
        FrameUniforms uniforms = new() { Scene = scene, Temporal = _accumulation.Next(in scene, weather.LastCloudMotion) };
        DescriptorSet frameSet = _uniforms.Write(frame.Slot, in uniforms);

        _cloudTargets.Advance();

        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;

        // Inputs of the cloud passes.
        _weatherPass.Record(cmd, frameSet);
        _skyViewPass.Record(cmd, frameSet);

        bool pathTraced = quality == RenderQuality.PathTraced && _boxScene is not null && _pathTracePass is not null;
        if (pathTraced)
        {
            _boxScene!.Record(cmd, frameSet);

            // The previous frame's image is read as history (on the very first frame it is empty and ignored).
            _cloudTargets[_cloudTargets.HistoryIndex].Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        }

        // The main cloud layer, into this frame's cloud target.
        GpuImage cloudTarget = _cloudTargets.Current;
        cloudTarget.Transition(cmd, ImageLayout.ColorAttachmentOptimal);
        ColorTarget.Begin(vk, cmd, cloudTarget.View, _cloudTargets.Extent);
        if (pathTraced)
        {
            _pathTracePass!.Record(cmd, frameSet, _cloudTargets.CurrentIndex);
        }
        else
        {
            _marchPass.Record(cmd, frameSet);
        }

        ColorTarget.End(vk, cmd);
        cloudTarget.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);

        // The picture of the sky.
        Image.Transition(cmd, ImageLayout.ColorAttachmentOptimal);
        ColorTarget.Begin(vk, cmd, Image.View, _extent);
        _compositePass.Record(cmd, frameSet, _cloudTargets.CurrentIndex);
        ColorTarget.End(vk, cmd);
        Image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);

        _groundLightPass.Record(cmd, frameSet);
    }

    private GpuImage CreateImage(Extent2D extent) => new(
        _ctx, new Extent3D(extent.Width, extent.Height, 1), ImageFormat,
        ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.SampledBit);

    /// <summary>
    /// Recreates the cloud targets for the current picture size and quality. Whatever they had
    /// accumulated is gone. The device must be idle.
    /// </summary>
    private void ResizeCloudTargets()
    {
        Extent2D extent = _extent;
        if (_lastQuality == RenderQuality.PathTraced)
        {
            extent = new Extent2D(
                Math.Max(extent.Width / PathTraceDownscale, 1), Math.Max(extent.Height / PathTraceDownscale, 1));
        }

        _cloudTargets.Resize(extent);
        _compositePass.SetTargets(_cloudTargets);
        _pathTracePass?.SetTargets(_cloudTargets);
        _accumulation.Invalidate();
    }

    public void Dispose()
    {
        _pathTracePass?.Dispose();
        _boxScene?.Dispose();
        _groundLightPass.Dispose();
        _compositePass.Dispose();
        _marchPass.Dispose();
        _cloudTargets.Dispose();
        _cloudResources.Dispose();
        _skyViewPass.Dispose();
        _weatherPass.Dispose();
        _noise.Dispose();
        Image.Dispose();
        _uniforms.Dispose();
    }
}
