using SmartEngine.Graphics.Upscaling;
using SmartEngine.Graphics.Vulkan;

namespace SmartDlss;

/// <summary>
/// NVIDIA DLSS Super Resolution, offered as upscalers in its five modes (<see cref="DlssUpscaler"/>).
/// The device must be made with <see cref="InstanceExtensions"/> and <see cref="DeviceExtensions"/>
/// wanted (VulkanContext enables those the GPU has); on a GPU or driver without DLSS each mode is
/// still offered, unavailable, with the reason.
/// </summary>
public static class Dlss
{
    /// <summary>The instance extension NGX asks for (as NVSDK_NGX_VULKAN_RequiredExtensions gives it).</summary>
    public static IReadOnlyList<string> InstanceExtensions { get; } = ["VK_KHR_get_physical_device_properties2"];

    /// <summary>
    /// The device extensions NGX asks for (as NVSDK_NGX_VULKAN_RequiredExtensions gives them; its
    /// fourth, buffer device addresses, is part of Vulkan 1.2 and enabled as a feature).
    /// </summary>
    public static IReadOnlyList<string> DeviceExtensions { get; } = ["VK_NVX_binary_import", "VK_NVX_image_view_handle", "VK_KHR_push_descriptor"];

    /// <summary>DLSS's modes as upscalers, from the sharpest to the fastest; all share one start of NGX, made when first needed.</summary>
    public static IEnumerable<IUpscaler> Upscalers(VulkanContext ctx)
    {
        var runtime = new DlssRuntime(ctx);
        foreach (DlssMode mode in Enum.GetValues<DlssMode>())
        {
            yield return new DlssUpscaler(runtime, mode);
        }
    }
}

/// <summary>DLSS's modes: how much smaller than the picture the scene is drawn.</summary>
public enum DlssMode
{
    /// <summary>Drawn at the picture's size: DLSS only as anti-aliasing (DLAA).</summary>
    Dlaa,

    /// <summary>About two thirds of the picture's size each way.</summary>
    Quality,

    /// <summary>About 58% each way.</summary>
    Balanced,

    /// <summary>Half each way.</summary>
    Performance,

    /// <summary>A third each way.</summary>
    UltraPerformance,
}
