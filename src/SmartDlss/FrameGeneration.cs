using System.Numerics;
using Silk.NET.Vulkan;
using SmartDlss.Streamline;
using SmartEngine;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;

namespace SmartDlss;

/// <summary>
/// NVIDIA DLSS Frame Generation, through NVIDIA Streamline, in C# alone: between each two frames
/// the game draws, up to five more are made from them and shown (2x to 6x on the GPUs that can),
/// with NVIDIA Reflex keeping the game's frames from queueing up.
/// <para>
/// Streamline stands in for Vulkan's loader: it is started first (<see cref="Start"/>), Vulkan is
/// taken from its interposer (<see cref="VulkanLibrary"/>), and it makes the device, the swapchain
/// and presents. Each frame it is told where the frame is (<see cref="FrameStarts"/> and on), the
/// camera, and the frame's depth, motion and picture before the interface is laid over it
/// (<see cref="Describe"/>). Nothing of NVIDIA's is kept in the repository: Streamline's libraries
/// (sl.interposer.dll, sl.common.dll, sl.dlss_g.dll, sl.reflex.dll, sl.pcl.dll, nvngx_dlssg.dll,
/// NvLowLatencyVk.dll) are found beside the game, or in a folder named by SMARTCORE_STREAMLINE.
/// </para>
/// </summary>
public sealed unsafe class FrameGeneration : IDisposable
{
    private readonly Sl _sl;
    private VulkanContext? _ctx;
    private SlViewport _viewport = new(0);
    private nint _token;
    private bool _ready;
    private bool _shutDown;
    private int _multiplier = 1;
    private bool _paused;
    private bool _statusTold;
    private uint _shown;
    private long _shownInAll, _drawnInAll;

    // The camera as it was last frame, its place apart (so that the matrices stay near the eye, and precise).
    private bool _seenBefore;
    private Vector3 _lastEye, _lastForward, _lastUp;
    private Matrix4x4 _lastProjection;

    private readonly SlResource* _resources;
    private readonly SlResourceTag* _tags;

