using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartDlss.Ngx;
using SmartEngine;
using SmartEngine.Graphics.Vulkan;

namespace SmartDlss;

/// <summary>
/// NGX started on the renderer's device, once, for all of DLSS's modes: the driver's library loaded
/// (<see cref="NgxCore"/>), started with a project id of this engine's own, asked whether DLSS can
/// run here, and asked the size each mode draws the scene at. Started when first needed - when a
/// mode is asked whether it can be used - and shut down when the last mode is let go of.
/// </summary>
internal sealed unsafe class DlssRuntime
{
    /// <summary>NGX's API version these calls are made in (nvsdk_ngx_defs.h NVSDK_NGX_Version_API: 1.5.0).</summary>
    private const int SdkVersion = 0x15;

    /// <summary>An engine of its own (NVSDK_NGX_ENGINE_TYPE_CUSTOM) is known to NGX by an id in the form of a GUID: this engine's.</summary>
    private static ReadOnlySpan<byte> ProjectId => "5b0e9f62-8d1c-4c7a-9e3b-2f6a4d8c1e57"u8;

    private static ReadOnlySpan<byte> EngineVersion => "0.1"u8;

    private readonly VulkanContext _ctx;
    private bool _tried;
    private string? _unavailable;
    private NgxCore? _core;
    private NgxParameters _capabilities;
    private int _users;

    // Kept for as long as NGX runs: it may read them at any time.
    private char* _dataFolder;
    private char** _paths;
    private int _pathCount;
    private NgxFeatureCommonInfo* _info;

    private readonly Dictionary<(uint, uint, DlssMode), (uint Width, uint Height)> _sizes = [];

    public DlssRuntime(VulkanContext ctx) => _ctx = ctx;

    public VulkanContext Context => _ctx;

    /// <summary>The driver's library; only once <see cref="Unavailable"/> is null.</summary>
    public NgxCore Core => _core!;

    /// <summary>Null if DLSS can run here; otherwise why not. Starts NGX the first time it is asked.</summary>
    public string? Unavailable
    {
        get
        {
            Start();
            return _unavailable;
        }
    }

    /// <summary>One more mode uses it.</summary>
    public void Join() => _users++;

    /// <summary>A mode lets go of it; the last one shuts NGX down. The device must be idle.</summary>
    public void Leave()
    {
        if (--_users > 0 || _core is null)
        {
            return;
        }

        if (!_capabilities.IsNull)
        {
            _core.DestroyParameters(_capabilities.Handle);
        }

        _core.Shutdown(_ctx.Device.Handle);
        _core = null;
        Free();
    }

    private void Start()
    {
        if (_tried)
        {
            return;
        }

        _tried = true;
        _unavailable = Begin();
        if (_unavailable is not null)
        {
            Log.Info($"DLSS: unavailable: {_unavailable}.");
        }
    }

    private string? Begin()
    {
        foreach (string extension in Dlss.DeviceExtensions)
        {
            if (!_ctx.HasExtension(extension))
            {
                return $"needs an NVIDIA RTX GPU (the GPU's driver offers no {extension})";
            }
        }

        if (!_ctx.SupportsBufferDeviceAddress)
        {
            return "needs an NVIDIA RTX GPU (the GPU has no buffer device addresses)";
        }

        // NGX looks up the file of the code that calls it (for the game's folder and name), and fails on
        // code compiled as it runs, which lives in no file: only the published, natively compiled game calls it.
        // (Methods are compiled as the game runs only under the JIT. The runtime's own switch for this,
        // RuntimeFeature.IsDynamicCodeSupported, is off in every build of a game set to be published natively.)
        if (System.Runtime.JitInfo.GetCompiledMethodCount() > 0)
        {
            return "runs in the published game only (dotnet publish), not in a build run with the .NET runtime";
        }

        NgxCore? core = NgxCore.Load(out string? why);
        if (core is null)
        {
            return why;
        }

        // Where NGX writes its logs and keeps what it downloads; and where it looks for the DLSS runtime.
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartCore", "NGX");
        Directory.CreateDirectory(data);
        _dataFolder = Wide(data);
        List<string> folders = RuntimeFolders();
        _pathCount = folders.Count;
        _paths = (char**)NativeMemory.AllocZeroed((nuint)(sizeof(char*) * Math.Max(folders.Count, 1)));
        for (int i = 0; i < folders.Count; i++)
        {
            _paths[i] = Wide(folders[i]);
        }

        bool logged = Environment.GetEnvironmentVariable("SMARTCORE_NGX_LOG") is { Length: > 0 };
        _info = (NgxFeatureCommonInfo*)NativeMemory.AllocZeroed((nuint)sizeof(NgxFeatureCommonInfo));
        _info->Paths = _paths;
        _info->PathCount = (uint)folders.Count;
        _info->LoggingCallback = logged ? &OnLog : null;
        _info->MinimumLoggingLevel = logged ? (Environment.GetEnvironmentVariable("SMARTCORE_NGX_LOG") == "2" ? 2 : 1) : 0;

        nint vulkan = NativeLibrary.Load("vulkan-1.dll");
        nint instanceProcs = NativeLibrary.GetExport(vulkan, "vkGetInstanceProcAddr");
        nint deviceProcs = NativeLibrary.GetExport(vulkan, "vkGetDeviceProcAddr");
        int result;
        fixed (byte* project = ProjectId, version = EngineVersion)
        {
            result = core.InitProjectId(
                project, 0, version, _dataFolder, _ctx.Instance.Handle, _ctx.PhysicalDevice.Handle, _ctx.Device.Handle,
                instanceProcs, deviceProcs, SdkVersion, _info);
        }

        if (NgxResult.Failed(result))
        {
            Free();
            return $"NGX could not start: {NgxResult.Describe(result)}";
        }

        _core = core;
        nint capabilities;
        result = core.GetCapabilityParameters(&capabilities);
        if (NgxResult.Failed(result) || capabilities == 0)
        {
            return $"NGX could not say what it can do: {NgxResult.Describe(result)}";
        }

        _capabilities = new NgxParameters(capabilities);
        _capabilities.TryGet("SuperSampling.Available"u8, out int available);
        if (available != 1)
        {
            if (_capabilities.TryGet("SuperSampling.NeedsUpdatedDriver"u8, out int newer) && newer != 0)
            {
                _capabilities.TryGet("SuperSampling.MinDriverVersionMajor"u8, out uint major);
                _capabilities.TryGet("SuperSampling.MinDriverVersionMinor"u8, out uint minor);
                return $"needs NVIDIA driver {major}.{minor} or newer";
            }

            _capabilities.TryGet("SuperSampling.FeatureInitResult"u8, out int init);
            return NgxResult.Failed(init) && ((uint)init & 0xFFFFF) == 4
                ? "the DLSS runtime (nvngx_dlss.dll) was not found: put it beside SmartCore.exe, or name its folder in SMARTCORE_DLSS"
                : $"DLSS is not available on this GPU ({NgxResult.Describe(init)})";
        }

        Log.Info($"DLSS: NGX started from {core.Path}.");
        return null;
    }

