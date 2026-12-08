using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>Begins and ends dynamic rendering into a single colour attachment: overwritten, or drawn over.</summary>
public static unsafe class ColorTarget
{
    /// <summary>
    /// Starts rendering into <paramref name="view"/> (which must be in ColorAttachmentOptimal) and sets the
    /// viewport and scissor to cover it. Previous contents are discarded, unless <paramref name="keep"/>.
    /// </summary>
    /// <param name="keep">True to draw over what the image holds (kept, not discarded).</param>
    public static void Begin(Vk vk, CommandBuffer cmd, ImageView view, Extent2D extent, bool keep = false)
    {
        RenderingAttachmentInfo attachment = new()
        {
            SType = StructureType.RenderingAttachmentInfo,
            ImageView = view,
            ImageLayout = ImageLayout.ColorAttachmentOptimal,
            LoadOp = keep ? AttachmentLoadOp.Load : AttachmentLoadOp.DontCare,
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
