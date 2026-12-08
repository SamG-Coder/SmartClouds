using System.Runtime.InteropServices;
using SmartEngine;

namespace SmartDlss.Streamline;

/// <summary>
/// NVIDIA Streamline's interposer (sl.interposer.dll) loaded and its functions found: the core ones
/// it exports (sl.h), and once the device is made, the features' own (sl_dlss_g.h, sl_reflex.h,
/// sl_pcl.h) through slGetFeatureFunction. Every C++ reference parameter is a pointer here.
/// </summary>
internal sealed unsafe class Sl
{
    /// <summary>The SDK version these calls are made in (sl_version.h: 2.14.16).</summary>
    private const ulong SdkVersion = (2ul << 48) | (14ul << 32) | (16ul << 16) | 0xfedc;

    public string Path { get; }

    // Core (sl.h).
    public readonly delegate* unmanaged<SlPreferences*, ulong, SlResult> Init;
    public readonly delegate* unmanaged<SlResult> Shutdown;
    public readonly delegate* unmanaged<uint, SlAdapterInfo*, SlResult> IsFeatureSupported;
    public readonly delegate* unmanaged<uint, SlFeatureRequirements*, SlResult> GetFeatureRequirements;
    public readonly delegate* unmanaged<uint, byte*, void**, SlResult> GetFeatureFunction;
    public readonly delegate* unmanaged<nint*, uint*, SlResult> GetNewFrameToken;
    public readonly delegate* unmanaged<SlConstants*, nint, SlViewport*, SlResult> SetConstants;
    public readonly delegate* unmanaged<nint, SlViewport*, SlResourceTag*, uint, nint, SlResult> SetTagForFrame;
    public readonly delegate* unmanaged<uint, SlViewport*, SlResult> FreeResources;

    // Features' (found once the device is made).
    public delegate* unmanaged<SlViewport*, SlFrameGenerationState*, SlFrameGenerationOptions*, SlResult> FrameGenerationGetState;
    public delegate* unmanaged<SlViewport*, SlFrameGenerationOptions*, SlResult> FrameGenerationSetOptions;
    public delegate* unmanaged<SlReflexOptions*, SlResult> ReflexSetOptions;
    public delegate* unmanaged<nint, SlResult> ReflexSleep;
    public delegate* unmanaged<SlMarker, nint, SlResult> SetMarker;

    private Sl(string path, nint module)
    {
        Path = path;
        Init = (delegate* unmanaged<SlPreferences*, ulong, SlResult>)NativeLibrary.GetExport(module, "slInit");
        Shutdown = (delegate* unmanaged<SlResult>)NativeLibrary.GetExport(module, "slShutdown");
        IsFeatureSupported = (delegate* unmanaged<uint, SlAdapterInfo*, SlResult>)NativeLibrary.GetExport(module, "slIsFeatureSupported");
        GetFeatureRequirements = (delegate* unmanaged<uint, SlFeatureRequirements*, SlResult>)NativeLibrary.GetExport(module, "slGetFeatureRequirements");
        GetFeatureFunction = (delegate* unmanaged<uint, byte*, void**, SlResult>)NativeLibrary.GetExport(module, "slGetFeatureFunction");
        GetNewFrameToken = (delegate* unmanaged<nint*, uint*, SlResult>)NativeLibrary.GetExport(module, "slGetNewFrameToken");
        SetConstants = (delegate* unmanaged<SlConstants*, nint, SlViewport*, SlResult>)NativeLibrary.GetExport(module, "slSetConstants");
        SetTagForFrame = (delegate* unmanaged<nint, SlViewport*, SlResourceTag*, uint, nint, SlResult>)NativeLibrary.GetExport(module, "slSetTagForFrame");
        FreeResources = (delegate* unmanaged<uint, SlViewport*, SlResult>)NativeLibrary.GetExport(module, "slFreeResources");
    }

    /// <summary>
    /// Loads the interposer from a folder, if it is there and signed (Windows' own check of its
    /// signature, as NVIDIA asks), and starts Streamline with frame generation, Reflex and PC
    /// latency asked for. Must come before anything of Vulkan's is called.
    /// </summary>
    public static Sl? Start(string folder, out string? why)
    {
        CheckLayouts();
        string path = System.IO.Path.Combine(folder, "sl.interposer.dll");
        if (!File.Exists(path))
        {
            why = $"NVIDIA Streamline (sl.interposer.dll) is not in {folder}";
            return null;
        }

        if (!Signed(path))
        {
            why = $"{path} is not signed: it is not used";
            return null;
        }

        nint module = NativeLibrary.Load(path);
        var sl = new Sl(path, module);
        why = sl.Begin(folder);
        return why is null ? sl : null;
    }

    private string? Begin(string folder)
    {
        // Kept for as long as Streamline runs.
        char* plugins = Wide(folder);
        char** paths = (char**)NativeMemory.Alloc((nuint)sizeof(char*));
        paths[0] = plugins;
        uint* features = (uint*)NativeMemory.Alloc(3 * sizeof(uint));
        features[0] = SlFeature.FrameGeneration;
        features[1] = SlFeature.Reflex;
        features[2] = SlFeature.Pcl;

        string? logs = Environment.GetEnvironmentVariable("SMARTCORE_SL_LOG") is { Length: > 0 }
            ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartCore", "Streamline")
            : null;
        if (logs is not null)
        {
            Directory.CreateDirectory(logs);
        }

        SlPreferences preferences = new()
        {
            Header = new SlHeader(SlPreferences.TypeId, 1),
            LogLevel = logs is not null ? 2u : 1u,
            PathsToPlugins = paths,
            NumPathsToPlugins = 1,
            PathToLogsAndData = logs is null ? null : Wide(logs),
            LogMessageCallback = &OnLog,
            // Nothing fetched over the network: only the libraries beside the game are used.
            Flags = SlPreferenceFlags.DisableCommandListStateTracking | SlPreferenceFlags.DisableDebugText | SlPreferenceFlags.UseFrameBasedResourceTagging,
            FeaturesToLoad = features,
            NumFeaturesToLoad = 3,
            Engine = 0,
            EngineVersion = Utf8("0.1"),
            ProjectId = Utf8("5b0e9f62-8d1c-4c7a-9e3b-2f6a4d8c1e57"),
            RenderApi = 2,
        };

        SlResult result = Init(&preferences, SdkVersion);
        return result == SlResult.Ok ? null : $"Streamline could not start: {result}";
    }