    /// <summary>
    /// The folders NGX looks in for the DLSS runtime (nvngx_dlss.dll), besides the game's own and the
    /// driver's: one named in SMARTCORE_DLSS (or the folder of a file named there), and a "dlss"
    /// folder beside the game.
    /// </summary>
    private static List<string> RuntimeFolders()
    {
        List<string> folders = [];
        if (Environment.GetEnvironmentVariable("SMARTCORE_DLSS") is { Length: > 0 } named)
        {
            folders.Add(File.Exists(named) ? Path.GetDirectoryName(Path.GetFullPath(named))! : named);
        }

        folders.Add(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        folders.Add(Path.Combine(AppContext.BaseDirectory, "dlss"));

        // (Only folders that are there: NGX fails on one that is not.)
        return folders.Select(Path.GetFullPath).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The size a mode draws the scene at for a picture of a size, as DLSS gives it; or a share of the
    /// picture's size if it cannot be asked.
    /// </summary>
    public Extent2D RenderSize(Extent2D output, DlssMode mode)
    {
        if (_sizes.TryGetValue((output.Width, output.Height, mode), out (uint Width, uint Height) known))
        {
            return new Extent2D(known.Width, known.Height);
        }

        (uint Width, uint Height) size = Asked(output, mode) ?? Shared(output, mode);
        _sizes[(output.Width, output.Height, mode)] = size;
        return new Extent2D(size.Width, size.Height);
    }

    private (uint, uint)? Asked(Extent2D output, DlssMode mode)
    {
        if (Unavailable is not null || !_capabilities.TryGet("DLSSOptimalSettingsCallback"u8, out nint callback) || callback == 0)
        {
            return null;
        }

        _capabilities.Set("Width"u8, output.Width);
        _capabilities.Set("Height"u8, output.Height);
        _capabilities.Set("PerfQualityValue"u8, (int)Quality(mode));
        _capabilities.Set("RTXValue"u8, 0);
        int result = ((delegate* unmanaged<nint, int>)callback)(_capabilities.Handle);
        if (NgxResult.Failed(result)
            || !_capabilities.TryGet("OutWidth"u8, out uint width) || !_capabilities.TryGet("OutHeight"u8, out uint height)
            || width == 0 || height == 0)
        {
            return null;
        }

        return (width, height);
    }

    private static (uint, uint) Shared(Extent2D output, DlssMode mode)
    {
        float share = mode switch
        {
            DlssMode.Dlaa => 1f,
            DlssMode.Quality => 2f / 3f,
            DlssMode.Balanced => 0.58f,
            DlssMode.Performance => 0.5f,
            _ => 1f / 3f,
        };
        return (Math.Max((uint)MathF.Round(output.Width * share), 1u), Math.Max((uint)MathF.Round(output.Height * share), 1u));
    }

    /// <summary>A mode as NGX knows it.</summary>
    public static NgxPerfQuality Quality(DlssMode mode) => mode switch
    {
        DlssMode.Dlaa => NgxPerfQuality.Dlaa,
        DlssMode.Quality => NgxPerfQuality.MaxQuality,
        DlssMode.Balanced => NgxPerfQuality.Balanced,
        DlssMode.Performance => NgxPerfQuality.MaxPerf,
        _ => NgxPerfQuality.UltraPerformance,
    };

    private static char* Wide(string text)
    {
        char* copy = (char*)NativeMemory.AllocZeroed((nuint)(sizeof(char) * (text.Length + 1)));
        text.AsSpan().CopyTo(new Span<char>(copy, text.Length));
        return copy;
    }

    private void Free()
    {
        for (int i = 0; _paths is not null && i < _pathCount; i++)
        {
            NativeMemory.Free(_paths[i]);
        }

        NativeMemory.Free(_paths);
        NativeMemory.Free(_dataFolder);
        NativeMemory.Free(_info);
        _paths = null;
        _dataFolder = null;
        _info = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnLog(byte* message, int level, int feature)
    {
        string text = Marshal.PtrToStringUTF8((nint)message)?.TrimEnd() ?? string.Empty;
        Log.Info($"[ngx] {text}");
    }
}
