using System.Numerics;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartEngine.Graphics.Upscaling;

/// <summary>What an upscaler needs from the renderer besides the scene's colour and depth.</summary>
[Flags]
public enum UpscalerNeeds
{
    None = 0,

    /// <summary>The camera moved by a fraction of a pixel each frame (<see cref="IUpscaler.Jitter"/>), so that frames together cover each pixel.</summary>
    Jitter = 1,

    /// <summary>How far each pixel moved on the screen since the last frame.</summary>
    MotionVectors = 2,

    /// <summary>The scene drawn with one sample a pixel, not multisampled.</summary>
    SingleSample = 4,
}

/// <summary>
/// What the renderer hands an upscaler each frame: the scene as drawn (at <see cref="IUpscaler.RenderSize"/>),
/// the size of the picture on screen, the camera, and what else it asked for.
/// </summary>
/// <param name="Scene">The scene: multisampled HDR colour and depth, at the render size.</param>
/// <param name="Output">The size of the picture on screen.</param>
/// <param name="Jitter">
/// Where each pixel's samples were centred this frame, from the pixel's centre (render pixels, +x right,
/// +y down): the upscaler's own <see cref="IUpscaler.Jitter"/>, or zero if it needs none.
/// </param>
/// <param name="View">World to view, and view to clip, as the scene was drawn (System.Numerics: row vectors).</param>
/// <param name="Projection">See <paramref name="View"/>.</param>
/// <param name="Motion">
/// If the upscaler asked for <see cref="UpscalerNeeds.MotionVectors"/>: for each pixel, how far what it
/// shows has moved on the screen since the last frame, from where it is now to where it was (render
/// pixels; RG16F; ready to be read). Otherwise null.
/// </param>
/// <param name="Depth">With <paramref name="Motion"/>: the depth of each pixel, the nearest of its samples (R32F, 0 near to 1 far; ready to be read).</param>
/// <param name="Exposure">The camera's exposure: what the scene's light is multiplied by on the way to the screen.</param>
/// <param name="Reset">True if what was seen last frame says nothing about this one (a cut, a jump): history is to be dropped.</param>
/// <param name="FrameSeconds">Real time since the last frame.</param>
public readonly record struct UpscalerFrame(
    SceneTargets Scene, Extent2D Output, Vector2 Jitter, Matrix4x4 View, Matrix4x4 Projection, GpuImage? Motion, GpuImage? Depth,
    float Exposure, bool Reset, float FrameSeconds);

/// <summary>Where an upscaler that gathers detail across frames puts each frame's samples.</summary>
public static class UpscalerJitter
{
    /// <summary>
    /// The Halton sequence in bases 2 and 3, over a cycle of frames: each pixel's samples moved to
    /// a different place within it every frame, evenly over the cycle (render pixels, each way within
    /// -0.5 to 0.5). A longer cycle for a larger enlargement: about 8 frames for each output pixel
    /// that one render pixel covers.
    /// </summary>
    public static Vector2 Halton(long frame, Extent2D render, Extent2D output)
    {
        float enlarged = (float)output.Width / Math.Max(render.Width, 1u);
        int cycle = Math.Clamp((int)MathF.Ceiling(8f * enlarged * enlarged), 8, 128);
        int index = (int)(frame % cycle) + 1;
        return new Vector2(Radical(index, 2) - 0.5f, Radical(index, 3) - 0.5f);
    }

    private static float Radical(int index, int radix)
    {
        float result = 0f, digit = 1f / radix;
        for (int i = index; i > 0; i /= radix, digit /= radix)
        {
            result += digit * (i % radix);
        }

        return result;
    }
}

/// <summary>
/// How the picture on screen is made from the scene the renderer draws: the size the scene is drawn
/// at for a size of picture, and the work of turning one into the other. A module of its own - the
/// built-in ones (<see cref="NativeUpscaler"/>, <see cref="SupersampleUpscaler"/>,
/// <see cref="RenderScaleUpscaler"/>), or one that wraps a vendor's (DLSS, FSR, XeSS) - offered in
/// an <see cref="UpscalerSet"/> and chosen by its <see cref="Id"/>.
/// <para>
/// Either it leaves the work to the camera's last step - which then averages, for each pixel on
/// screen, every sample of the block of scene pixels it covers (render size a whole multiple of the
/// output's) - and <see cref="Record"/> returns false; or it makes an HDR picture at the output
/// size itself, in <see cref="Output"/>, which the last step then only tone maps.
/// </para>
/// </summary>
public interface IUpscaler : IDisposable
{
    /// <summary>What it is known by, in saved settings and on the command line: lower case, no spaces.</summary>
    string Id { get; }

    /// <summary>Its name, as shown.</summary>
    string Name { get; }

    /// <summary>A line on what it does and what it costs, as shown.</summary>
    string Description { get; }

    /// <summary>Null if it can be used on this machine; otherwise why not (the GPU, a missing runtime or SDK).</summary>
    string? Unavailable { get; }

    /// <summary>What it needs from the renderer besides the scene's colour and depth.</summary>
    UpscalerNeeds Needs { get; }

    /// <summary>The size the scene is drawn at for a picture of this size.</summary>
    Extent2D RenderSize(Extent2D output);

    /// <summary>The camera's sub-pixel offset for a frame (render pixels, each way within -0.5 to 0.5); zero if it needs none.</summary>
    Vector2 Jitter(long frame);

    /// <summary>
    /// It is taken into use, or the scene or the picture's size has changed (the device is idle):
    /// makes whatever it keeps at those sizes, and points itself at the scene's images.
    /// </summary>
    void Resize(SceneTargets scene, Extent2D output);

    /// <summary>It is no longer in use (the device is idle): lets go of whatever it keeps, until it is resized again.</summary>
    void Release();

    /// <summary>The HDR picture at the output size it makes, or null if it leaves the averaging to the camera's last step.</summary>
    GpuImage? Output { get; }

    /// <summary>
    /// Records turning the scene into <see cref="Output"/>, once the scene is drawn (its colour ready
    /// to be read); false if it leaves that to the camera's last step.
    /// </summary>
    bool Record(CommandBuffer cmd, in UpscalerFrame frame);
}
