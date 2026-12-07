using System.Numerics;
using Silk.NET.Maths;
using Silk.NET.Vulkan;
using Silk.NET.Windowing;
using SmartBuildings;
using SmartBuildings.Structure;
using SmartClouds;
using SmartClouds.Clouds;
using SmartClouds.Rendering;
using SmartEarth;
using SmartEarth.Ground;
using SmartEngine;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;
using SmartEngine.Ui;
using SmartGrass;
using SmartGrass.Lawn;
using SmartWorld.Land;
using SmartWorld.Rendering;
using SmartRoads;
using SmartRoads.Road;

namespace SmartCore.Rendering;

/// <summary>
/// Draws one frame by putting the modules together. Owns the Vulkan context, the swapchain, the
/// frame loop and the scene the modules draw into; the modules only record their passes.
/// <list type="number">
/// <item><see cref="CloudSky"/> draws the picture of the sky and works out the light on the ground.</item>
/// <item><see cref="SolidShadows"/> takes the sun's view of everything solid - the buildings draw themselves into it, and the heaps and holes of the earth.</item>
/// <item><see cref="LawnRenderer"/> starts the scene: the lawn in front of that picture, lit by that light.</item>
/// <item><see cref="EarthRenderer"/> adds the ground that has been dug, heaped up or raked bare, where the lawn gives way to it.</item>
/// <item><see cref="RoadRenderer"/> adds the street to the scene, on the strip the lawn is told to leave bare.</item>
/// <item><see cref="BuildingRenderer"/> adds the buildings.</item>
/// <item><see cref="PresentPass"/> turns the scene into the image on screen.</item>
/// <item><see cref="UiRenderer"/> lays the user interface over it, if there is any this frame.</item>
/// </list>
/// The modules do not know each other: this class hands the sky's images and the shade of solid
/// things to the lawn, the earth, the road and the buildings, and tells the lawn what ground the others cover.
/// </summary>
internal sealed class Renderer : IDisposable
{
    private readonly IWindow _window;
    private readonly VulkanContext _ctx;
    private readonly Swapchain _swapchain;
    private readonly FrameLoop _frameLoop;
    private readonly SceneTargets _scene;
    private readonly SolidShadows _shade;
    private readonly CloudSky _sky;
    private readonly EarthRenderer _earth;
    private readonly LawnRenderer _lawn;
    private readonly LandAround? _land;
    private readonly LandImages? _landImages;
    private readonly GpuTimer? _timer;
    private int _timedFrames;
    private readonly RoadRenderer? _road;
    /// <summary>How far from the camera paved ground is looked for, for the lawn to leave bare (m).</summary>
    private const float PavingReach = 90f;

    private readonly List<GroundRectangle> _pavingNear = [];
    private readonly BuildingRenderer? _buildings;
    private readonly PresentPass _presentPass;
    private readonly UiRenderer _ui;

    private bool _swapchainDirty;

    public string DeviceName => _ctx.DeviceName;

    /// <summary>Whether <see cref="RenderQuality.PathTraced"/> is available on this GPU.</summary>
    public bool SupportsPathTracing => _sky.SupportsPathTracing;

    /// <summary>How long the processor spent getting the worked ground ready in the last frame, and how many blocks of it were drawn.</summary>
    public TimeSpan EarthPrepareTime => _earth.PrepareTime;

    /// <inheritdoc cref="EarthPrepareTime"/>
    public int EarthBlocks => _earth.BlocksDrawn;

    /// <summary>Samples per pixel actually in use (the GPU may support fewer than were asked for).</summary>
    public int Samples => (int)_scene.Samples;

    /// <param name="samples">Samples per pixel wanted for anti-aliasing: 2, 4 or 8.</param>
    /// <param name="allowRayTracing">False to run without hardware ray tracing even if the GPU has it.</param>
    /// <param name="withRoad">False if no road will ever be drawn: nothing is set up for one.</param>
    /// <param name="withBuildings">False if no buildings will ever be drawn: nothing is set up for any.</param>
    /// <param name="font">The font of the user interface.</param>
    public Renderer(
        IWindow window, bool vsync, bool validation, int samples, bool allowRayTracing, bool withRoad, bool withBuildings, UiFont font,
        LandAround? land = null, bool profile = false, float fullDetail = 0f, bool farTiles = true)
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

