using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartClouds;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;

namespace SmartCore.Rendering;

/// <summary>
/// The camera's last step: averages the samples of the multisampled scene, meters the light,
/// applies exposure, white balance, the tone curve and lens glare, and writes the picture into
/// the swapchain image
/// (see <c>Shaders/present.frag</c> and <c>Shaders/include/tonemap.glsl</c>).
/// </summary>
internal sealed unsafe class PresentPass : IDisposable
{
    /// <summary>
    /// Strength of the lens's veiling glare when the whole picture is sunlit lawn. There is less of
    /// it the less of the picture is lawn and the lower the sun stands, and none over the sky alone.
    /// </summary>
    private const float VeilingGlare = 0.06f;

    /// <summary>What a sunlit lawn looks like on screen on average: the colour of the veil.</summary>
    private static readonly Vector3 SunlitLawn = new(0.50f, 0.46f, 0.31f);

    /// <summary>
    /// How far the exposure follows the light on the lawn when the whole picture is lawn: 0 = not
    /// at all, 1 = until shade looks as bright as sun. A picture of the sky alone is never adjusted.
    /// </summary>
    private const float ExposureFollowsLight = 0.6f;

    /// <summary>Push constants of present.frag.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct CameraConstants
    {
        /// <summary>rgb = veiling glare in full sun, a = exposure in full sun.</summary>
        public Vector4 Veil;

        /// <summary>
        /// xy = where the camera stands in the ground-light maps, z = sine of the sun's height,
        /// w = how far the exposure follows the light.
        /// </summary>
        public Vector4 Metering;
    }

    private readonly VulkanContext _ctx;
    private readonly DescriptorSetLayout _setLayout;
    private readonly PipelineLayout _layout;
    private readonly DescriptorSet _set;
    private Pipeline _pipeline;

    /// <param name="scene">The multisampled scene to show.</param>
    /// <param name="light">The light on the ground, which the camera meters.</param>
    /// <param name="colorFormat">Format of the swapchain.</param>
    public PresentPass(VulkanContext ctx, GpuImage scene, in GroundLight light, Format colorFormat)
    {
        _ctx = ctx;
        var sampled = new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.FragmentBit);
        _setLayout = Descriptors.CreateLayout(ctx, sampled, sampled, sampled);
        _layout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.FragmentBit, (uint)sizeof(CameraConstants), _setLayout);
        _pipeline = CreatePipeline(colorFormat);

        _set = Descriptors.Allocate(ctx, _setLayout);
        SetSource(scene);
        Descriptors.WriteSampledImage(ctx, _set, 1, light.Sun, ctx.Samplers.LinearClamp);
        Descriptors.WriteSampledImage(ctx, _set, 2, light.Sky, ctx.Samplers.LinearClamp);
    }

    /// <summary>Points the pass at the scene again after it was recreated. The device must be idle.</summary>
    public void SetSource(GpuImage scene)
    {
        // The shader fetches single samples, which ignores the sampler; one is still required.
        Descriptors.WriteSampledImage(_ctx, _set, 0, scene, _ctx.Samplers.LinearClamp);
    }

    /// <summary>Rebuilds the pipeline for a swapchain with a different format. The device must be idle.</summary>
    public void SetColorFormat(Format colorFormat)
    {
        _ctx.Vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        _pipeline = CreatePipeline(colorFormat);
    }

    /// <summary>Draws into the colour attachment that is currently being rendered to.</summary>
    /// <param name="light">This frame's light on the ground (the maps must be the ones given to the constructor).</param>
    /// <param name="lawnInView">Whether there is a lawn in front of the sky.</param>
    public void Record(CommandBuffer cmd, Camera camera, Sun sun, in GroundLight light, bool lawnInView)
    {
        Vk vk = _ctx.Vk;
        DescriptorSet set = _set;

        // How much of the picture is lawn decides how much the lawn matters to the camera.
        float groundShare = lawnInView ? Math.Clamp(0.5f - camera.Pitch / camera.FovY, 0f, 1f) : 0f;
        float sunHeight = Math.Clamp(sun.Direction.Y, 0f, 1f);
        Vector2 standing = (new Vector2(camera.Position.X, camera.Position.Z) - light.Centre) / light.Size + new Vector2(0.5f);

        CameraConstants constants = new()
        {
            Veil = new Vector4(SunlitLawn * (VeilingGlare * groundShare * sunHeight), camera.Exposure),
            Metering = new Vector4(standing, sunHeight, ExposureFollowsLight * groundShare),
        };

        vk.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline);
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _layout, 0, 1, &set, 0, (uint*)null);
        vk.CmdPushConstants(cmd, _layout, ShaderStageFlags.FragmentBit, 0, (uint)sizeof(CameraConstants), &constants);
        vk.CmdDraw(cmd, 3, 1, 0, 0);
    }

    private Pipeline CreatePipeline(Format colorFormat) => PipelineFactory.CreateFullscreen(
        _ctx, _layout, ShaderLibrary.FullscreenVertex,
        ShaderLibrary.Load(typeof(PresentPass).Assembly, "present.frag.spv"), colorFormat);

    public void Dispose()
    {
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _layout, null);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
    }
}
