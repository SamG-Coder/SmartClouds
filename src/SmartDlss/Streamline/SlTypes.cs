using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartDlss.Streamline;

// NVIDIA Streamline's structures as its headers lay them out (include/sl_*.h, SDK 2.14.16), for
// calling sl.interposer.dll and its features directly from C#. Each begins as sl::BaseStructure
// does: a pointer to the next in a chain, the structure's type (a GUID) and its version. Sizes and
// offsets follow MSVC's x64 layout; Sl.CheckLayouts compares them with the headers' at start.

/// <summary>sl::BaseStructure: what every structure of Streamline's begins with.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SlHeader
{
    public void* Next;
    public Guid Type;
    public nuint Version;

    public SlHeader(Guid type, uint version)
    {
        Next = null;
        Type = type;
        Version = version;
    }
}

/// <summary>sl::Result.</summary>
internal enum SlResult
{
    Ok,
    ErrorIO,
    ErrorDriverOutOfDate,
    ErrorOSOutOfDate,
    ErrorOSDisabledHWS,
    ErrorDeviceNotCreated,
    ErrorNoSupportedAdapterFound,
    ErrorAdapterNotSupported,
    ErrorNoPlugins,
    ErrorVulkanAPI,
    ErrorDXGIAPI,
    ErrorD3DAPI,
    ErrorNRDAPI,
    ErrorNVAPI,
    ErrorReflexAPI,
    ErrorNGXFailed,
    ErrorJSONParsing,
    ErrorMissingProxy,
    ErrorMissingResourceState,
    ErrorInvalidIntegration,
    ErrorMissingInputParameter,
    ErrorNotInitialized,
    ErrorComputeFailed,
    ErrorInitNotCalled,
    ErrorExceptionHandler,
    ErrorInvalidParameter,
    ErrorMissingConstants,
    ErrorDuplicatedConstants,
    ErrorMissingOrInvalidAPI,
    ErrorCommonConstantsMissing,
    ErrorUnsupportedInterface,
    ErrorFeatureMissing,
    ErrorFeatureNotSupported,
    ErrorFeatureMissingHooks,
    ErrorFeatureFailedToLoad,
    ErrorFeatureWrongPriority,
    ErrorFeatureMissingDependency,
    ErrorFeatureManagerInvalidState,
    ErrorInvalidState,
    WarnOutOfVRAM,
}

/// <summary>sl::Feature ids.</summary>
internal static class SlFeature
{
    public const uint Reflex = 3;
    public const uint Pcl = 4;
    public const uint FrameGeneration = 1000;   // kFeatureDLSS_G
}

/// <summary>sl::BufferType ids of what is tagged.</summary>
internal static class SlBuffer
{
    public const uint Depth = 0;
    public const uint MotionVectors = 1;
    public const uint HudlessColor = 2;
    public const uint UiColorAndAlpha = 23;
}

/// <summary>sl::PreferenceFlags.</summary>
[Flags]
internal enum SlPreferenceFlags : ulong
{
    DisableCommandListStateTracking = 1 << 0,
    DisableDebugText = 1 << 1,
    UseManualHooking = 1 << 2,
    AllowOta = 1 << 3,
    BypassOSVersionCheck = 1 << 4,
    UseDxgiFactoryProxy = 1 << 5,
    LoadDownloadedPlugins = 1 << 6,
    UseFrameBasedResourceTagging = 1 << 7,
}

/// <summary>sl::Preferences (kStructVersion1).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SlPreferences
{
    public static readonly Guid TypeId = new(0x1ca10965, 0xbf8e, 0x432b, 0x8d, 0xa1, 0x67, 0x16, 0xd8, 0x79, 0xfb, 0x14);

    public SlHeader Header;
    public byte ShowConsole;
    public uint LogLevel;                 // 0 off, 1 default, 2 verbose
    public char** PathsToPlugins;
    public uint NumPathsToPlugins;
    public char* PathToLogsAndData;
    public void* AllocateCallback;
    public void* ReleaseCallback;
    public delegate* unmanaged<uint, byte*, void> LogMessageCallback;
    public SlPreferenceFlags Flags;
    public uint* FeaturesToLoad;
    public uint NumFeaturesToLoad;
    public uint ApplicationId;
    public uint Engine;                   // 0: an engine of its own
    public byte* EngineVersion;
    public byte* ProjectId;
    public uint RenderApi;                // 2: Vulkan
}

