using System.Runtime.InteropServices;
using Microsoft.Win32;
using SmartEngine;

namespace SmartDlss.Ngx;

/// <summary>
/// The NVIDIA driver's NGX library (_nvngx.dll): found where the driver says it put it, loaded, and its
/// Vulkan functions taken by name - the same functions NVIDIA's static library (nvsdk_ngx_s.lib) calls
/// once it has loaded it, with the same arguments; no C or C++ stands between.
/// </summary>
internal sealed unsafe class NgxCore
{
    /// <summary>(project id, engine type, engine version, folder for logs, VkInstance, VkPhysicalDevice, VkDevice, vkGetInstanceProcAddr, vkGetDeviceProcAddr, SDK version, common info)</summary>
    public readonly delegate* unmanaged<byte*, int, byte*, char*, nint, nint, nint, nint, nint, int, NgxFeatureCommonInfo*, int> InitProjectId;

    /// <summary>(VkDevice)</summary>
    public readonly delegate* unmanaged<nint, int> Shutdown;

    /// <summary>(out parameters): what the GPU, driver and runtime can do, and DLSS's sizes.</summary>
    public readonly delegate* unmanaged<nint*, int> GetCapabilityParameters;

    /// <summary>(out parameters): an empty block, for a feature's own settings.</summary>
    public readonly delegate* unmanaged<nint*, int> AllocateParameters;

    /// <summary>(parameters)</summary>
    public readonly delegate* unmanaged<nint, int> DestroyParameters;

    /// <summary>(VkDevice, VkCommandBuffer, feature, parameters, out handle)</summary>
    public readonly delegate* unmanaged<nint, nint, int, nint, nint*, int> CreateFeature;

    /// <summary>(VkCommandBuffer, handle, parameters, progress callback or null)</summary>
    public readonly delegate* unmanaged<nint, nint, nint, nint, int> EvaluateFeature;

    /// <summary>(handle)</summary>
    public readonly delegate* unmanaged<nint, int> ReleaseFeature;

    /// <summary>Where it was loaded from.</summary>
    public string Path { get; }

    private NgxCore(nint library, string path)
    {
        Path = path;
        InitProjectId = (delegate* unmanaged<byte*, int, byte*, char*, nint, nint, nint, nint, nint, int, NgxFeatureCommonInfo*, int>)Export(library, "NVSDK_NGX_VULKAN_Init_ProjectID_Ext");
        Shutdown = (delegate* unmanaged<nint, int>)Export(library, "NVSDK_NGX_VULKAN_Shutdown1");
        GetCapabilityParameters = (delegate* unmanaged<nint*, int>)Export(library, "NVSDK_NGX_VULKAN_GetCapabilityParameters");
        AllocateParameters = (delegate* unmanaged<nint*, int>)Export(library, "NVSDK_NGX_VULKAN_AllocateParameters");
        DestroyParameters = (delegate* unmanaged<nint, int>)Export(library, "NVSDK_NGX_VULKAN_DestroyParameters");
        CreateFeature = (delegate* unmanaged<nint, nint, int, nint, nint*, int>)Export(library, "NVSDK_NGX_VULKAN_CreateFeature1");
        EvaluateFeature = (delegate* unmanaged<nint, nint, nint, nint, int>)Export(library, "NVSDK_NGX_VULKAN_EvaluateFeature");
        ReleaseFeature = (delegate* unmanaged<nint, int>)Export(library, "NVSDK_NGX_VULKAN_ReleaseFeature");
    }

    private static nint Export(nint library, string name) =>
        NativeLibrary.TryGetExport(library, name, out nint address)
            ? address
            : throw new EntryPointNotFoundException($"{name} is not in the NGX library.");

    /// <summary>The driver's NGX library, or null (and why not) if there is none to be loaded.</summary>
    public static NgxCore? Load(out string? why)
    {
        why = null;
        if (!OperatingSystem.IsWindows())
        {
            why = "DLSS runs on Windows only here";
            return null;
        }

        foreach (string path in Candidates())
        {
            if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out nint library))
            {
                continue;
            }

            try
            {
                return new NgxCore(library, path);
            }
            catch (EntryPointNotFoundException ex)
            {
                Log.Warn($"DLSS: {path}: {ex.Message}");
                NativeLibrary.Free(library);
            }
        }

        why = "the NVIDIA driver's NGX library (_nvngx.dll) was not found: DLSS needs an NVIDIA RTX GPU and its driver";
        return null;
    }

    /// <summary>
    /// Where the driver's NGX library may be: a file named in SMARTCORE_NGX_CORE; then the folders the
    /// driver writes into the registry when it is installed (as NVIDIA's loader looks them up); then
    /// the driver's own folders in the driver store, the newest first.
    /// </summary>
    private static IEnumerable<string> Candidates()
    {
        if (Environment.GetEnvironmentVariable("SMARTCORE_NGX_CORE") is { Length: > 0 } named)
        {
            yield return named;
        }

        if (!OperatingSystem.IsWindows())
        {
            yield break;
        }

        (string Key, string Value)[] keys =
        [
            (@"SYSTEM\CurrentControlSet\Services\nvlddmkm\Parameters\NGXCore", "NGXPath"),
            (@"SYSTEM\CurrentControlSet\Services\nvlddmkm\NGXCore", "NGXPath"),
            (@"SOFTWARE\NVIDIA Corporation\Global\NGXCore", "FullPath"),
        ];
        foreach ((string key, string value) in keys)
        {
            string? folder = null;
            try
            {
                using RegistryKey? opened = Registry.LocalMachine.OpenSubKey(key);
                folder = opened?.GetValue(value) as string;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
            }

            if (folder is { Length: > 0 })
            {
                yield return System.IO.Path.Combine(folder, "_nvngx.dll");
                yield return System.IO.Path.Combine(folder, "nvngx.dll");
            }
        }

        string store = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "DriverStore", "FileRepository");
        IEnumerable<string> found = [];
        try
        {
            found = Directory.EnumerateDirectories(store, "nv*")
                .Select(folder => System.IO.Path.Combine(folder, "_nvngx.dll"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        foreach (string path in found)
        {
            yield return path;
        }
    }
}
