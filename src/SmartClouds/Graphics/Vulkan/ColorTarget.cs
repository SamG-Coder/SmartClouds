using Silk.NET.Vulkan;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>Begins and ends dynamic rendering into a single colour attachment that is fully overwritten.</summary>
internal static unsafe class ColorTarget
{
    /// <summary>
    /// Starts rendering into <paramref name="view"/> (which must be in ColorAttachmentOptimal) and sets the
    /// viewport and scissor to cover it. Previous contents are discarded.
    /// </summary>
    public static void Begin(Vk vk, CommandBuffer cmd, ImageView view, Extent2D extent)
    {
        RenderingAttachmentInfo attachment = new()
        {
            SType = StructureType.RenderingAttachmentInfo,
            ImageView = view,
            ImageLayout = ImageLayout.ColorAttachmentOptimal,
            LoadOp = AttachmentLoadOp.DontCare,
            StoreOp = AttachmentStoreOp.Store,
        };
        RenderingInfo info = new()
        {
            SType = StructureType.RenderingInfo,
            RenderArea = new Rect2D { Extent = extent },
            LayerCount = 1,
            ColorAttachmentCount = 1,
            PColorAttachments = &attachment,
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