/// <summary>sl::Extent: a rectangle of an image (all zero for the whole of it).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SlExtent
{
    public uint Top, Left, Width, Height;
}

/// <summary>sl::Resource (kStructVersion1): an image as Streamline is told of it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SlResource
{
    public static readonly Guid TypeId = new(0x3a9d70cf, 0x2418, 0x4b72, 0x83, 0x91, 0x13, 0xf8, 0x72, 0x1c, 0x72, 0x61);

    public SlHeader Header;
    public byte ResourceType;             // 0: a 2D texture
    public ulong Native;                  // VkImage
    public ulong Memory;                  // VkDeviceMemory, or 0
    public ulong View;                    // VkImageView
    public uint State;                    // VkImageLayout when it is used
    public uint Width, Height, NativeFormat, MipLevels, ArrayLayers;
    public ulong GpuVirtualAddress;
    public uint Flags;                    // VkImageCreateFlags
    public uint Usage;                    // VkImageUsageFlags
    public ushort InternalFlags;
    public ushort Reserved;
}

/// <summary>sl::ResourceTag (kStructVersion1).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SlResourceTag
{
    public static readonly Guid TypeId = new(0x4c6a5aad, 0xb445, 0x496c, 0x87, 0xff, 0x1a, 0xf3, 0x84, 0x5b, 0xe6, 0x53);

    public SlHeader Header;
    public SlResource* Resource;
    public uint BufferType;
    public uint Lifecycle;                // 1: valid until the frame is presented
    public SlExtent Extent;
}

/// <summary>sl::ViewportHandle (kStructVersion1).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SlViewport
{
    public static readonly Guid TypeId = new(0x171b6435, 0x9b3c, 0x4fc8, 0x99, 0x94, 0xfb, 0xe5, 0x25, 0x69, 0xaa, 0xa4);

    public SlHeader Header;
    public uint Value;

    public SlViewport(uint value)
    {
        Header = new SlHeader(TypeId, 1);
        Value = value;
    }
}

/// <summary>sl::AdapterInfo (kStructVersion1).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SlAdapterInfo
{
    public static readonly Guid TypeId = new(0x0677315f, 0xa746, 0x4492, 0x9f, 0x42, 0xcb, 0x61, 0x42, 0xc9, 0xc3, 0xd4);

    public SlHeader Header;
    public byte* DeviceLuid;
    public uint DeviceLuidSize;
    public nint VkPhysicalDevice;
}

/// <summary>sl::Version.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SlVersion
{
    public uint Major, Minor, Build;

    public override string ToString() => $"{Major}.{Minor}.{Build}";
}

/// <summary>sl::FeatureRequirements (kStructVersion2).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SlFeatureRequirements
{
    public static readonly Guid TypeId = new(0x66714097, 0xac6d, 0x4bc6, 0x89, 0x15, 0x1e, 0x0f, 0x55, 0xa6, 0xb6, 0x1f);

    public const uint VulkanSupported = 1 << 2;
    public const uint VSyncOffRequired = 1 << 3;
    public const uint HardwareSchedulingRequired = 1 << 4;

    public SlHeader Header;
    public uint Flags;
    public uint MaxNumCpuThreads;
    public uint MaxNumViewports;
    public uint NumRequiredTags;
    public uint* RequiredTags;
    public SlVersion OsVersionDetected, OsVersionRequired, DriverVersionDetected, DriverVersionRequired;
    public uint VkNumComputeQueuesRequired;
    public uint VkNumGraphicsQueuesRequired;
    public uint VkNumDeviceExtensions;
    public byte** VkDeviceExtensions;
    public uint VkNumInstanceExtensions;
    public byte** VkInstanceExtensions;
    public uint VkNumFeatures12;
    public byte** VkFeatures12;
    public uint VkNumFeatures13;
    public byte** VkFeatures13;
    public uint VkNumOpticalFlowQueuesRequired;
}

