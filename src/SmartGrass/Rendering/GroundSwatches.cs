using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartGrass.Lawn;

namespace SmartGrass.Rendering;

/// <summary>
/// Swatches of each kind of ground, as the lawn draws it close to: every blade, strand, leaf and
/// stone of a square of it, drawn from straight above in full detail (LawnRenderer.Bake), made to
/// repeat without a seam, and kept as layers of one mipmapped image. Far off, where nothing is drawn
/// piece by piece any more, the ground takes its light and dark from these (include/ground.glsl,
/// swatchDetail) - so what is seen there is what would be seen close to, averaged as a camera averages
/// it. Made once, in the first frames, one kind a frame: they hold the look of the ground, which the
/// sun and the sky then light as they light everything else.
/// </summary>
internal sealed unsafe class GroundSwatches : IDisposable
{
    /// <summary>Texels along a swatch's side, and the mip levels it has (down to one texel: its average).</summary>
    public const int Side = 512;
    public const uint Mips = 10;

    /// <summary>What a swatch covers (m); what is drawn for it (m), the extra faded across its edges; and the drawn square's pixels.</summary>
    public const float Tile = 2f;
    public const float Drawn = 2.5f;
    public const int DrawnPixels = 640;

    /// <summary>
    /// The kinds, in their layer order (include/ground.glsl, SWATCH_): the six soils bare, then each
    /// thing that grows or lies on the ground on its own, as thick as it comes, on the soil it most
    /// often lies on.
    /// </summary>
    public static readonly (string Name, PackedCover Cover)[] Kinds =
    [
        ("loam", Cover(soil: 0)),
        ("crust", Cover(soil: 1, (LawnCover.Cracks, 1f))),
        ("sandy soil", Cover(soil: 2)),
        ("sand", Cover(soil: 3)),
        ("stone", Cover(soil: 4)),
        ("snow", Cover(soil: 5)),
        ("living grass", Cover(soil: 0, (LawnCover.GrassLiving, 1f), (LawnCover.GrassCover, 1f), (LawnCover.GrassHeight, 0.05f / LawnCover.TallestGrass))),
        ("dead grass", Cover(soil: 0, (LawnCover.GrassLiving, 0f), (LawnCover.GrassCover, 1f), (LawnCover.GrassHeight, 0.05f / LawnCover.TallestGrass))),
        ("thatch", Cover(soil: 0, (LawnCover.Thatch, 1f))),
        ("leaves", Cover(soil: 0, (LawnCover.Leaves, 1f))),
        ("mulch", Cover(soil: 0, (LawnCover.Mulch, 1f))),
        ("gravel", Cover(soil: 3, (LawnCover.Gravel, 1f))),
        ("stones", Cover(soil: 3, (LawnCover.Stones, 1f))),
        ("creepers", Cover(soil: 0, (LawnCover.GrassLiving, 1f), (LawnCover.Creepers, 1f))),
    ];

    private readonly VulkanContext _ctx;
    private readonly GpuImage _flat;
    private readonly DescriptorSetLayout _setLayout;
    private readonly DescriptorSet _set;
    private readonly PipelineLayout _layout;
    private readonly Pipeline _pipeline;
    private SceneTargets? _drawn;

    /// <summary>The swatches: <see cref="Side"/> texels square, <see cref="Mips"/> levels, a layer for each kind.</summary>
    public GpuImage Image { get; }

    /// <summary>Which kind is to be made next.</summary>
    public int Next { get; private set; }

    /// <summary>True once every kind has been made.</summary>
    public bool Ready => Next >= Kinds.Length;

    /// <summary>Where the next kind is drawn, before it is made into a swatch.</summary>
    public SceneTargets Target => _drawn ?? throw new InvalidOperationException("The swatches are made.");

