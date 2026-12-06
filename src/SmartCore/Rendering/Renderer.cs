using Silk.NET.Maths;
using Silk.NET.Vulkan;
using Silk.NET.Windowing;
using SmartClouds;
using SmartClouds.Clouds;
using SmartClouds.Rendering;
using SmartEngine;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartGrass;
using SmartGrass.Lawn;
using SmartTrees;
using SmartTrees.Trees;

namespace SmartCore.Rendering;

/// <summary>
/// Draws one frame by putting the modules together. Owns the Vulkan context, the swapchain, the
/// frame loop and the scene's images; the modules only record their passes.
/// <list type="number">
/// <item><see cref="CloudSky"/> draws the picture of the sky and works out the light on the ground.</item>
/// <item><see cref="TreeRenderer"/> draws the shadow map of the trees.</item>
/// <item><see cref="LawnRenderer"/> starts the scene: the lawn in front of the sky's picture, lit
/// by the sky's light and shaded by the trees.</item>
/// <item><see cref="TreeRenderer"/> adds the trees to the scene.</item>
/// <item><see cref="PresentPass"/> turns the scene into the image on screen.</item>
/// </list>
/// The modules do not know each other: this class hands each what it needs of the others.
/// </summary>
internal sealed class Renderer : IDisposable
{
    /// <summary>The wind in the crowns as a multiple of the wind over the grass: it blows harder a few metres up.</summary>
    private const float WindInCrowns = 2.2f;

    private readonly IWindow _window;
    private readonly VulkanContext _ctx;
    private readonly Swapchain _swapchain;
    private readonly FrameLoop _frameLoop;
    private readonly SceneTargets _scene;
    private readonly CloudSky _sky;
    private readonly TreeRenderer _trees;
    private readonly LawnRenderer _lawn;
    private readonly PresentPass _presentPass;

    private bool _swapchainDirty;

    public string DeviceName => _ctx.DeviceName;

    /// <summary>Whether <see cref="RenderQuality.PathTraced"/> is available on this GPU.</summary>
    public bool SupportsPathTracing => _sky.SupportsPathTracing;

    /// <summary>Samples per pixel actually in use (the GPU may support fewer than were asked for).</summary>
    public int Samples => (int)_scene.Samples;

    /// <param name="samples">Samples per pixel wanted for anti-aliasing: 2, 4 or 8.</param>
    /// <param name="allowRayTracing">False to run without hardware ray tracing even if the GPU has it.</param>
    /// <summary>True to draw the trees without their leaves.</summary>
    public bool BareTrees
    {
        get => _trees.Bare;
        set => _trees.Bare = value;
    }

    /// <summary>True to draw the trees in flat marker colours, for measuring.</summary>
    public bool MarkedTrees
    {
        get => _trees.Marked;
        set => _trees.Marked = value;
    }

    public Renderer(IWindow window, bool vsync, bool validation, int samples, bool allowRayTracing)
    {
        _window = window;

        if (window.VkSurface is null)
        {
            throw new PlatformNotSupportedException("The window was not created with Vulkan support.");
        }

        _ctx = new VulkanContext("Smart Core", window.VkSurface, validation, allowRayTracing);

        Vector2D<int> size = window.FramebufferSize;
        _swapchain = new Swapchain(_ctx, (uint)size.X, (uint)size.Y, vsync);
        _frameLoop = new FrameLoop(_ctx, _swapchain);
        _scene = new SceneTargets(_ctx, _swapchain.Extent, ChooseSampleCount(samples));

        _sky = new CloudSky(_ctx, _swapchain.Extent);
        _trees = new TreeRenderer(_ctx, _scene.Samples, LightOnTrees());
        _lawn = new LawnRenderer(_ctx, _scene.Samples, SkyOverLawn(), _trees.Shade);
        _presentPass = new PresentPass(_ctx, _scene.Color, _sky.GroundLight, _swapchain.Format);
    }

    /// <summary>Call when the window's framebuffer size changed; the swapchain is rebuilt on the next frame.</summary>
    public void NotifyResized() => _swapchainDirty = true;