    private FrameGeneration(Sl sl)
    {
        _sl = sl;
        _resources = (SlResource*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)(sizeof(SlResource) * 3));
        _tags = (SlResourceTag*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)(sizeof(SlResourceTag) * 3));
    }

    /// <summary>
    /// Starts Streamline, before anything of Vulkan's is called; null if it cannot be (why not in
    /// <paramref name="why"/>), and Vulkan is then taken from the system as usual.
    /// </summary>
    public static FrameGeneration? Start(out string? why)
    {
        string folder = Environment.GetEnvironmentVariable("SMARTCORE_STREAMLINE") is { Length: > 0 } named
            ? Path.GetFullPath(named)
            : AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        Sl? sl = Sl.Start(folder, out why);
        if (sl is null)
        {
            return null;
        }

        Log.Info($"Frame generation: NVIDIA Streamline started from {sl.Path}.");
        return new FrameGeneration(sl);
    }

    /// <summary>The library Vulkan is to be taken from: Streamline's interposer.</summary>
    public string VulkanLibrary => _sl.Path;

    /// <summary>Null if frames can be generated here; otherwise why not. Known once the device is made (<see cref="DeviceReady"/>).</summary>
    public string? Unavailable { get; private set; } = "the device is not made yet";

    /// <summary>The most frames shown for each one drawn: 2 to 6 (1 where none can be made).</summary>
    public int MostMultiplier { get; private set; } = 1;

    /// <summary>Frames shown for each one drawn: 1 for none generated, up to <see cref="MostMultiplier"/>.</summary>
    public int Multiplier
    {
        get => _multiplier;
        set
        {
            int wanted = Math.Clamp(value, 1, MostMultiplier);
            if (wanted != _multiplier)
            {
                _multiplier = wanted;
                Apply();
            }
        }
    }

    /// <summary>True while frames are being generated.</summary>
    public bool Active => _ready && _multiplier > 1;

    /// <summary>
    /// Takes the device Streamline made (through its interposer): whether frame generation can run
    /// on it, its functions, Reflex turned on.
    /// </summary>
    public void DeviceReady(VulkanContext ctx)
    {
        _ctx = ctx;
        Unavailable = Check(ctx);
        if (Unavailable is not null)
        {
            Log.Info($"Frame generation: unavailable: {Unavailable}.");
            return;
        }

        SlReflexOptions reflex = new() { Header = new SlHeader(SlReflexOptions.TypeId, 1), Mode = 1 };
        SlResult result = _sl.ReflexSetOptions(&reflex);
        if (result != SlResult.Ok)
        {
            Log.Warn($"Frame generation: Reflex could not be turned on: {result}.");
        }

        SlFrameGenerationState state = new() { Header = new SlHeader(SlFrameGenerationState.TypeId, 4) };
        SlViewport viewport = _viewport;
        _sl.FrameGenerationGetState(&viewport, &state, null);
        MostMultiplier = (int)Math.Max(state.NumFramesToGenerateMax, 1u) + 1;
        _ready = true;
        Log.Info($"Frame generation: up to {MostMultiplier}x on {ctx.DeviceName}.");
    }

    private string? Check(VulkanContext ctx)
    {
        SlAdapterInfo adapter = new() { Header = new SlHeader(SlAdapterInfo.TypeId, 1), VkPhysicalDevice = ctx.PhysicalDevice.Handle };
        SlResult supported = _sl.IsFeatureSupported(SlFeature.FrameGeneration, &adapter);
        if (supported != SlResult.Ok)
        {
            return supported switch
            {
                SlResult.ErrorDriverOutOfDate => "the NVIDIA driver is too old",
                SlResult.ErrorOSOutOfDate => "Windows is too old",
                SlResult.ErrorOSDisabledHWS => "hardware-accelerated GPU scheduling is off in Windows' display settings",
                SlResult.ErrorNoSupportedAdapterFound or SlResult.ErrorAdapterNotSupported => "it needs an NVIDIA RTX 40 or 50 series GPU",
                _ => $"Streamline says {supported}",
            };
        }

        SlFeatureRequirements requirements = new() { Header = new SlHeader(SlFeatureRequirements.TypeId, 2) };
        if (_sl.GetFeatureRequirements(SlFeature.FrameGeneration, &requirements) == SlResult.Ok)
        {
            if ((requirements.Flags & SlFeatureRequirements.VulkanSupported) == 0)
            {
                return "this version of it does not run on Vulkan";
            }

            Log.Info($"Frame generation: driver {requirements.DriverVersionDetected} (needs {requirements.DriverVersionRequired}), "
                + $"Windows {requirements.OsVersionDetected} (needs {requirements.OsVersionRequired})"
                + ((requirements.Flags & SlFeatureRequirements.VSyncOffRequired) != 0 ? "; vertical sync must be off" : string.Empty));
        }

        return _sl.FindFeatureFunctions();
    }

    /// <summary>Tells Streamline the multiplier now wanted (off while <see cref="Pause"/>d).</summary>
    private void Apply()
    {
        if (!_ready)
        {
            return;
        }

        bool on = _multiplier > 1 && !_paused;
        SlFrameGenerationOptions options = new()
        {
            Header = new SlHeader(SlFrameGenerationOptions.TypeId, 5),
            Mode = on ? SlFrameGenerationMode.On : SlFrameGenerationMode.Off,
            NumFramesToGenerate = (uint)Math.Max(_multiplier - 1, 1),
            Flags = SlFrameGenerationFlags.RetainResourcesWhenOff,
        };
        SlViewport viewport = _viewport;
        SlResult result = _sl.FrameGenerationSetOptions(&viewport, &options);
        if (result != SlResult.Ok)
        {
            Log.Warn($"Frame generation: could not be set to {_multiplier}x: {result}.");
        }
        else if (!_paused)
        {
            Log.Info(on ? $"Frame generation: {_multiplier}x." : "Frame generation: off.");
        }
    }

    /// <summary>Turns frame generation off for a while (before the swapchain is made again), or back on.</summary>
    public void Pause(bool paused)
    {
        if (paused != _paused)
        {
            _paused = paused;
            Apply();
        }
    }

    /// <summary>A frame begins, before the input is read: a token for it, Reflex's wait, and the mark.</summary>
    public void FrameStarts()
    {
        if (!_ready)
        {
            return;
        }

        nint token;
        if (_sl.GetNewFrameToken(&token, null) != SlResult.Ok)
        {
            return;
        }

        _token = token;
        _sl.ReflexSleep(_token);
        _sl.SetMarker(SlMarker.SimulationStart, _token);
    }

    /// <summary>The frame's simulation is done and its drawing is being recorded.</summary>
    public void RenderingStarts()
    {
        if (_ready && _token != 0)
        {
            _sl.SetMarker(SlMarker.SimulationEnd, _token);
            _sl.SetMarker(SlMarker.RenderSubmitStart, _token);
        }
    }

    /// <summary>
    /// Tells Streamline of the frame being drawn: the camera, and the images frames are made from -
    /// each pixel's depth and motion (render pixels, from now to then, the camera's motion only), at
    /// the size the scene is drawn; and the picture before the interface, at the window's size. Each
    /// must stay as it is until the frame is presented, in the layout given.
    /// </summary>
    /// <param name="jitter">How far the scene was moved this frame, in render pixels (as an upscaler gives it).</param>
    public void Describe(
        CommandBuffer cmd, Camera camera, Vector2 jitter, bool reset,
        GpuImage depth, GpuImage motion, Extent2D render, GpuImage picture, ImageLayout pictureLayout)
    {
        if (!_ready || _token == 0)
        {
            return;
        }

        float aspect = (float)render.Width / render.Height;
        Vector3 eye = camera.Position, forward = camera.Forward, up = camera.Up;
        Matrix4x4 projection = camera.Unjittered(aspect);
        bool continues = !reset && _seenBefore && Vector3.Distance(eye, _lastEye) < 25f && projection == _lastProjection;
        Vector3 lastEye = continues ? _lastEye - eye : Vector3.Zero;
        Matrix4x4 now = Matrix4x4.CreateLookAt(Vector3.Zero, forward, up) * projection;
        Matrix4x4 then = continues ? Matrix4x4.CreateLookAt(lastEye, lastEye + _lastForward, _lastUp) * _lastProjection : now;
        Matrix4x4.Invert(now, out Matrix4x4 fromNow);
        Matrix4x4 toPrevious = fromNow * then;
        Matrix4x4.Invert(toPrevious, out Matrix4x4 fromPrevious);
        Matrix4x4.Invert(projection, out Matrix4x4 clipToView);
        _seenBefore = true;
        _lastEye = eye;
        _lastForward = forward;
        _lastUp = up;
        _lastProjection = projection;

        SlConstants constants = new()
        {
            Header = new SlHeader(SlConstants.TypeId, 2),
            CameraViewToClip = projection,
            ClipToCameraView = clipToView,
            ClipToLensClip = Matrix4x4.Identity,
            ClipToPrevClip = toPrevious,
            PrevClipToClip = fromPrevious,
            JitterOffset = -jitter,
            MotionVectorScale = new Vector2(1f / render.Width, 1f / render.Height),
            CameraPinholeOffset = Vector2.Zero,
            CameraPosition = eye,
            CameraUp = up,
            CameraRight = camera.Right,
            CameraForward = forward,
            CameraNear = Camera.NearPlane,
            CameraFar = Camera.FarPlane,
            CameraFov = camera.FovY,
            CameraAspectRatio = aspect,
            MotionVectorsInvalidValue = 0f,
            DepthInverted = SlConstants.False,
            CameraMotionIncluded = SlConstants.True,
            MotionVectors3D = SlConstants.False,
            Reset = continues ? SlConstants.False : SlConstants.True,
            OrthographicProjection = SlConstants.False,
            MotionVectorsDilated = SlConstants.False,
            MotionVectorsJittered = SlConstants.False,
            MinRelativeLinearDepthObjectSeparation = 40f,
        };
        SlViewport viewport = _viewport;
        _sl.SetConstants(&constants, _token, &viewport);

        _resources[0] = Resource(depth, ImageLayout.ShaderReadOnlyOptimal);
        _resources[1] = Resource(motion, ImageLayout.ShaderReadOnlyOptimal);
        _resources[2] = Resource(picture, pictureLayout);
        _tags[0] = Tag(&_resources[0], SlBuffer.Depth);
        _tags[1] = Tag(&_resources[1], SlBuffer.MotionVectors);
        _tags[2] = Tag(&_resources[2], SlBuffer.HudlessColor);
        SlResult result = _sl.SetTagForFrame(_token, &viewport, _tags, 3, cmd.Handle);
        if (result != SlResult.Ok && !_statusTold)
        {
            _statusTold = true;
            Log.Warn($"Frame generation: the frame's images could not be handed over: {result}.");
        }
    }

    private static SlResource Resource(GpuImage image, ImageLayout layout) => new()
    {
        Header = new SlHeader(SlResource.TypeId, 1),
        ResourceType = 0,
        Native = image.Handle.Handle,
        View = image.View.Handle,
        State = (uint)layout,
        Width = image.Extent.Width,
        Height = image.Extent.Height,
        NativeFormat = (uint)image.Format,
        MipLevels = 1,
        ArrayLayers = 1,
        Usage = (uint)image.Usage,
    };

    private static SlResourceTag Tag(SlResource* resource, uint type) => new()
    {
        Header = new SlHeader(SlResourceTag.TypeId, 1),
        Resource = resource,
        BufferType = type,
        Lifecycle = 1,   // valid until the frame is presented
    };

    /// <summary>The frame's drawing is submitted and it is about to be presented.</summary>
    public void Presenting()
    {
        if (_ready && _token != 0)
        {
            _sl.SetMarker(SlMarker.RenderSubmitEnd, _token);
            _sl.SetMarker(SlMarker.PresentStart, _token);
        }
    }

    /// <summary>The frame was presented: the mark, and how many frames went to the screen with it.</summary>
    public void Presented()
    {
        if (!_ready || _token == 0)
        {
            return;
        }

        _sl.SetMarker(SlMarker.PresentEnd, _token);
        _token = 0;
        SlFrameGenerationState state = new() { Header = new SlHeader(SlFrameGenerationState.TypeId, 4) };
        SlViewport viewport = _viewport;
        if (_sl.FrameGenerationGetState(&viewport, &state, null) != SlResult.Ok)
        {
            return;
        }

        _shown += state.NumFramesActuallyPresented;
        _shownInAll += state.NumFramesActuallyPresented;
        _drawnInAll++;
        if (Active && state.Status != 0 && !_statusTold)
        {
            _statusTold = true;
            Log.Warn($"Frame generation: not working (status {state.Status}: {Status(state.Status)}).");
        }
    }

    private static string Status(uint status) => status switch
    {
        1 => "the window is too small",
        2 => "Reflex was not seen running",
        4 => "the swapchain's format is not one it takes",
        8 => "the camera's constants are not right",
        _ => "see Streamline's log",
    };

    /// <summary>How many frames went to the screen since this was last asked (drawn and generated).</summary>
    public int TakeFramesShown()
    {
        int shown = (int)_shown;
        _shown = 0;
        return shown;
    }

    /// <summary>
    /// Lets go of what frame generation keeps on the GPU: when the game ends, before anything else of
    /// NVIDIA's (DLSS) shuts down the library both use. The device must be idle.
    /// </summary>
    public void Release()
    {
        if (_ready)
        {
            _ready = false;
            SlViewport viewport = _viewport;
            _sl.FreeResources(SlFeature.FrameGeneration, &viewport);
        }
    }

    /// <summary>Shuts Streamline down: after the swapchain is let go of, before the device is.</summary>
    public void Dispose()
    {
        if (_shutDown)
        {
            return;
        }

        _shutDown = true;
        if (_drawnInAll > 0)
        {
            Log.Info($"Frame generation: {_shownInAll} frames shown for {_drawnInAll} drawn.");
        }

        Release();
        _sl.Shutdown();
        System.Runtime.InteropServices.NativeMemory.Free(_resources);
        System.Runtime.InteropServices.NativeMemory.Free(_tags);
    }
}
