using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartDlss.Ngx;
using SmartEngine;
using SmartEngine.Graphics.Upscaling;
using SmartEngine.Graphics.Vulkan;

namespace SmartDlss;

/// <summary>
/// One of DLSS's modes as an upscaler. Each frame the scene's samples are averaged into one colour
/// a pixel (SmartEngine's Shaders/upscale_resolve.comp, as the render-scale upscalers do), and DLSS
/// is handed that, each pixel's depth and motion (SceneMotion) and the camera's jitter; it makes the
/// picture at the window's size from this frame and what it kept of the ones before, recorded into
/// the frame's own command buffer.
/// </summary>
public sealed unsafe class DlssUpscaler : IUpscaler
{
    private readonly DlssRuntime _runtime;
    private readonly VulkanContext _ctx;

    private bool _made;
    private DescriptorSetLayout _resolveLayout;
    private DescriptorSet _resolveSet;
    private PipelineLayout _resolvePipelineLayout;
    private Pipeline _resolvePipeline;

    private GpuImage? _colour, _output;
    private Extent2D _render, _picture;
    private NgxParameters _parameters;
    private nint _feature;
    private bool _failed;

    /// <summary>The images handed to DLSS, kept where they do not move: colour, output, depth, motion.</summary>
    private readonly NgxResourceVk* _resources;

    /// <summary>
    /// The jitter's sign as DLSS is told it: the shift of the projection, the opposite of where the
    /// samples sit. (Measured against a supersampled still: told the other way on either axis, DLSS
    /// Quality's picture is further from it.)
    /// </summary>
    private static readonly Vector2 JitterSign = new(-1f, -1f);

    [StructLayout(LayoutKind.Sequential)]
    private struct ResolveConstants
    {
        public int Width, Height;
        public float Exposure;
    }

    internal DlssUpscaler(DlssRuntime runtime, DlssMode mode)
    {
        _runtime = runtime;
        _ctx = runtime.Context;
        Mode = mode;
        _resources = (NgxResourceVk*)NativeMemory.AllocZeroed((nuint)(sizeof(NgxResourceVk) * 4));
        runtime.Join();
    }

    public DlssMode Mode { get; }

    public string Id => Mode switch
    {
        DlssMode.Dlaa => "dlss-dlaa",
        DlssMode.Quality => "dlss-quality",
        DlssMode.Balanced => "dlss-balanced",
        DlssMode.Performance => "dlss-performance",
        _ => "dlss-ultra-performance",
    };

    public string Name => Mode switch
    {
        DlssMode.Dlaa => "DLSS DLAA",
        DlssMode.Quality => "DLSS Quality",
        DlssMode.Balanced => "DLSS Balanced",
        DlssMode.Performance => "DLSS Performance",
        _ => "DLSS Ultra Performance",
    };

    public string Description => Mode switch
    {
        DlssMode.Dlaa => "NVIDIA DLSS at the window's size: the scene's edges and fine blades smoothed from this frame and the ones before.",
        DlssMode.Quality => "NVIDIA DLSS: the scene drawn at about two thirds of the window's size each way, rebuilt at full size from this frame and the ones before.",
        DlssMode.Balanced => "NVIDIA DLSS: the scene drawn at about 58% of the window's size each way, rebuilt at full size from this frame and the ones before.",
        DlssMode.Performance => "NVIDIA DLSS: the scene drawn at half the window's size each way, rebuilt at full size from this frame and the ones before.",
        _ => "NVIDIA DLSS: the scene drawn at a third of the window's size each way, rebuilt at full size: the fastest, the softest.",
    };

    public string? Unavailable => _failed ? "DLSS failed here (see the log)" : _runtime.Unavailable;

    public UpscalerNeeds Needs => UpscalerNeeds.Jitter | UpscalerNeeds.MotionVectors;

    public GpuImage? Output => _feature != 0 ? _output : null;

    public Extent2D RenderSize(Extent2D output) => _runtime.RenderSize(output, Mode);

    public Vector2 Jitter(long frame) => UpscalerJitter.Halton(frame, _render, _picture);