/// <summary>
/// sl::Constants (kStructVersion2): the camera, each frame. Its matrices (sl::float4x4) are four
/// rows, a point times the matrix - as System.Numerics keeps them.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SlConstants
{
    public static readonly Guid TypeId = new(0xdcd35ad7, 0x4e4a, 0x4bad, 0xa9, 0x0c, 0xe0, 0xc4, 0x9e, 0xb2, 0x3a, 0xfe);

    public const byte False = 0, True = 1;

    public SlHeader Header;
    public Matrix4x4 CameraViewToClip;
    public Matrix4x4 ClipToCameraView;
    public Matrix4x4 ClipToLensClip;
    public Matrix4x4 ClipToPrevClip;
    public Matrix4x4 PrevClipToClip;
    public Vector2 JitterOffset;
    public Vector2 MotionVectorScale;
    public Vector2 CameraPinholeOffset;
    public Vector3 CameraPosition;
    public Vector3 CameraUp;
    public Vector3 CameraRight;
    public Vector3 CameraForward;
    public float CameraNear;
    public float CameraFar;
    public float CameraFov;
    public float CameraAspectRatio;
    public float MotionVectorsInvalidValue;
    public byte DepthInverted;
    public byte CameraMotionIncluded;
    public byte MotionVectors3D;
    public byte Reset;
    public byte OrthographicProjection;
    public byte MotionVectorsDilated;
    public byte MotionVectorsJittered;
    public float MinRelativeLinearDepthObjectSeparation;
}

/// <summary>sl::DLSSGMode.</summary>
internal enum SlFrameGenerationMode : uint
{
    Off,
    On,
    Auto,
    Dynamic,
}

/// <summary>sl::DLSSGFlags.</summary>
[Flags]
internal enum SlFrameGenerationFlags : uint
{
    None = 0,
    RetainResourcesWhenOff = 1 << 3,
}

/// <summary>sl::DLSSGOptions (kStructVersion5).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SlFrameGenerationOptions
{
    public static readonly Guid TypeId = new(0xfac5f1cb, 0x2dfd, 0x4f36, 0xa1, 0xe6, 0x3a, 0x9e, 0x86, 0x52, 0x56, 0xc5);

    public SlHeader Header;
    public SlFrameGenerationMode Mode;
    public uint NumFramesToGenerate;
    public SlFrameGenerationFlags Flags;
    public uint DynamicResWidth;
    public uint DynamicResHeight;
    public uint NumBackBuffers;
    public uint MvecDepthWidth;
    public uint MvecDepthHeight;
    public uint ColorWidth;
    public uint ColorHeight;
    public uint ColorBufferFormat;
    public uint MvecBufferFormat;
    public uint DepthBufferFormat;
    public uint HudLessBufferFormat;
    public uint UiBufferFormat;
    public void* OnErrorCallback;
    public byte Reserved15;
    public uint QueueParallelismMode;
    public byte EnableUserInterfaceRecomposition;
    public float DynamicTargetFrameRate;
}

/// <summary>sl::DLSSGState (kStructVersion4).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct SlFrameGenerationState
{
    public static readonly Guid TypeId = new(0xcc8ac8e1, 0xa179, 0x44f5, 0x97, 0xfa, 0xe7, 0x41, 0x12, 0xf9, 0xbc, 0x61);

    public SlHeader Header;
    public ulong EstimatedVramUsageInBytes;
    public uint Status;
    public uint MinWidthOrHeight;
    public uint NumFramesActuallyPresented;
    public uint NumFramesToGenerateMax;
    public byte Reserved4;
    public byte IsVsyncSupportAvailable;
    public void* InputsProcessingCompletionFence;
    public ulong LastPresentInputsProcessingCompletionFenceValue;
    public byte IsDynamicMfgSupported;
}

/// <summary>sl::ReflexOptions (kStructVersion1).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SlReflexOptions
{
    public static readonly Guid TypeId = new(0xf03af81a, 0x6d0b, 0x4902, 0xa6, 0x51, 0xc4, 0x96, 0x5e, 0x21, 0x54, 0x34);

    public SlHeader Header;
    public uint Mode;                     // 0 off, 1 low latency, 2 low latency with boost
    public uint FrameLimitUs;
    public byte UseMarkersToOptimize;
    public ushort VirtualKey;
    public uint IdThread;
}

/// <summary>sl::PCLMarker: where in a frame the game is, for Reflex and the measure of latency.</summary>
internal enum SlMarker : uint
{
    SimulationStart = 0,
    SimulationEnd = 1,
    RenderSubmitStart = 2,
    RenderSubmitEnd = 3,
    PresentStart = 4,
    PresentEnd = 5,
}
