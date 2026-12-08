using System.Runtime.InteropServices;
using Silk.NET.Vulkan;

namespace SmartDlss.Ngx;

/// <summary>
/// NGX's results (nvsdk_ngx_defs.h NVSDK_NGX_Result): 1 is success; a failure has 0xBAD in its top
/// twelve bits and says what failed in the rest.
/// </summary>
internal static class NgxResult
{
    public const int Success = 1;
    private const uint Fail = 0xBAD00000;

    public static bool Failed(int result) => ((uint)result & 0xFFF00000) == Fail;

    /// <summary>A failure in words.</summary>
    public static string Describe(int result) => ((uint)result & 0xFFFFF) switch
    {
        _ when !Failed(result) => "succeeded",
        0 => "failed",
        1 => "the feature is not supported",
        2 => "a platform error",
        3 => "the feature exists already",
        4 => "the feature was not found",
        5 => "a parameter is not valid",
        6 => "the scratch buffer is too small",
        7 => "NGX has not been started",
        8 => "an input's format is not supported",
        9 => "an output was not marked to be written",
        10 => "an input is missing",
        11 => "the feature could not be started",
        12 => "out of date: a newer driver is needed",
        13 => "out of GPU memory",
        14 => "a format is not supported",
        15 => "its folder for logs and data cannot be written",
        16 => "a parameter is not supported",
        17 => "denied (switched off for this application)",
        18 => "not implemented",
        _ => $"failed (0x{result:X8})",
    } + $" (0x{result:X8})";
}

/// <summary>NGX's features (NVSDK_NGX_Feature): only the one used here.</summary>
internal static class NgxFeature
{
    public const int SuperSampling = 1;
}

/// <summary>DLSS's trade between speed and quality (NVSDK_NGX_PerfQuality_Value).</summary>
internal enum NgxPerfQuality
{
    MaxPerf = 0,
    Balanced = 1,
    MaxQuality = 2,
    UltraPerformance = 3,
    UltraQuality = 4,
    Dlaa = 5,
}

/// <summary>How DLSS is to take its inputs (NVSDK_NGX_DLSS_Feature_Flags).</summary>
[Flags]
internal enum NgxDlssFlags
{
    None = 0,
    IsHdr = 1 << 0,
    MotionVectorsLowRes = 1 << 1,
    MotionVectorsJittered = 1 << 2,
    DepthInverted = 1 << 3,
    AutoExposure = 1 << 6,
}

/// <summary>
/// An image handed to NGX (nvsdk_ngx_defs_vk.h NVSDK_NGX_Resource_VK, the image-view half of its
/// union): view, image, what of it, its format and size; whether NGX writes it.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NgxResourceVk
{
    public ulong ImageView;
    public ulong Image;
    public ImageSubresourceRange Range;
    public Format Format;
    public uint Width;
    public uint Height;

    /// <summary>0 = an image view, 1 = a buffer.</summary>
    public int Type;

    public byte ReadWrite;
}

/// <summary>
/// What NGX is told when it starts (nvsdk_ngx_defs.h NVSDK_NGX_FeatureCommonInfo): the folders to look
/// for a feature's library in besides the application's, and where its log lines go.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NgxFeatureCommonInfo
{
    /// <summary>The folders (wide strings), in the order they are searched.</summary>
    public char** Paths;
    public uint PathCount;
    public nint InternalData;

    /// <summary>(message, level, feature): called from any thread.</summary>
    public delegate* unmanaged[Cdecl]<byte*, int, int, void> LoggingCallback;

    /// <summary>0 = off, 1 = on, 2 = verbose.</summary>
    public int MinimumLoggingLevel;

    public byte DisableOtherLoggingSinks;
}
