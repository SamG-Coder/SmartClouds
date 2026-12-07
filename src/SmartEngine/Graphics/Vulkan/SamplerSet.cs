using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>The few samplers the renderer needs, created once and shared.</summary>
public sealed unsafe class SamplerSet : IDisposable
{
    private readonly VulkanContext _ctx;

    /// <summary>Bilinear, tiles in every direction (noise textures).</summary>
    public Sampler LinearRepeat { get; }

    /// <summary>Bilinear, stops at the edges (screen-sized images).</summary>
    public Sampler LinearClamp { get; }

    /// <summary>Bilinear, tiles horizontally only (panoramic lookup tables such as the sky view).</summary>
    public Sampler LinearRepeatUClampV { get; }

    /// <summary>Nearest texel, stops at the edges: for images read texel by texel (whole numbers, or values worked out between texels by hand).</summary>
    public Sampler NearestClamp { get; }

    /// <summary>Trilinear through mip levels, tiles every way, and filtered along a slant where the GPU can: textures laid on the ground and seen far off.</summary>
    public Sampler MipmappedRepeat { get; }

    /// <summary>
    /// For shadow maps: each lookup compares a reference depth with the stored one and returns the
    /// lit fraction, filtered over the four nearest texels. Everything outside the map counts as lit.
    /// </summary>
    public Sampler ShadowCompare { get; }

    public SamplerSet(VulkanContext ctx)
    {
        _ctx = ctx;
        LinearRepeat = Create(SamplerAddressMode.Repeat, SamplerAddressMode.Repeat);
        LinearClamp = Create(SamplerAddressMode.ClampToEdge, SamplerAddressMode.ClampToEdge);
        LinearRepeatUClampV = Create(SamplerAddressMode.Repeat, SamplerAddressMode.ClampToEdge);
        ShadowCompare = Create(SamplerAddressMode.ClampToBorder, SamplerAddressMode.ClampToBorder, compare: true);
        NearestClamp = Create(SamplerAddressMode.ClampToEdge, SamplerAddressMode.ClampToEdge, filter: Filter.Nearest);
        MipmappedRepeat = Create(SamplerAddressMode.Repeat, SamplerAddressMode.Repeat, mipmapped: true, anisotropy: ctx.SupportsAnisotropy ? 16f : 0f);
    }

    private Sampler Create(SamplerAddressMode u, SamplerAddressMode v, bool compare = false, Filter filter = Filter.Linear, bool mipmapped = false, float anisotropy = 0f)
    {
        SamplerCreateInfo info = new()
        {
            SType = StructureType.SamplerCreateInfo,
            MagFilter = filter,
            MinFilter = filter,
            MipmapMode = mipmapped ? SamplerMipmapMode.Linear : SamplerMipmapMode.Nearest,
            MaxLod = mipmapped ? Vk.LodClampNone : 0f,
            AnisotropyEnable = anisotropy > 1f,
            MaxAnisotropy = MathF.Max(anisotropy, 1f),
            AddressModeU = u,
            AddressModeV = v,
            AddressModeW = u,
            CompareEnable = compare,
            CompareOp = CompareOp.LessOrEqual,
            BorderColor = BorderColor.FloatOpaqueWhite,
        };
        _ctx.Vk.CreateSampler(_ctx.Device, &info, null, out Sampler sampler).Check();
        return sampler;
    }

    public void Dispose()
    {
        _ctx.Vk.DestroySampler(_ctx.Device, LinearRepeat, null);
        _ctx.Vk.DestroySampler(_ctx.Device, LinearClamp, null);
        _ctx.Vk.DestroySampler(_ctx.Device, LinearRepeatUClampV, null);
        _ctx.Vk.DestroySampler(_ctx.Device, ShadowCompare, null);
        _ctx.Vk.DestroySampler(_ctx.Device, NearestClamp, null);
        _ctx.Vk.DestroySampler(_ctx.Device, MipmappedRepeat, null);
    }
}