    /// <summary>Finds the features' functions. Only once the device is made.</summary>
    public string? FindFeatureFunctions()
    {
        void* function;
        if (!Find(SlFeature.FrameGeneration, "slDLSSGGetState", &function))
        {
            return "frame generation's functions are not there";
        }

        FrameGenerationGetState = (delegate* unmanaged<SlViewport*, SlFrameGenerationState*, SlFrameGenerationOptions*, SlResult>)function;
        if (!Find(SlFeature.FrameGeneration, "slDLSSGSetOptions", &function))
        {
            return "frame generation's functions are not there";
        }

        FrameGenerationSetOptions = (delegate* unmanaged<SlViewport*, SlFrameGenerationOptions*, SlResult>)function;
        if (!Find(SlFeature.Reflex, "slReflexSetOptions", &function))
        {
            return "Reflex's functions are not there";
        }

        ReflexSetOptions = (delegate* unmanaged<SlReflexOptions*, SlResult>)function;
        if (!Find(SlFeature.Reflex, "slReflexSleep", &function))
        {
            return "Reflex's functions are not there";
        }

        ReflexSleep = (delegate* unmanaged<nint, SlResult>)function;
        if (!Find(SlFeature.Pcl, "slPCLSetMarker", &function))
        {
            return "PC latency's functions are not there";
        }

        SetMarker = (delegate* unmanaged<SlMarker, nint, SlResult>)function;
        return null;
    }

    private bool Find(uint feature, string name, void** function)
    {
        byte* utf8 = Utf8(name);
        SlResult result = GetFeatureFunction(feature, utf8, function);
        NativeMemory.Free(utf8);
        return result == SlResult.Ok && *function != null;
    }

    [UnmanagedCallersOnly]
    private static void OnLog(uint type, byte* message)
    {
        string text = (Marshal.PtrToStringUTF8((nint)message) ?? string.Empty).TrimEnd();
        switch (type)
        {
            case 2:
                Log.Error($"[streamline] {text}");
                break;
            case 1:
                Log.Warn($"[streamline] {text}");
                break;
            default:
                if (Environment.GetEnvironmentVariable("SMARTCORE_SL_LOG") is { Length: > 0 })
                {
                    Log.Info($"[streamline] {text}");
                }

                break;
        }
    }

    private static char* Wide(string text)
    {
        char* copy = (char*)NativeMemory.AllocZeroed((nuint)(sizeof(char) * (text.Length + 1)));
        text.AsSpan().CopyTo(new Span<char>(copy, text.Length));
        return copy;
    }

    private static byte* Utf8(string text)
    {
        int length = System.Text.Encoding.UTF8.GetByteCount(text);
        byte* copy = (byte*)NativeMemory.AllocZeroed((nuint)(length + 1));
        System.Text.Encoding.UTF8.GetBytes(text, new Span<byte>(copy, length));
        return copy;
    }

    // ---- Windows' check of a file's signature (WinVerifyTrust) ----

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustFileInfo
    {
        public uint Size;
        public char* FilePath;
        public nint File;
        public Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public void* PolicyCallbackData;
        public void* SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public TrustFileInfo* File;
        public uint StateAction;
        public nint StateData;
        public char* UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public void* SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint window, Guid* action, TrustData* data);

    /// <summary>True if Windows finds the file signed, by a publisher it trusts, and unchanged since.</summary>
    private static bool Signed(string path)
    {
        Guid verify = new(0x00aac56b, 0xcd44, 0x11d0, 0x8c, 0xc2, 0x00, 0xc0, 0x4f, 0xc2, 0x95, 0xee);   // WINTRUST_ACTION_GENERIC_VERIFY_V2
        fixed (char* file = path)
        {
            TrustFileInfo info = new() { Size = (uint)sizeof(TrustFileInfo), FilePath = file };
            TrustData data = new()
            {
                Size = (uint)sizeof(TrustData),
                UiChoice = 2,          // no window
                UnionChoice = 1,       // a file
                File = &info,
                StateAction = 1,       // verify
            };
            int result = WinVerifyTrust(-1, &verify, &data);
            data.StateAction = 2;      // let go of what it kept
            WinVerifyTrust(-1, &verify, &data);
            return result == 0;
        }
    }

    /// <summary>The structures' sizes against the headers' (MSVC x64): a mismatch would hand Streamline garbage.</summary>
    private static void CheckLayouts()
    {
        Check<SlPreferences>(144);
        Check<SlResource>(112);
        Check<SlResourceTag>(64);
        Check<SlViewport>(40);
        Check<SlAdapterInfo>(56);
        Check<SlFeatureRequirements>(184);
        Check<SlConstants>(456);
        Check<SlFrameGenerationOptions>(120);
        Check<SlFrameGenerationState>(88);
        Check<SlReflexOptions>(48);
    }

    private static void Check<T>(int size) where T : unmanaged
    {
        if (sizeof(T) != size)
        {
            throw new InvalidOperationException($"{typeof(T).Name} is {sizeof(T)} bytes; Streamline's is {size}.");
        }
    }
}
