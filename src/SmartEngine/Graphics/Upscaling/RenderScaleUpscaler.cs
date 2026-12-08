using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartEngine.Graphics.Upscaling;

/// <summary>
/// The scene drawn smaller than the picture - a share of its size each way - and enlarged to it:
/// its samples averaged first (each weighted down the brighter it is, so a glint does not swamp a
/// pixel: Shaders/upscale_resolve.comp), then a Catmull-Rom curve through the 4 x 4 pixels round
/// each pixel on screen, kept within the 2 x 2 nearest so that edges do not ring
/// (Shaders/upscale_bicubic.comp). Faster, softer. Makes its own HDR picture, as a vendor's
/// upscaler does: the camera's last step only tone maps it.
/// </summary>
public sealed unsafe class RenderScaleUpscaler : IUpscaler
{
    private readonly VulkanContext _ctx;
    private DescriptorSetLayout _resolveLayout, _enlargeLayout;
    private DescriptorSet _resolveSet, _enlargeSet;
    private PipelineLayout _resolvePipelineLayout, _enlargePipelineLayout;
    private Pipeline _resolvePipeline, _enlargePipeline;
    private bool _made;
    private GpuImage? _resolved, _output;
    private Extent2D _render, _picture;

    [StructLayout(LayoutKind.Sequential)]
    private struct ResolveConstants
    {
        public int Width, Height;
        public float Exposure;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnlargeConstants
    {
        public int SourceWidth, SourceHeight, TargetWidth, TargetHeight;
    }

    /// <param name="percent">The scene's size each way, as a percentage of the picture's.</param>
    public RenderScaleUpscaler(VulkanContext ctx, int percent)
    {
        _ctx = ctx;
        Percent = Math.Clamp(percent, 25, 99);
    }

    /// <summary>Its pipelines and sets: made when it is first taken into use.</summary>
    private void Make()
    {
        if (_made)
        {
            return;
        }

        VulkanContext ctx = _ctx;
        _made = true;
        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit);
        var storage = new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit);
        _resolveLayout = Descriptors.CreateLayout(ctx, sampled, storage);
        _enlargeLayout = Descriptors.CreateLayout(ctx, sampled, storage);
        _resolveSet = Descriptors.Allocate(ctx, _resolveLayout);
        _enlargeSet = Descriptors.Allocate(ctx, _enlargeLayout);
        _resolvePipelineLayout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.ComputeBit, (uint)sizeof(ResolveConstants), _resolveLayout);
        _enlargePipelineLayout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.ComputeBit, (uint)sizeof(EnlargeConstants), _enlargeLayout);
        _resolvePipeline = PipelineFactory.CreateCompute(ctx, _resolvePipelineLayout, ShaderLibrary.Load(typeof(ShaderLibrary).Assembly, "upscale_resolve.comp.spv"));
        _enlargePipeline = PipelineFactory.CreateCompute(ctx, _enlargePipelineLayout, ShaderLibrary.Load(typeof(ShaderLibrary).Assembly, "upscale_bicubic.comp.spv"));
    }

    /// <summary>The scene's size each way, as a percentage of the picture's.</summary>
    public int Percent { get; }

    public string Id => $"scale-{Percent}";
    public string Name => $"Render scale {Percent}%";
    public string Description => $"The scene drawn at {Percent}% of the window's size each way and enlarged: about {Percent * Percent / 100}% of the work, softer.";
    public string? Unavailable => null;
    public UpscalerNeeds Needs => UpscalerNeeds.None;
    public GpuImage? Output => _output;

    public Extent2D RenderSize(Extent2D output) => new(
        Math.Max((uint)MathF.Round(output.Width * Percent / 100f), 1u),
        Math.Max((uint)MathF.Round(output.Height * Percent / 100f), 1u));

    public Vector2 Jitter(long frame) => Vector2.Zero;

    public void Resize(SceneTargets scene, Extent2D output)
    {
        Make();
        _resolved?.Dispose();
        _output?.Dispose();
        _render = scene.Extent;
        _picture = output;
        _resolved = new GpuImage(_ctx, new Extent3D(_render.Width, _render.Height, 1), Format.R16G16B16A16Sfloat, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit);
        _output = new GpuImage(_ctx, new Extent3D(_picture.Width, _picture.Height, 1), Format.R16G16B16A16Sfloat, ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit);

        CommandBuffer cmd = _ctx.BeginImmediate();
        _resolved.Transition(cmd, ImageLayout.General);
        _output.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _ctx.SubmitImmediate(cmd);

        Descriptors.WriteSampledImage(_ctx, _resolveSet, 0, scene.Color, _ctx.Samplers.NearestClamp);
        Descriptors.WriteStorageImage(_ctx, _resolveSet, 1, _resolved);
        Descriptors.WriteSampledImage(_ctx, _enlargeSet, 0, _resolved, _ctx.Samplers.NearestClamp);
        Descriptors.WriteStorageImage(_ctx, _enlargeSet, 1, _output);
    }

    public bool Record(CommandBuffer cmd, in UpscalerFrame frame)
    {
        if (_resolved is null || _output is null)
        {
            return false;
        }

        Vk vk = _ctx.Vk;

        // The samples of each pixel, averaged.
        _resolved.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _resolvePipeline);
        DescriptorSet resolveSet = _resolveSet;
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _resolvePipelineLayout, 0, 1, &resolveSet, 0, (uint*)null);
        ResolveConstants resolve = new() { Width = (int)_render.Width, Height = (int)_render.Height, Exposure = frame.Exposure };
        vk.CmdPushConstants(cmd, _resolvePipelineLayout, ShaderStageFlags.ComputeBit, 0, (uint)sizeof(ResolveConstants), &resolve);
        vk.CmdDispatch(cmd, (_render.Width + 7) / 8, (_render.Height + 7) / 8, 1);

        // Enlarged to the picture.
        _resolved.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _output.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _enlargePipeline);
        DescriptorSet enlargeSet = _enlargeSet;
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _enlargePipelineLayout, 0, 1, &enlargeSet, 0, (uint*)null);
        EnlargeConstants enlarge = new()
        {
            SourceWidth = (int)_render.Width, SourceHeight = (int)_render.Height,
            TargetWidth = (int)_picture.Width, TargetHeight = (int)_picture.Height,
        };
        vk.CmdPushConstants(cmd, _enlargePipelineLayout, ShaderStageFlags.ComputeBit, 0, (uint)sizeof(EnlargeConstants), &enlarge);
        vk.CmdDispatch(cmd, (_picture.Width + 7) / 8, (_picture.Height + 7) / 8, 1);
        _output.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        return true;
    }

    public void Release()
    {
        _resolved?.Dispose();
        _output?.Dispose();
        _resolved = _output = null;
    }

    public void Dispose()
    {
        Release();
        if (!_made)
        {
            return;
        }

        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _resolvePipeline, null);
        vk.DestroyPipeline(_ctx.Device, _enlargePipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _resolvePipelineLayout, null);
        vk.DestroyPipelineLayout(_ctx.Device, _enlargePipelineLayout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _resolveLayout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _enlargeLayout, null);
    }
}