    public GroundSwatches(VulkanContext ctx, SampleCountFlags samples)
    {
        _ctx = ctx;
        uint layers = (uint)Kinds.Length;
        Image = new GpuImage(
            ctx, new Extent3D(Side, Side, 1), Format.R16G16B16A16Sfloat,
            ImageUsageFlags.SampledBit | ImageUsageFlags.TransferDstBit | ImageUsageFlags.TransferSrcBit, mipLevels: Mips, layers: layers);
        _flat = new GpuImage(
            ctx, new Extent3D(Side, Side, 1), Format.R16G16B16A16Sfloat,
            ImageUsageFlags.StorageBit | ImageUsageFlags.TransferSrcBit, layers: layers);
        _drawn = new SceneTargets(ctx, new Extent2D(DrawnPixels, DrawnPixels), samples);

        // Until they are made, the swatches are plain: nothing to look at, but something to bind.
        CommandBuffer cmd = ctx.BeginImmediate();
        Image.Transition(cmd, ImageLayout.TransferDstOptimal);
        ClearColorValue grey = new(1f, 1f, 1f, 1f);
        ImageSubresourceRange all = new(ImageAspectFlags.ColorBit, 0, Mips, 0, layers);
        ctx.Vk.CmdClearColorImage(cmd, Image.Handle, ImageLayout.TransferDstOptimal, &grey, 1, &all);
        Image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _drawn.Color.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _flat.Transition(cmd, ImageLayout.General);
        ctx.SubmitImmediate(cmd);

        _setLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit));
        _set = Descriptors.Allocate(ctx, _setLayout);
        Descriptors.WriteSampledImage(ctx, _set, 0, _drawn.Color, ctx.Samplers.NearestClamp);
        Descriptors.WriteStorageImage(ctx, _set, 1, _flat);
        _layout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.ComputeBit, (uint)sizeof(ResolveConstants), _setLayout);
        _pipeline = PipelineFactory.CreateCompute(ctx, _layout, LawnShaders.Load("swatch_resolve.comp.spv"));
    }

    private static PackedCover Cover(byte soil, params (int At, float Share)[] parts)
    {
        Span<uint> words = stackalloc uint[4];
        words[3] = (uint)soil | (uint)soil << 8;
        foreach ((int at, float share) in parts)
        {
            uint value = (uint)Math.Clamp((int)(share * 255f + 0.5f), 0, 255);
            words[at >> 2] |= value << (8 * (at & 3));
        }

        return new PackedCover(words[0], words[1], words[2], words[3]);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ResolveConstants
    {
        public int Layer;
        public int Side;
        public int DrawnPixels;
        public float Tile;
        public float DrawnSize;
    }

    /// <summary>Makes the kind just drawn into its swatch (after the lawn has drawn it into <see cref="Target"/>), and moves on to the next.</summary>
    public void Resolve(CommandBuffer cmd)
    {
        Vk vk = _ctx.Vk;
        Target.Color.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _flat.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _pipeline);
        DescriptorSet set = _set;
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _layout, 0, 1, &set, 0, (uint*)null);
        ResolveConstants constants = new() { Layer = Next, Side = Side, DrawnPixels = DrawnPixels, Tile = Tile, DrawnSize = Drawn };
        vk.CmdPushConstants(cmd, _layout, ShaderStageFlags.ComputeBit, 0, (uint)sizeof(ResolveConstants), &constants);
        vk.CmdDispatch(cmd, Side / 8, Side / 8, 1);

        // Into the swatches' top level.
        _flat.Transition(cmd, ImageLayout.TransferSrcOptimal);
        Image.Transition(cmd, ImageLayout.TransferDstOptimal);
        ImageCopy copy = new()
        {
            SrcSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, (uint)Next, 1),
            DstSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, (uint)Next, 1),
            Extent = new Extent3D(Side, Side, 1),
        };
        vk.CmdCopyImage(cmd, _flat.Handle, ImageLayout.TransferSrcOptimal, Image.Handle, ImageLayout.TransferDstOptimal, 1, &copy);

        Next++;
        if (Ready)
        {
            // All made: the levels below, from the top, for every layer.
            Image.GenerateMips(cmd);
        }
        else
        {
            Image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        }
    }

    /// <summary>
    /// Lets go of what was only needed to make them (once the GPU is done with it) - and, if the
    /// environment variable SMARTCORE_SWATCHES names a folder, writes each swatch there as a picture,
    /// to look at what the far ground is made from.
    /// </summary>
    public void Done()
    {
        _drawn?.Dispose();
        _drawn = null;
        if (Environment.GetEnvironmentVariable("SMARTCORE_SWATCHES") is { Length: > 0 } folder)
        {
            Write(folder);
        }
    }

    private void Write(string folder)
    {
        const int TexelBytes = 8;
        ulong layerBytes = (ulong)(Side * Side * TexelBytes);
        using var buffer = new GpuBuffer(_ctx, layerBytes * (ulong)Kinds.Length, BufferUsageFlags.TransferDstBit);
        CommandBuffer cmd = _ctx.BeginImmediate();
        Image.Transition(cmd, ImageLayout.TransferSrcOptimal);
        BufferImageCopy copy = new()
        {
            ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, (uint)Kinds.Length),
            ImageExtent = new Extent3D(Side, Side, 1),
        };
        _ctx.Vk.CmdCopyImageToBuffer(cmd, Image.Handle, ImageLayout.TransferSrcOptimal, buffer.Handle, 1, &copy);
        Image.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        _ctx.SubmitImmediate(cmd);

        Directory.CreateDirectory(folder);
        ReadOnlySpan<Half> texels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Half>(buffer.Bytes);
        byte[] rgba = new byte[Side * Side * 4];
        for (int layer = 0; layer < Kinds.Length; layer++)
        {
            for (int n = 0; n < Side * Side; n++)
            {
                for (int c = 0; c < 3; c++)
                {
                    // (Light as the camera takes it, about: times its exposure, then a gentle curve.)
                    float light = (float)texels[(layer * Side * Side + n) * 4 + c] * 0.3f;
                    rgba[4 * n + c] = (byte)Math.Clamp((int)(255f * MathF.Pow(light / (1f + light), 1f / 2.2f) * 1.6f), 0, 255);
                }

                rgba[4 * n + 3] = 255;
            }

            SmartEngine.PngWriter.WriteRgba(Path.Combine(folder, $"swatch-{layer:00}-{Kinds[layer].Name.Replace(' ', '-')}.png"), rgba, Side, Side);
        }
    }

    public void Dispose()
    {
        _drawn?.Dispose();
        _ctx.Vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        _ctx.Vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        _ctx.Vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
        _flat.Dispose();
        Image.Dispose();
    }
}