    /// <summary>Renders and presents one frame.</summary>
    /// <param name="skyTime">Simulation time of the sky in seconds.</param>
    /// <param name="groundTime">Time in seconds that drives the swaying of grass and trees.</param>
    /// <param name="quality">Which cloud integrator to use. Falls back to fast if path tracing is not supported.</param>
    /// <param name="grove">Where trees stand.</param>
    /// <param name="drawGround">False to show the sky alone: no lawn and no trees.</param>
    /// <param name="screenshotPath">If set, the frame is also saved to this PNG file.</param>
    /// <returns>False if nothing was drawn (swapchain had to be rebuilt, or the window has no area).</returns>
    public bool DrawFrame(
        Camera camera, Sun sun, WeatherSystem weather, float skyTime, RenderQuality quality,
        LawnSettings lawn, Grove grove, Wind wind, float groundTime, bool drawGround, string? screenshotPath = null)
    {
        if (_swapchainDirty && !RecreateSwapchain())
        {
            return false;
        }

        if (!_frameLoop.TryBegin(screenshotPath, out Frame frame))
        {
            _swapchainDirty = true;
            return false;
        }

        _sky.Record(in frame, camera, sun, weather, skyTime, quality);

        var windInTrees = new TreeWind(wind.Direction, wind.Speed * WindInCrowns, wind.Gustiness);
        _trees.RecordShade(in frame, _scene, camera, sun, drawGround ? grove : Grove.None, in windInTrees, groundTime, LightOnTrees());

        var shade = new ShadeOverLawn(_trees.Shade, _trees.ShadeViewProjection);
        _lawn.Record(in frame, _scene, camera, sun, lawn, wind, groundTime, SkyOverLawn(), in shade, drawGround);
        _trees.Record(in frame, _scene);

        // Final image, into the swapchain.
        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        _scene.Color.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        ImageBarrier.Transition(vk, cmd, frame.SwapchainImage, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal);
        ColorTarget.Begin(vk, cmd, frame.SwapchainView, _swapchain.Extent);
        _presentPass.Record(cmd, camera, sun, _sky.GroundLight, drawGround);
        ColorTarget.End(vk, cmd);

        if (!_frameLoop.End(in frame))
        {
            _swapchainDirty = true;
        }

        return true;
    }

    /// <summary>What the lawn is told about the sky: its picture and the light it lets through.</summary>
    private SkyOverLawn SkyOverLawn()
    {
        GroundLight light = _sky.GroundLight;
        return new SkyOverLawn(_sky.Image, light.Sun, light.Sky, light.Centre, light.Size);
    }

    /// <summary>What the trees are told about the sky: the light it lets through.</summary>
    private LightOnTrees LightOnTrees()
    {
        GroundLight light = _sky.GroundLight;
        return new LightOnTrees(light.Sun, light.Sky, light.Centre, light.Size);
    }

    /// <summary>The largest supported sample count that is no more than what was asked for, and at least 2.</summary>
    private SampleCountFlags ChooseSampleCount(int wanted)
    {
        int count = Math.Clamp(wanted, 2, (int)_ctx.MaxSampleCount);
        count = count >= 8 ? 8 : count >= 4 ? 4 : 2;
        if (count != wanted)
        {
            Log.Warn($"Using {count} samples per pixel instead of {wanted}.");
        }

        return (SampleCountFlags)count;
    }

    private bool RecreateSwapchain()
    {
        Vector2D<int> size = _window.FramebufferSize;
        if (size.X <= 0 || size.Y <= 0)
        {
            return false;
        }

        _ctx.WaitIdle();

        Format previousFormat = _swapchain.Format;
        if (!_swapchain.Recreate((uint)size.X, (uint)size.Y))
        {
            return false;
        }

        if (_swapchain.Format != previousFormat)
        {
            _presentPass.SetColorFormat(_swapchain.Format);
        }

        _scene.Resize(_swapchain.Extent);
        _sky.Resize(_swapchain.Extent);
        _lawn.SetSky(SkyOverLawn());
        _presentPass.SetSource(_scene.Color);

        _swapchainDirty = false;
        return true;
    }

    public void Dispose()
    {
        _ctx.WaitIdle();

        _presentPass.Dispose();
        _lawn.Dispose();
        _trees.Dispose();
        _sky.Dispose();
        _scene.Dispose();
        _frameLoop.Dispose();
        _swapchain.Dispose();
        _ctx.Dispose();
    }
}
