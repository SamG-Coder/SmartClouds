using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;
using SmartEngine.Scene;

namespace SmartEngine.Graphics.Upscaling;

/// <summary>
/// What an upscaler that gathers detail across frames needs besides the scene's colour
/// (<see cref="UpscalerNeeds.MotionVectors"/>), made from the scene's depth once it is drawn
/// (Shaders/scene_motion.comp): each pixel's depth, the nearest of its samples, one sample a pixel
/// (<see cref="Depth"/>); and how far what each pixel shows has moved on the screen since the last
/// frame (<see cref="Motion"/>). Only the camera's motion is known: what moves by itself - the blades
/// in the wind, the clouds - is taken as still, and the upscaler's own judgement copes with it.
/// <para>
/// The scene's depth must be kept to the end of the frame and made to be read (SceneTargets'
/// sampledDepth).
/// </para>
/// </summary>
public sealed unsafe class SceneMotion : IDisposable
{
    private readonly VulkanContext _ctx;
    private readonly DescriptorSetLayout _setLayout;
    private readonly DescriptorSet _set;
    private readonly PipelineLayout _pipelineLayout;
    private readonly Pipeline _pipeline;
    private Extent2D _size;

    // The camera as it was last frame, its place apart (so that the matrices stay near the eye, and precise).
    private bool _seenBefore;
    private Vector3 _lastEye, _lastForward, _lastUp;
    private Matrix4x4 _lastProjection;

    [StructLayout(LayoutKind.Sequential)]
    private struct MotionConstants
    {
        public Matrix4x4 ToPrevious;
        public Vector4 Size;
    }

    public SceneMotion(VulkanContext ctx)
    {
        _ctx = ctx;
        _setLayout = Descriptors.CreateLayout(
            ctx,
            new DescriptorBinding(DescriptorType.CombinedImageSampler, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit),
            new DescriptorBinding(DescriptorType.StorageImage, ShaderStageFlags.ComputeBit));
        _set = Descriptors.Allocate(ctx, _setLayout);
        _pipelineLayout = PipelineFactory.CreateLayout(ctx, ShaderStageFlags.ComputeBit, (uint)sizeof(MotionConstants), _setLayout);
        _pipeline = PipelineFactory.CreateCompute(ctx, _pipelineLayout, ShaderLibrary.Load(typeof(ShaderLibrary).Assembly, "scene_motion.comp.spv"));
    }

    /// <summary>Each pixel's depth, the nearest of its samples (R32F), at the scene's size; null until <see cref="Resize"/>.</summary>
    public GpuImage? Depth { get; private set; }

    /// <summary>How far what each pixel shows has moved since the last frame, from now to then (render pixels, RG16F); null until <see cref="Resize"/>.</summary>
    public GpuImage? Motion { get; private set; }

    /// <summary>Makes the images at the scene's size and points itself at its depth. The device must be idle.</summary>
    public void Resize(SceneTargets scene)
    {
        Release();
        _size = scene.Extent;
        Extent3D size = new(_size.Width, _size.Height, 1);
        const ImageUsageFlags usage = ImageUsageFlags.StorageBit | ImageUsageFlags.SampledBit;
        Depth = new GpuImage(_ctx, size, Format.R32Sfloat, usage);
        Motion = new GpuImage(_ctx, size, Format.R16G16Sfloat, usage);
        Descriptors.WriteSampledImage(_ctx, _set, 0, scene.Depth, _ctx.Samplers.NearestClamp);
        Descriptors.WriteStorageImage(_ctx, _set, 1, Depth);
        Descriptors.WriteStorageImage(_ctx, _set, 2, Motion);
        _seenBefore = false;
    }

    /// <summary>Lets go of the images (until resized again).</summary>
    public void Release()
    {
        Depth?.Dispose();
        Motion?.Dispose();
        Depth = Motion = null;
    }

    /// <summary>
    /// Records making <see cref="Depth"/> and <see cref="Motion"/> from the scene as drawn this frame by
    /// <paramref name="camera"/> (its <see cref="Camera.Jitter"/> still set), and remembers the camera
    /// for the next. Leaves both images ready to be read.
    /// </summary>
    /// <returns>True if the camera was seen last frame too; false if there is no motion to go by (the first frame, a jump).</returns>
    public bool Record(CommandBuffer cmd, SceneTargets scene, Camera camera, float jumpMetres = 25f)
    {
        if (Depth is null || Motion is null)
        {
            return false;
        }

        Vk vk = _ctx.Vk;
        float aspect = (float)_size.Width / _size.Height;
        Vector3 eye = camera.Position, forward = camera.Forward, up = camera.Up;
        Matrix4x4 projection = camera.Unjittered(aspect);

        bool continues = _seenBefore && Vector3.Distance(eye, _lastEye) < jumpMetres && projection == _lastProjection;
        Vector3 lastEye = continues ? _lastEye - eye : Vector3.Zero;
        Matrix4x4 now = Matrix4x4.CreateLookAt(Vector3.Zero, forward, up) * camera.Projection(aspect);
        Matrix4x4 then = continues
            ? Matrix4x4.CreateLookAt(lastEye, lastEye + _lastForward, _lastUp) * _lastProjection
            : Matrix4x4.CreateLookAt(Vector3.Zero, forward, up) * projection;
        Matrix4x4 toPrevious = Matrix4x4.Invert(now, out Matrix4x4 fromNow) ? fromNow * then : Matrix4x4.Identity;

        _seenBefore = true;
        _lastEye = eye;
        _lastForward = forward;
        _lastUp = up;
        _lastProjection = projection;

        scene.Depth.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        Depth.Transition(cmd, ImageLayout.General);
        Motion.Transition(cmd, ImageLayout.General);
        vk.CmdBindPipeline(cmd, PipelineBindPoint.Compute, _pipeline);
        DescriptorSet set = _set;
        vk.CmdBindDescriptorSets(cmd, PipelineBindPoint.Compute, _pipelineLayout, 0, 1, &set, 0, (uint*)null);
        MotionConstants constants = new()
        {
            ToPrevious = toPrevious,
            Size = new Vector4(_size.Width, _size.Height, camera.Jitter.X, camera.Jitter.Y),
        };
        vk.CmdPushConstants(cmd, _pipelineLayout, ShaderStageFlags.ComputeBit, 0, (uint)sizeof(MotionConstants), &constants);
        vk.CmdDispatch(cmd, (_size.Width + 7) / 8, (_size.Height + 7) / 8, 1);
        Depth.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        Motion.Transition(cmd, ImageLayout.ShaderReadOnlyOptimal);
        return continues;
    }

    public void Dispose()
    {
        Release();
        Vk vk = _ctx.Vk;
        vk.DestroyPipeline(_ctx.Device, _pipeline, null);
        vk.DestroyPipelineLayout(_ctx.Device, _pipelineLayout, null);
        Descriptors.Free(_ctx, _set);
        vk.DestroyDescriptorSetLayout(_ctx.Device, _setLayout, null);
    }
}