        _shade = new SolidShadows(_ctx);
        _sky = new CloudSky(_ctx, _swapchain.Extent);
        _earth = new EarthRenderer(_ctx, _scene.Samples, SkyOverEarth(), _shade.Map);
        _land = land;
        _timer = profile ? new GpuTimer(_ctx) : null;
        _landImages = land is null ? null : new LandImages(_ctx, land);
        _lawn = new LawnRenderer(_ctx, _scene.Samples, SkyOverLawn(), _shade.Map, _earth.Map, land is null ? null : new LandForLawn(land, _landImages!), fullDetail > 0f, fullDetail > 0f ? fullDetail : 300f, farTiles);
        _road = withRoad ? new RoadRenderer(_ctx, _scene.Samples, SkyOverRoad(), _shade.Map) : null;
        _buildings = withBuildings ? new BuildingRenderer(_ctx, _scene.Samples, SkyOverBuildings(), _shade.Map) : null;
        _presentPass = new PresentPass(_ctx, _scene.Color, _sky.GroundLight, _swapchain.Format);
        _ui = new UiRenderer(_ctx, font, _swapchain.Format);
    }

    /// <summary>Call when the window's framebuffer size changed; the swapchain is rebuilt on the next frame.</summary>
    public void NotifyResized() => _swapchainDirty = true;

    /// <summary>Renders and presents one frame.</summary>
    /// <param name="skyTime">Simulation time of the sky in seconds.</param>
    /// <param name="lawnTime">Time in seconds that drives the trembling of the grass.</param>
    /// <param name="quality">Which cloud integrator to use. Falls back to fast if path tracing is not supported.</param>
    /// <param name="road">Where the road runs, or null for none. Ignored if the renderer was made without a road.</param>
    /// <param name="roadSurface">The state of the road's surface.</param>
    /// <param name="buildings">The buildings to draw, or null for none. Ignored if the renderer was made without buildings.</param>
    /// <param name="preview">Something not built, to show half seen through as it would be if it were, or null (see <see cref="BuildingRenderer.Record"/>). Shown only with the buildings.</param>
    /// <param name="earth">The ground as it has been worked, or null if it never has been.</param>
    /// <param name="drawLawn">False to show the sky alone: no lawn and no road.</param>
    /// <param name="ui">This frame's user interface, or null for none.</param>
    /// <param name="screenshotPath">If set, the frame is also saved to this PNG file.</param>
    /// <returns>False if nothing was drawn (swapchain had to be rebuilt, or the window has no area).</returns>
    public bool DrawFrame(
        Camera camera, Sun sun, WeatherSystem weather, float skyTime, RenderQuality quality,
        LawnSettings lawn, Wind wind, float lawnTime, RoadLayout? road, RoadSettings roadSurface, Estate? buildings, Estate? preview, Earth? earth, bool drawLawn,
        UiDrawList? ui = null, string? screenshotPath = null)
    {
        // Before the frame is begun: handing the GPU other buildings waits for the frames in flight.
        if (!drawLawn || _buildings is null)
        {
            buildings = null;
        }

        if (buildings is null || preview is { FaceCount: 0 })
        {
            preview = null;
        }

        if (_buildings is not null)
        {
            _buildings.Estate = buildings ?? Estate.Empty;
        }

        if (_swapchainDirty && !RecreateSwapchain())
        {
            return false;
        }

        if (!_frameLoop.TryBegin(screenshotPath, out Frame frame))
        {
            _swapchainDirty = true;
            return false;
        }

        _timer?.Begin(frame.CommandBuffer, frame.Slot);
        if (_timer is not null && ++_timedFrames % 300 == 0)
        {
            Log.Info(_timer.Report());
            Log.Info(_lawn.FarTilesReport());
        }

        if (_land is not null)
        {
            // The land follows the camera; what has come into it goes to the GPU before anything is drawn.
            _land.Update(new Vector2(camera.Position.X, camera.Position.Z));
            _landImages!.Update(in frame, _land);
            _timer?.Mark(frame.CommandBuffer, "land upload");
        }

        _sky.Record(in frame, camera, sun, weather, skyTime, quality);
        _timer?.Mark(frame.CommandBuffer, "sky");


        // The ground that has been worked: the GPU's picture of it is brought up to date before anything looks at it.
        _earth.Prepare(in frame, drawLawn ? earth : null, camera, (float)_swapchain.Extent.Width / _swapchain.Extent.Height);

        // The scene: the lawn starts it and leaves the road's strips of ground bare; the road fills
        // those in; the buildings come last. Each is told whether another follows and needs its depth.
        if (!drawLawn || _road is null)
        {
            road = null;
        }

        Span<PavedStrip> paved = stackalloc PavedStrip[PavedStrip.Most];
        int strips = 0;
        if (road is not null)
        {
            foreach ((float offset, float halfWidth) in road.Paved())
            {
                paved[strips++] = new PavedStrip(road.PointBeside(offset), road.Along, halfWidth);
            }
        }

        // ... and the ground the buildings' slabs cover, which it leaves bare as well: the nearest, if there are too many.
        bool haveBuildings = buildings is { FaceCount: > 0 };
        bool drawBuildings = haveBuildings || preview is not null;

        // The shade of solid things: whatever is solid draws itself as the sun sees it, and
        // everything drawn after is shaded by that.
        SolidShade shade = _shade.Begin(frame.CommandBuffer, camera, sun);
        bool anyShade = haveBuildings && _buildings!.RecordShade(in frame, in shade);
        anyShade |= _earth.RecordShade(in frame, in shade);
        _shade.End(frame.CommandBuffer);
        shade = shade with { Cast = anyShade };
        _timer?.Mark(frame.CommandBuffer, "solid shade");

        Span<PavedPatch> patches = stackalloc PavedPatch[PavedPatch.Most];
        int patchCount = 0;
        if (haveBuildings)
        {
            // Of all the paved ground there may be, only what the buildings near the camera have.
            buildings!.PavingNear(new Vector2(camera.Position.X, camera.Position.Z), PavingReach, _pavingNear);
            patchCount = NearestPaving(_pavingNear, camera.Position, patches);
        }

        // In the first frames, one a frame: the swatches the far ground takes its look from.
        _lawn.Bake(in frame, camera, sun, SkyOverLawn());
        _timer?.Mark(frame.CommandBuffer, "swatch bake");

        _lawn.Record(
            in frame, _scene, camera, sun, lawn, wind, lawnTime, SkyOverLawn(), in shade, paved[..strips], patches[..patchCount],
            drawLawn, othersFollow: drawBuildings, new WorkedGround(_earth.MapReach, EarthRenderer.MapSide, EarthRenderer.MapTexels), _timer);
        _earth.Record(in frame, _scene, camera, sun, SkyOverEarth(), in shade, othersFollow: road is not null || drawBuildings);
        _timer?.Mark(frame.CommandBuffer, "earth");
        if (road is not null)
        {
            _road!.Record(in frame, _scene, camera, sun, road, roadSurface, SkyOverRoad(), in shade, othersFollow: drawBuildings);
        }

        if (drawBuildings)
        {
            _buildings!.Record(in frame, _scene, camera, sun, SkyOverBuildings(), in shade, preview);
        }

        _timer?.Mark(frame.CommandBuffer, "road, buildings");

        // Final image, into the swapchain.
        Vk vk = _ctx.Vk;
        CommandBuffer cmd = frame.CommandBuffer;
        _scene.Color.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        ImageBarrier.Transition(vk, cmd, frame.SwapchainImage, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal);
        ColorTarget.Begin(vk, cmd, frame.SwapchainView, _swapchain.Extent);
        _presentPass.Record(cmd, camera, sun, _sky.GroundLight, drawLawn);
        if (ui is not null)
        {
            _ui.Record(cmd, frame.Slot, ui);
        }
        ColorTarget.End(vk, cmd);
        _timer?.Mark(cmd, "present, ui");

        if (!_frameLoop.End(in frame))
        {
            _swapchainDirty = true;
        }

        return true;
    }

    /// <summary>Fills <paramref name="patches"/> with the paved rectangles nearest the camera, as the lawn takes them, and returns how many.</summary>
    private static int NearestPaving(IReadOnlyList<GroundRectangle> paving, Vector3 eye, Span<PavedPatch> patches)
    {
        Vector2 spot = new(eye.X, eye.Z);
        Span<float> distance = stackalloc float[patches.Length];
        int count = 0;
        foreach (GroundRectangle rectangle in paving)
        {
            float beyond = rectangle.Beyond(spot);
            int at = count;
            if (count == patches.Length)
            {
                if (beyond >= distance[count - 1])
                {
                    continue;   // further than every one kept
                }

                at = count - 1;
            }
            else
            {
                count++;
            }

            // Keep them in order of distance: move the further ones along and put this one in its place.
            while (at > 0 && distance[at - 1] > beyond)
            {
                distance[at] = distance[at - 1];
                patches[at] = patches[at - 1];
                at--;
            }

            distance[at] = beyond;
            patches[at] = new PavedPatch(rectangle.Centre, rectangle.Along, rectangle.HalfLength, rectangle.HalfWidth);
        }

        return count;
    }

    /// <summary>What the lawn is told about the sky: its picture and the light it lets through.</summary>
    private SkyOverLawn SkyOverLawn()
    {
        GroundLight light = _sky.GroundLight;
        return new SkyOverLawn(_sky.Image, light.Sun, light.Sky, light.Centre, light.Size, _sky.ClearSky);
    }

    /// <summary>What the earth is told about the sky: the same three pictures.</summary>
    private SkyOverEarth SkyOverEarth()
    {
        GroundLight light = _sky.GroundLight;
        return new SkyOverEarth(_sky.Image, light.Sun, light.Sky, light.Centre, light.Size);
    }

    /// <summary>What the road is told about the sky: the same three pictures.</summary>
    private SkyOverRoad SkyOverRoad()
    {
        GroundLight light = _sky.GroundLight;
        return new SkyOverRoad(_sky.Image, light.Sun, light.Sky, light.Centre, light.Size);
    }

    /// <summary>What the buildings are told about the sky: the same three pictures.</summary>
    private SkyOverBuildings SkyOverBuildings()
    {
        GroundLight light = _sky.GroundLight;
        return new SkyOverBuildings(_sky.Image, light.Sun, light.Sky, light.Centre, light.Size);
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
            _ui.SetColorFormat(_swapchain.Format);
        }

        _sky.Resize(_swapchain.Extent);
        _scene.Resize(_swapchain.Extent);
        _lawn.SetSky(SkyOverLawn());
        _earth.SetSky(SkyOverEarth());
        _road?.SetSky(SkyOverRoad());
        _buildings?.SetSky(SkyOverBuildings());
        _presentPass.SetSource(_scene.Color);

        _swapchainDirty = false;
        return true;
    }

    public void Dispose()
    {
        _ctx.WaitIdle();

        _ui.Dispose();
        _presentPass.Dispose();
        _buildings?.Dispose();
        _landImages?.Dispose();
        if (_timer is not null)
        {
            Log.Info(_timer.Report());
            _timer.Dispose();
        }
        _road?.Dispose();
        _lawn.Dispose();
        _earth.Dispose();
        _sky.Dispose();
        _shade.Dispose();
        _scene.Dispose();
        _frameLoop.Dispose();
        _swapchain.Dispose();
        _ctx.Dispose();
    }
}
