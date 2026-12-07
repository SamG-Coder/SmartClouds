using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartEngine.Ui;

/// <summary>
/// Puts a <see cref="UiDrawList"/> on the screen: the whole list in one draw call, laid over
/// whatever picture is there. Call <see cref="Record"/> inside the pass that draws to the screen,
/// after everything the user interface lies on top of.
/// </summary>
public sealed unsafe class UiRenderer : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly GpuImage _atlas;
    private readonly DescriptorSetLayout _setLayout;
    private readonly PipelineLayout _layout;
    private readonly GpuBuffer?[] _buffers = new GpuBuffer?[FrameLoop.SlotCount];
    private readonly DescriptorSet[] _sets = new DescriptorSet[FrameLoop.SlotCount];
    private Pipeline _pipeline;

    /// <param name="colorFormat">Format of the image the user interface is drawn onto.</param>
    public UiRenderer(VulkanContext ctx, UiFont font, Format colorFormat)
    {
        _ctx = ctx;
        _atlas = UploadedImage.Create(ctx, font.Atlas, (uint)font.AtlasWidth, (uint)font.AtlasHeight, Format.R8Unorm);

        _setLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.StorageBuffer, ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit),
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit));
        _layout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.VertexBit, (uint)sizeof(Vector2), _setLayout);
        for (int slot = 0; slot < _sets.Length; slot++)
        {
            _sets[slot] = Descriptors.Allocate(ctx, _setLayout);
            Descriptors.WriteSampledImage(ctx, _sets[slot], 1, _atlas, ctx.Samplers.LinearClamp);
        }

        _pipeline = CreatePipeline(colorFormat);
    }

    /// <summary>Call when the format of the image drawn onto has changed. The device must be idle.</summary>
    public void SetColorFormat(Format colorFormat)
    {
        _ctx.Vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        _pipeline = CreatePipeline(colorFormat);
    }

    /// <summary>Draws the list. Does nothing at all if it is empty.</summary>
    /// <param name="frameSlot">The frame's slot (<see cref="Frame.Slot"/>): each has a buffer of its own.</param>
    public void Record(CommandBuffer cmd, int frameSlot, UiDrawList list)
    {
        ReadOnlySpan<UiQuad> quads = list.Quads;
        if (quads.IsEmpty)
        {
            return;
        }

        // This slot's last frame is over, so its buffer can be refilled - or replaced by a larger one.
        ulong needed = (ulong)(quads.Length * sizeof(UiQuad));
        GpuBuffer? buffer = _buffers[frameSlot];
        if (buffer is null || buffer.Size < needed)
        {
            buffer?.Dispose();
            buffer = new GpuBuffer(_ctx, Math.Max(needed * 2, 64 * 1024), BufferUsageFlags.StorageBufferBit);
            _buffers[frameSlot] = buffer;
            Descriptors.WriteStorageBuffer(_ctx, _sets[frameSlot], 0, buffer);
        }

        quads.CopyTo(MemoryMarshal.Cast<byte, UiQuad>(buffer.Bytes));

        Vk vk = _ctx.Vk;
        DescriptorSet set = _sets[frameSlot];
        Vector2 size = list.Size;
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 1, &set, 0, (uint*)null);
        vk.CmdPushConstants(cmd, _layout, ShaderStageFlags.VertexBit, 0, (uint)sizeof(Vector2), &size);
        vk.CmdDraw(cmd, 4, (uint)quads.Length, 0, 0);
    }

    private Pipeline CreatePipeline(Format colorFormat) => PipelineFactory.CreateGraphics(
        _ctx, _layout,
        ShaderLibrary.Load(typeof(UiRenderer).Assembly, "ui.vert.spv"), ShaderLibrary.Load(typeof(UiRenderer).Assembly, "ui.frag.spv"),
        new GraphicsPipelineOptions { Topology = PrimitiveTopology.TriangleStrip, ColorFormat = colorFormat, AlphaBlend = true });

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
        foreach (GpuBuffer? buffer in _buffers)
        {
            buffer?.Dispose();
        }

        _atlas.Dispose();
    }
}