    /// <summary>Its pipeline for averaging the scene's samples: made when it is first taken into use.</summary>
    private void Make()
    {
        if (_made)
        {
            return;
        }

        _made = true;
        _resolveLayout = Descriptors.CreateLayout(
            _ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit));
        _resolveSet = Descriptors.Allocate(_ctx, _resolveLayout);
        _resolvePipelineLayout = PipelineFactory.CreateLayout(_ctx, ShaderStageFlags.ComputeBit, (uint)sizeof(ResolveConstants), _resolveLayout);
        _resolvePipeline = PipelineFactory.CreateCompute(
            _ctx, _resolvePipelineLayout, ShaderLibrary.Load(typeof(ShaderLibrary).Assembly, "upscale_resolve.comp.spv"));
    }

    public void Resize(SceneTargets scene, Extent2D output)
    {
        if (_runtime.Unavailable is not null)
        {
            return;
        }

        Make();
        Release();
        _render = scene.Extent;
        _picture = output;
        _colour = new GpuImage(_ctx, new Extent3D(_render.Width, _render.Height, 1), Format.R16G16B16A16Sfloat, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit);
        // (DLSS clears its output itself at times: it must be one that can be cleared.)
        _output = new GpuImage(
            _ctx, new Extent3D(_picture.Width, _picture.Height, 1), Format.R16G16B16A16Sfloat,
            ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit);
        Descriptors.WriteSampledImage(_ctx, _resolveSet, 0, scene.Color, _ctx.Samplers.NearestClamp);
        Descriptors.WriteStorageImage(_ctx, _resolveSet, 1, _colour);
        _resources[0] = Resource(_colour, writes: false);
        _resources[1] = Resource(_output, writes: true);

        NgxCore core = _runtime.Core;
        if (_parameters.IsNull)
        {
            nint parameters;
            int allocated = core.AllocateParameters(&parameters);
            if (NgxResult.Failed(allocated) || parameters == 0)
            {
                Fail($"its parameters could not be made: {NgxResult.Describe(allocated)}");
                return;
            }

            _parameters = new NgxParameters(parameters);
        }

        NgxParameters p = _parameters;
        p.Set("CreationNodeMask"u8, 1u);
        p.Set("VisibilityNodeMask"u8, 1u);
        p.Set("Width"u8, _render.Width);
        p.Set("Height"u8, _render.Height);
        p.Set("OutWidth"u8, _picture.Width);
        p.Set("OutHeight"u8, _picture.Height);
        p.Set("PerfQualityValue"u8, (int)DlssRuntime.Quality(Mode));
        p.Set("DLSS.Feature.Create.Flags"u8, (int)(NgxDlssFlags.IsHdr | NgxDlssFlags.MotionVectorsLowRes | NgxDlssFlags.AutoExposure));
        p.Set("DLSS.Enable.Output.Subrects"u8, 0);

        // The presets NVIDIA's library puts in where an application names none (its default for each mode, marked as such).
        p.Set("DLSS.Hint.Render.Preset.DLAA"u8, 0x8000000Bu);
        p.Set("DLSS.Hint.Render.Preset.Quality"u8, 0x8000000Bu);
        p.Set("DLSS.Hint.Render.Preset.Balanced"u8, 0x8000000Bu);
        p.Set("DLSS.Hint.Render.Preset.Performance"u8, 0x8000000Du);
        p.Set("DLSS.Hint.Render.Preset.UltraQuality"u8, 0x8000000Bu);
        p.Set("DLSS.Hint.Render.Preset.UltraPerformance"u8, 0x8000000Cu);

        CommandBuffer cmd = _ctx.BeginImmediate();
        _colour.Transition(cmd, ImageLayout.General);
        _output.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        nint feature;
        int created = core.CreateFeature(_ctx.Device.Handle, cmd.Handle, NgxFeature.SuperSampling, p.Handle, &feature);
        _ctx.SubmitImmediate(cmd);
        if (NgxResult.Failed(created) || feature == 0)
        {
            Fail($"DLSS could not be made for {_render.Width}x{_render.Height} -> {_picture.Width}x{_picture.Height}: {NgxResult.Describe(created)}");
            return;
        }

        _feature = feature;

        // What stays the same from frame to frame: nothing of the inputs is cut out, nothing more is given.
        p.Set("DLSS.Input.Color.Subrect.Base.X"u8, 0u);
        p.Set("DLSS.Input.Color.Subrect.Base.Y"u8, 0u);
        p.Set("DLSS.Input.Depth.Subrect.Base.X"u8, 0u);
        p.Set("DLSS.Input.Depth.Subrect.Base.Y"u8, 0u);
        p.Set("DLSS.Input.MV.Subrect.Base.X"u8, 0u);
        p.Set("DLSS.Input.MV.Subrect.Base.Y"u8, 0u);
        p.Set("DLSS.Output.Subrect.Base.X"u8, 0u);
        p.Set("DLSS.Output.Subrect.Base.Y"u8, 0u);
        p.Set("DLSS.Render.Subrect.Dimensions.Width"u8, _render.Width);
        p.Set("DLSS.Render.Subrect.Dimensions.Height"u8, _render.Height);
        p.Set("TransparencyMask"u8, (void*)null);
        p.Set("ExposureTexture"u8, (void*)null);
        p.Set("DLSS.Input.Bias.Current.Color.Mask"u8, (void*)null);
        p.Set("DLSS.Pre.Exposure"u8, 1f);
        p.Set("DLSS.Exposure.Scale"u8, 1f);
        p.Set("DLSS.Indicator.Invert.X.Axis"u8, 0);
        p.Set("DLSS.Indicator.Invert.Y.Axis"u8, 0);
        p.Set("Sharpness"u8, 0f);
        // Motion in render pixels, from where a spot is now to where it was (SceneMotion): as DLSS takes it.
        // (Measured with the camera turning: flipped, the picture smears; left out, it breaks into blocks.)
        p.Set("MV.Scale.X"u8, 1f);
        p.Set("MV.Scale.Y"u8, 1f);
        Log.Info($"DLSS: {Name}: the scene drawn at {_render.Width}x{_render.Height} for {_picture.Width}x{_picture.Height}.");
    }

    public bool Record(CommandBuffer cmd, in UpscalerFrame frame)
    {
        if (_feature == 0 || _colour is null || _output is null || frame.Motion is null || frame.Depth is null)
        {
            return false;
        }

        Vk vk = _ctx.Vk;

        // The samples of each pixel, averaged into one colour (each weighted down the brighter it is, and the weights undone).
        _colour.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _resolvePipeline);
        DescriptorSet set = _resolveSet;
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _resolvePipelineLayout, 0, 1, &set, 0, (uint*)null);
        ResolveConstants resolve = new() { Width = (int)_render.Width, Height = (int)_render.Height, Exposure = frame.Exposure };
        vk.CmdPushConstants(cmd, _resolvePipelineLayout, ShaderStageFlags.ComputeBit, 0, (uint)sizeof(ResolveConstants), &resolve);
        vk.CmdDispatch(cmd, (_render.Width + 7) / 8, (_render.Height + 7) / 8, 1);
        _colour.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _output.Transition(cmd, ImageLayout.General);

        _resources[2] = Resource(frame.Depth, writes: false);
        _resources[3] = Resource(frame.Motion, writes: false);
        NgxParameters p = _parameters;
        p.Set("Color"u8, &_resources[0]);
        p.Set("Output"u8, &_resources[1]);
        p.Set("Depth"u8, &_resources[2]);
        p.Set("MotionVectors"u8, &_resources[3]);
        p.Set("Jitter.Offset.X"u8, frame.Jitter.X * JitterSign.X);
        p.Set("Jitter.Offset.Y"u8, frame.Jitter.Y * JitterSign.Y);
        p.Set("Reset"u8, frame.Reset ? 1 : 0);
        p.Set("FrameTimeDeltaInMsec"u8, frame.FrameSeconds * 1000f);

        int result = _runtime.Core.EvaluateFeature(cmd.Handle, _feature, p.Handle, 0);
        _output.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        if (NgxResult.Failed(result))
        {
            Fail($"DLSS could not make the picture: {NgxResult.Describe(result)}");
            return false;
        }

        return true;
    }

    private static NgxResourceVk Resource(GpuImage image, bool writes) => new()
    {
        ImageView = image.View.Handle,
        Image = image.Handle.Handle,
        Range = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1),
        Format = image.Format,
        Width = image.Extent.Width,
        Height = image.Extent.Height,
        Type = 0,
        ReadWrite = writes ? (byte)1 : (byte)0,
    };

    private void Fail(string why)
    {
        Log.Error($"DLSS: {Name}: {why}");
        _failed = true;
    }

    public void Release()
    {
        if (_feature != 0)
        {
            _runtime.Core.ReleaseFeature(_feature);
            _feature = 0;
        }

        _colour?.Dispose();
        _output?.Dispose();
        _colour = _output = null;
    }

    public void Dispose()
    {
        Release();
        if (!_parameters.IsNull)
        {
            _runtime.Core.DestroyParameters(_parameters.Handle);
            _parameters = default;
        }

        if (_made)
        {
            Vk vk = _ctx.Vk;
            vk.DestroyPipeline(_ctx.Device, _resolvePipeline, null);
            vk.DestroyPipelineLayout(_ctx.Device, _resolvePipelineLayout, null);
            Descriptors.Free(_ctx, _resolveSet);
            vk.DestroyDescriptorSetLayout(_ctx.Device, _resolveLayout, null);
        }

        NativeMemory.Free(_resources);
        _runtime.Leave();
    }
}
