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
/// The sky as the lawn needs it: four images that whoever draws the sky hands over each frame
/// (described in <c>Shaders/include/daylight.glsl</c>). The lawn knows nothing else about the sky.
/// </summary>
/// <param name="Image">The sky as the camera sees it: radiance for every pixel of the screen.</param>
/// <param name="SunOnGround">Top-down map of the sunlight arriving on the ground, cloud shadows included.</param>
/// <param name="SkyOnGround">Top-down map of the light arriving on the ground from the rest of the sky.</param>
/// <param name="LightCentre">World position (x, z) of the middle of the two maps, in metres.</param>
/// <param name="LightSize">Length of the maps' side in metres.</param>
/// <param name="ClearSky">The sky without its clouds, by direction (daylight.glsl, clearSkyIn): what far land fades into through the air.</param>
public readonly record struct SkyOverLawn(
    GpuImage Image, GpuImage SunOnGround, GpuImage SkyOnGround, Vector2 LightCentre, float LightSize, GpuImage ClearSky);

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
    private readonly GroundSwatches _swatches;
    private readonly GrassField _bakeField;
    private readonly LawnResources _bakeLawn;
    private readonly UniformBlock<FrameUniforms> _bakeUniforms;
    private int _framesSinceMade = -1;
    private readonly FarTiles _far;
    private bool _farOn;
    private readonly bool _farAllowed;
    private readonly GrassField _farField;
    private readonly LawnResources _farLawn;
    private readonly UniformBlock<FrameUniforms>[] _farUniforms = new UniformBlock<FrameUniforms>[FarTiles.MostPerFrame];
    private readonly ShadowPass _farShadowPass;
    private readonly List<FarTiles.Job> _farJobs = [];

    /// <summary>The far tiles' pictures' tiles of lawn being worked out at once: one for each of the processor's cores (up to 16).</summary>
    private readonly GrassField.FarListing[] _farListings =
        Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount, 2, 16)).Select(_ => new GrassField.FarListing()).ToArray();
    private readonly LawnMapPass _lawnMapPass;
    private readonly GrassField _field;
    private readonly LawnResources _lawn;
    private readonly SkyInputs _sky;
    private readonly ShadowPass _shadowPass;
    private readonly ScenePass _scenePass;
    private readonly ScenePass _farScenePass;

    /// <param name="samples">Samples per pixel of the scene the lawn will be drawn into.</param>
    /// <param name="shadeMap">The map of the shade of solid things (<see cref="SolidShadows.Map"/>): what keeps the sun off the lawn besides the lawn itself.</param>
    /// <param name="workedGround">
    /// The picture of the ground that has been worked - dug, heaped up, raked bare - as <see cref="WorkedGround"/>
    /// describes it, or null if none ever is. What it holds may change from frame to frame.
    /// </param>
    /// <param name="farTiles">False to shade the far ground as it was before the far tiles: from what covers it, without drawing it.</param>
    public LawnRenderer(VulkanContext ctx, SampleCountFlags samples, in SkyOverLawn sky, GpuImage shadeMap, GpuImage? workedGround = null, ILawnLand? land = null, bool fullDetail = false, float fullReach = GrassField.FullDetailReach, bool farTiles = true)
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
        _field = new GrassField(ctx, fullDetail, fullReach);
        _swatches = new GroundSwatches(ctx, samples);
        _far = new FarTiles(ctx, FarTiles.Samples(samples));
        _farAllowed = !fullDetail;
        _farOn = farTiles && _farAllowed;
        _lawn = new LawnResources(ctx, _lawnMapPass.Map, _noise, _field, workedGround, landHeights, landCovers, _swatches.Image, _far);

        // The swatches are drawn with the lawn's own passes, from a tile list and per-frame data of their own.
        _bakeField = new GrassField(ctx, fullDetail: true, fullReach: 30f);
        _bakeLawn = new LawnResources(ctx, _lawnMapPass.Map, _noise, _bakeField, workedGround, landHeights, landCovers, _swatches.Image, _far);
        _bakeUniforms = new UniformBlock<FrameUniforms>(ctx);
        _sky = new SkyInputs(ctx, in sky);
        _shadowPass = new ShadowPass(ctx, frameLayout, _lawn, shadeMap);
        _scenePass = new ScenePass(ctx, frameLayout, _lawn, _shadowPass.SampleLayout, _sky.Layout, samples);

        // So are the far tiles' pictures, with a shadow map of their own that covers one tile at a time.
        _farField = new GrassField(ctx, forFarTiles: true);
        _farLawn = new LawnResources(ctx, _lawnMapPass.Map, _noise, _farField, workedGround, landHeights, landCovers, _swatches.Image, _far);
        for (int i = 0; i < _farUniforms.Length; i++)
        {
            _farUniforms[i] = new UniformBlock<FrameUniforms>(ctx);
        }

        _farShadowPass = new ShadowPass(ctx, frameLayout, _farLawn, shadeMap, FarTiles.ShadowMapSize);
        _farScenePass = new ScenePass(ctx, frameLayout, _farLawn, _farShadowPass.SampleLayout, _sky.Layout, FarTiles.Samples(samples));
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
        bool drawLawn = true, bool othersFollow = false, WorkedGround worked = default, GpuTimer? timer = null)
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
            Timing = new Vector4(time, _field.FullDetail ? 1f : 0f, 2f * tanHalfFov / extent.Height, _swatches.Ready && !_field.FullDetail ? 1f : 0f),

            SunDirection = new Vector4(toSun, 0f),
            GroundLight = new Vector4(sky.LightCentre, 1f / sky.LightSize, drawLawn ? 1f : 0f),
            Shadow = _field.FullDetail
                ? new Vector4(1f / SunShadow.MapSize, 1e9f, 2e9f, 0f)
                : new Vector4(1f / SunShadow.MapSize, GrassField.ShadowFadeStart, GrassField.ShadowEnd, 0f),

            Wind = new Vector4(wind.Direction, wind.Speed, wind.Gustiness),
            WindDrift = new Vector4(wind.Drift, 0f, 0f),

            // The camera moved by a fraction of a pixel (for an upscaler): the backdrop's rays turned with it, as the projection is.
            Capture = new Vector4(0f, -camera.Jitter.X * tanHalfFov * aspect, camera.Jitter.Y * tanHalfFov, 0f),

            Lawn = new Vector4(lawn.Vitality, lawn.Cover, lawn.Patchiness, lawn.MapTile),
            Growth = new Vector4(lawn.BladeLength, lawn.Thatch, lawn.Weeds, GrassLayer.Tufts.CellSize),
            Detail = _field.FullDetail
                ? new Vector4(1e9f, 2e9f, 1e9f, 2e9f)
                : _farOn
                    ? new Vector4(FarTiles.Start, FarTiles.Start + 0.5f, GrassLayer.Thatch.FadeStart, GrassLayer.Thatch.FadeEnd)
                    : new Vector4(GrassField.ThinningStart, GrassField.DrawDistance, GrassLayer.Thatch.FadeStart, GrassLayer.Thatch.FadeEnd),
        };

        uniforms.FlatCover = LawnCover.Of(lawn);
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
        timer?.Mark(cmd, "lawn map");

        // The far tiles' pictures that are due, then the lawn near, which shows them past it.
        Fades fades = _field.FullDetail ? Fades.None : _farOn ? Fades.GrassToTheEnd : Fades.AsMade;
        if (_farOn && drawLawn)
        {
            DrawFarTiles(in frame, in uniforms, camera, toSun, paved, patches, LawnCover.Of(lawn), time);
            timer?.Mark(cmd, "far tiles");
            uniforms.FarTiles = new Vector4(FarTiles.Start, FarTiles.Smallest, FarTiles.Sizes, _far.AnyShown ? FarTiles.Farthest : 0f);
            frameSet = _uniforms.Write(frame.Slot, in uniforms);
        }

        _shadowPass.Record(cmd, frameSet, lawnSet, _field.ShadowCasters, fades, shadowTexel, timer);
        _scenePass.Record(cmd, frameSet, lawnSet, _shadowPass.SampleSet, _sky.Set, targets, _field.View, fades, othersFollow: othersFollow || paved.Length > 0 || patches.Length > 0 || anyWorked, timer);
    }

    /// <summary>
    /// Draws the far tiles' pictures that are due this frame (FarTiles.Plan), as many as the budget
    /// allows: each with the lawn's own passes - its shadows where it has any, then its ground and blades -
    /// from the eye, its view fitted round the tile, lit and shaded as the lawn near is where it looks as
    /// far; and puts it into the atlas.
    /// </summary>
    private void DrawFarTiles(
        in Frame frame, in FrameUniforms live, Camera camera, Vector3 toSun, ReadOnlySpan<PavedStrip> paved, ReadOnlySpan<PavedPatch> patches,
        PackedCover flatCover, float time)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        CommandBuffer cmd = frame.CommandBuffer;
        Matrix4x4 viewProjection = live.ViewProjection;

        // A wider view round the camera's, half as wide again each way, whose tiles are drawn when there
        // is time, before they are turned to.
        float aspect = live.CameraRight.W / live.CameraUp.W;
        Matrix4x4 aroundProjection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.Min(camera.FovY * 1.4f, 2.8f), aspect * 2f, Camera.NearPlane, Camera.FarPlane);
        aroundProjection.M22 = -aroundProjection.M22;
        Matrix4x4 aroundView = Matrix4x4.CreateLookAt(camera.Position, camera.Position + camera.Forward, camera.Up) * aroundProjection;
        _far.Plan(camera.Position, in viewProjection, in aroundView, live.Timing.Z, toSun, _land, _farJobs);
        _farField.BeginFarTiles(frame.Slot);

        long spent = 0;
        int drawn = 0;
        float detailScale = FarTiles.DetailScale(live.Timing.Z);
        DescriptorSet lawnSet = _farLawn.Set(frame.Slot);
        PavedStrip[] pavedHere = paved.ToArray();
        PavedPatch[] patchesHere = patches.ToArray();
        ILawnLand? land = _land;

        // Working out which tiles of lawn a picture is drawn from is the processor's part, and the slow
        // one: several pictures' at once, one to a core; then they are drawn in turn while the budget lasts.
        for (int first = 0; first < _farJobs.Count && spent < _far.BudgetNow && drawn < _farUniforms.Length; first += _farListings.Length)
        {
            int batch = Math.Min(_farListings.Length, _farJobs.Count - first);
            Parallel.For(0, batch, i =>
            {
                FarTiles.Job job = _farJobs[first + i];
                Matrix4x4 jobViewProjection = job.ViewProjection;
                GrassField.CollectFarTile(
                    _farListings[i], job.Eye, in jobViewProjection, detailScale, toSun, land, flatCover, job.RegionMin, job.RegionMax, job.Span, pavedHere, patchesHere);
            });

            for (int i = 0; i < batch; i++)
            {
                if (spent >= _far.BudgetNow || drawn >= _farUniforms.Length || !DrawFarTile(in frame, in live, _farJobs[first + i], _farListings[i], drawn, lawnSet, detailScale, toSun, time, ref spent))
                {
                    break;
                }

                drawn++;
            }
        }

        _far.EndDrawing(frame.Slot);
        _farDrawn += drawn;
        _farFrames++;
        _farFilling += _far.AnyMissing ? 1 : 0;
        _farCpu += System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    /// <summary>Records one far tile's picture from its tiles of lawn (worked out already): its shadows, its ground and blades; and puts it into the atlas. False if the frame's list is full.</summary>
    private bool DrawFarTile(
        in Frame frame, in FrameUniforms live, in FarTiles.Job job, GrassField.FarListing listing, int drawn, DescriptorSet lawnSet, float detailScale,
        Vector3 toSun, float time, ref long spent)
    {
        CommandBuffer cmd = frame.CommandBuffer;
        if (!_farField.PlaceFarTile(listing, out FarTileLists lists))
        {
            return false;
        }

        spent += lists.Instances();
        Matrix4x4 sunViewProjection = SunShadow.Fit(toSun, lists.ShadowBoundsMin, lists.ShadowBoundsMax, out float shadowTexel, FarTiles.ShadowMapSize);
        FrameUniforms uniforms = live;
        uniforms.ViewProjection = job.ViewProjection;
        uniforms.SunViewProjection = sunViewProjection;
        uniforms.CameraPosition = new Vector4(job.Eye, 0f);
        uniforms.CameraRight = new Vector4(job.Right, job.Frustum.X);
        uniforms.CameraUp = new Vector4(job.Up, job.Frustum.Y);
        uniforms.CameraForward = new Vector4(job.Forward, 0f);
        uniforms.Resolution = new Vector4(FarTiles.PictureWidth, FarTiles.PictureHeight, 1f / FarTiles.PictureWidth, 1f / FarTiles.PictureHeight);
        uniforms.Timing = new Vector4(time, 0f, 2f * job.Frustum.X / FarTiles.PictureWidth, live.Timing.W);
        // Shadows from the picture's own map all through, as the lawn near has them.
        uniforms.Shadow = new Vector4(1f / FarTiles.ShadowMapSize, 1e9f, 2e9f, 0f);
        uniforms.Detail = new Vector4(1e9f, 2e9f, GrassLayer.Thatch.FadeStart, GrassLayer.Thatch.FadeEnd);
        uniforms.Capture = new Vector4(1f, job.Frustum.Z, job.Frustum.W, detailScale);
        uniforms.FarTiles = new Vector4(job.Far, 0f, 0f, 0f);

        DescriptorSet frameSet = _farUniforms[drawn].Write(frame.Slot, in uniforms);
        if (lists.Shadows)
        {
            _farShadowPass.Record(cmd, frameSet, lawnSet, lists.ShadowCasters, Fades.GrassToTheEnd, shadowTexel);
        }

        // (Its depth is kept: the picture is kept in three dimensions.)
        _farScenePass.Record(cmd, frameSet, lawnSet, _farShadowPass.SampleSet, _sky.Set, _far.Target, lists.View, Fades.GrassToTheEnd, othersFollow: true);
        _far.Drawn(cmd, in job, toSun);

        return true;
    }

    /// <summary>True if the far ground is drawn into kept pictures (FarTiles), false if shaded from what covers it. (Never in full detail.)</summary>
    public bool DrawsFarTiles
    {
        get => _farOn;
        set => _farOn = value && _farAllowed;
    }

    private long _farDrawn, _farFrames, _farFilling;
    private double _farCpu;

    /// <summary>The far tiles since the last report: how many pictures were drawn a frame, and the processor's time on them; then starts again.</summary>
    public string FarTilesReport()
    {
        string report = _farFrames == 0
            ? "far tiles: none"
            : $"far tiles: {(double)_farDrawn / _farFrames:0.00} pictures a frame, CPU {_farCpu / _farFrames:0.00} ms a frame; {_farFilling} frames with tiles in view not drawn yet; tiles {_far.Counts.Tiles}, in view {_far.Counts.InView}, pictures kept {_far.Counts.Kept} of {_far.Capacity}";
        _farDrawn = _farFrames = _farFilling = 0;
        _farCpu = 0;
        return report;
    }

    /// <summary>
    /// Makes the next of the ground swatches (GroundSwatches), until all are made: draws a square of one
    /// kind of ground from straight above in full detail, near the camera (where the sky's light maps
    /// reach), and makes it into its swatch. Call once a frame, after the sky's light is worked out and
    /// before the lawn is recorded; it does nothing once they are made.
    /// </summary>
    public void Bake(in Frame frame, Camera camera, Sun sun, in SkyOverLawn sky)
    {
        if (_swatches.Ready)
        {
            // What was only needed to make them goes once no frame in flight can still be using it.
            if (_framesSinceMade >= 0 && ++_framesSinceMade > FrameLoop.SlotCount + 1)
            {
                _swatches.Done();
                _framesSinceMade = -1;
            }

            return;
        }

        const float Height = 10f;
        float half = 0.5f * GroundSwatches.Drawn;
        Vector2 corner = new(MathF.Floor(camera.Position.X / GrassField.TileSize) * GrassField.TileSize + 40f, MathF.Floor(camera.Position.Z / GrassField.TileSize) * GrassField.TileSize + 40f);
        Vector3 middle = new(corner.X + half, 0f, corner.Y + half);
        Vector3 eye = middle + Vector3.UnitY * Height;
        Vector3 forward = -Vector3.UnitY, up = -Vector3.UnitZ, right = Vector3.UnitX;
        Matrix4x4 view = Matrix4x4.CreateLookAt(eye, middle, up);
        Matrix4x4 projection = Matrix4x4.CreateOrthographic(GroundSwatches.Drawn, GroundSwatches.Drawn, 0.1f, 4f * Height);
        projection.M22 = -projection.M22;
        Matrix4x4 viewProjection = view * projection;

        PackedCover cover = GroundSwatches.Kinds[_swatches.Next].Cover;
        Vector3 toSun = sun.Direction;
        _bakeField.Update(frame.Slot, eye, in viewProjection, toSun, default, default, null, cover);
        Matrix4x4 sunViewProjection = SunShadow.Fit(toSun, _bakeField.ShadowBoundsMin, _bakeField.ShadowBoundsMax, out float shadowTexel);

        SceneTargets target = _swatches.Target;
        Extent2D extent = target.Extent;
        FrameUniforms uniforms = new()
        {
            ViewProjection = viewProjection,
            SunViewProjection = sunViewProjection,
            CameraPosition = new Vector4(eye, 0f),
            CameraRight = new Vector4(right, 0f),
            CameraUp = new Vector4(up, 0f),
            CameraForward = new Vector4(forward, 0f),
            Resolution = new Vector4(extent.Width, extent.Height, 1f / extent.Width, 1f / extent.Height),
            Timing = new Vector4(0f, 1f, GroundSwatches.Drawn / extent.Height / Height, 0f),
            SunDirection = new Vector4(toSun, 0f),
            GroundLight = new Vector4(sky.LightCentre, 1f / sky.LightSize, 1f),
            Shadow = new Vector4(1f / SunShadow.MapSize, 1e9f, 2e9f, 0f),
            Lawn = new Vector4(0f, 0f, 0f, new LawnSettings().MapTile),
            Growth = new Vector4(0f, 0f, 0f, GrassLayer.Tufts.CellSize),
            Detail = new Vector4(1e9f, 2e9f, 1e9f, 2e9f),
            FlatCover = cover,
            Bake = new Vector4(1f, half, 0f, 0f),
        };

        CommandBuffer cmd = frame.CommandBuffer;
        DescriptorSet frameSet = _bakeUniforms.Write(frame.Slot, in uniforms);
        DescriptorSet lawnSet = _bakeLawn.Set(frame.Slot);
        _lawnMapPass.Record(cmd, frameSet);
        _shadowPass.Record(cmd, frameSet, lawnSet, _bakeField.ShadowCasters, Fades.None, shadowTexel);
        _scenePass.Record(cmd, frameSet, lawnSet, _shadowPass.SampleSet, _sky.Set, target, _bakeField.View, Fades.None, othersFollow: false);
        _swatches.Resolve(cmd);
        if (_swatches.Ready)
        {
            _framesSinceMade = 0;
        }
    }

    public void Dispose()
    {
        _farShadowPass.Dispose();
        foreach (UniformBlock<FrameUniforms> block in _farUniforms)
        {
            block.Dispose();
        }

        _farLawn.Dispose();
        _farField.Dispose();
        _far.Dispose();
        _bakeUniforms.Dispose();
        _bakeLawn.Dispose();
        _bakeField.Dispose();
        _swatches.Dispose();
        _farScenePass.Dispose();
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
