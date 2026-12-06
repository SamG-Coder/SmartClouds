using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// Begins and ends dynamic rendering of 3D geometry: a depth attachment, cleared to "far", and
/// optionally a colour attachment, cleared to black. (Full-screen passes that overwrite a single
/// colour image use <see cref="ColorTarget"/> instead.)
/// </summary>
public static unsafe class SceneTarget
{
    /// <summary>
    /// Starts rendering and sets the viewport and scissor to cover the target. The depth image must
    /// be in DepthStencilAttachmentOptimal and the colour image, if any, in ColorAttachmentOptimal.
    /// </summary>
    /// <param name="color">The colour attachment, or null for a depth-only pass (shadow maps).</param>
    /// <param name="keepDepth">True if the depth image is read afterwards (shadow maps); false lets the driver discard it.</param>
    public static void Begin(Vk vk, CommandBuffer cmd, Extent2D extent, GpuImage? color, GpuImage depth, bool keepDepth)
    {
        RenderingAttachmentInfo colorAttachment = new()
        {
            SType = StructureType.RenderingAttachmentInfo,
            ImageView = color?.View ?? default,
            ImageLayout = ImageLayout.ColorAttachmentOptimal,
            LoadOp = AttachmentLoadOp.Clear,
            StoreOp = AttachmentStoreOp.Store,
        };
        RenderingAttachmentInfo depthAttachment = new()
        {
            SType = StructureType.RenderingAttachmentInfo,
            ImageView = depth.View,
            ImageLayout = ImageLayout.DepthStencilAttachmentOptimal,
            LoadOp = AttachmentLoadOp.Clear,
            StoreOp = keepDepth ? AttachmentStoreOp.Store : AttachmentStoreOp.DontCare,
            ClearValue = new ClearValue { DepthStencil = new ClearDepthStencilValue(1f, 0) },
        };
        RenderingInfo info = new()
        {
            SType = StructureType.RenderingInfo,
            RenderArea = new Rect2D { Extent = extent },
            LayerCount = 1,
            ColorAttachmentCount = color is null ? 0u : 1u,
            PColorAttachments = &colorAttachment,
            PDepthAttachment = &depthAttachment,
        };
        vk.CmdBeginRendering(cmd, &info);

        Viewport viewport = new()
        {
            X = 0f,
            Y = 0f,
            Width = extent.Width,
            Height = extent.Height,
            MinDepth = 0f,
            MaxDepth = 1f,
        };
        Rect2D scissor = new() { Extent = extent };
        vk.CmdSetViewport(cmd, 0, 1, &viewport);
        vk.CmdSetScissor(cmd, 0, 1, &scissor);
    }

    public static void End(Vk vk, CommandBuffer cmd) => vk.CmdEndRendering(cmd);
}
