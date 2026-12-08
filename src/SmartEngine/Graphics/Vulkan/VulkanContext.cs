using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Silk.NET.Core;
using Silk.NET.Core.Contexts;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.EXT;
using Silk.NET.Vulkan.Extensions.KHR;
using SmartEngine;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// Everything that lives for the whole run: instance, debug messenger, surface, the chosen GPU,
/// the logical device, its queues, a command pool, a descriptor pool and the shared samplers.
/// Requires Vulkan 1.3 (dynamic rendering + synchronization2), so there are no render pass or
/// framebuffer objects.
/// </summary>
public sealed unsafe class VulkanContext : IDisposable
{
    private const string ValidationLayerName = "VK_LAYER_KHRONOS_validation";
    private const uint MaxDescriptorSets = 256;

    /// <summary>What ray queries need: the structures themselves, the shader feature, and a dependency of the first.</summary>
    private static readonly string[] RayQueryExtensions =
    [
        "VK_KHR_acceleration_structure",
        "VK_KHR_ray_query",
        "VK_KHR_deferred_host_operations",
    ];

    private Instance _instance;
    private DebugUtilsMessengerEXT _debugMessenger;
    private ExtDebugUtils? _debugUtils;
    private SurfaceKHR _surface;
    private PhysicalDevice _physicalDevice;
    private Device _device;
    private Queue _graphicsQueue;
    private Queue _presentQueue;
    private CommandPool _commandPool;
    private DescriptorPool _descriptorPool;
    private readonly bool _allowRayQuery;
    private readonly string _applicationName;
    private readonly IReadOnlyList<string> _wantedInstanceExtensions;
    private readonly IReadOnlyList<string> _wantedDeviceExtensions;
    private readonly HashSet<string> _enabledExtensions = [];

    public Vk Vk { get; }
    public KhrSurface KhrSurface { get; }
    public KhrSwapchain KhrSwapchain { get; }
    public SamplerSet Samplers { get; }

    public Instance Instance => _instance;
    public SurfaceKHR Surface => _surface;
    /// <summary>True if samplers may filter along a slant (anisotropic filtering).</summary>
    public bool SupportsAnisotropy { get; private set; }

    /// <summary>True if images may be kept in the BC formats (block compression: BC1 to BC7).</summary>
    public bool SupportsBlockCompression { get; private set; }

    public PhysicalDevice PhysicalDevice => _physicalDevice;
    public Device Device => _device;
    public Queue GraphicsQueue => _graphicsQueue;
    public Queue PresentQueue => _presentQueue;
    public CommandPool CommandPool => _commandPool;

    /// <summary>Shared pool for the handful of descriptor sets the renderer allocates (see <see cref="Descriptors"/>).</summary>
    public DescriptorPool DescriptorPool => _descriptorPool;

    /// <summary>Queue family used for graphics and compute work.</summary>
    public uint GraphicsFamily { get; private set; }
    public uint PresentFamily { get; private set; }
    public string DeviceName { get; private set; } = "unknown";

    /// <summary>
    /// True if shaders can trace rays through <see cref="AccelerationStructure"/>s (hardware ray
    /// tracing). Optional: only renderers that trace rays need it.
    /// </summary>
    public bool SupportsRayQuery { get; private set; }

    /// <summary>The acceleration structure API, or null without <see cref="SupportsRayQuery"/>.</summary>
    public KhrAccelerationStructure? AccelerationStructures { get; private set; }

    /// <summary>Alignment the driver requires for the scratch memory of an acceleration structure build.</summary>
    public uint AccelerationScratchAlignment { get; private set; }

    /// <summary>The most samples per pixel a multisampled colour and depth target can both have on this GPU.</summary>
    public SampleCountFlags MaxSampleCount { get; private set; } = SampleCountFlags.Count1Bit;

    /// <summary>The widest and tallest a 2D image may be on this GPU (texels).</summary>
    public uint MaxImageDimension2D { get; private set; } = 4096;

    /// <summary>
    /// True if the device was made with this extension (one asked for as wanted, that the GPU has;
    /// or one the context always takes).
    /// </summary>
    public bool HasExtension(string name) => _enabledExtensions.Contains(name);

    /// <summary>True if buffers can be given addresses that shaders read through (Vulkan 1.2's bufferDeviceAddress).</summary>
    public bool SupportsBufferDeviceAddress { get; private set; }

    /// <param name="applicationName">Name reported to the driver and to debugging tools.</param>
    /// <param name="allowRayQuery">False to ignore the GPU's ray-tracing support (to compare, or to rule it out when diagnosing).</param>
    /// <param name="wantedInstanceExtensions">Instance extensions to enable where they are offered (a module's: an upscaler's); none are required.</param>
    /// <param name="wantedDeviceExtensions">Device extensions to enable where the GPU offers them (see <see cref="HasExtension"/>).</param>
    /// <param name="loader">A library to take Vulkan from instead of the system's (vulkan-1.dll), or null.</param>
    public VulkanContext(
        string applicationName, IVkSurface windowSurface, bool enableValidation, bool allowRayQuery = true,
        IReadOnlyList<string>? wantedInstanceExtensions = null, IReadOnlyList<string>? wantedDeviceExtensions = null,
        VulkanLoader? loader = null)
    {
        Vk = loader is null ? Vk.GetApi() : LoadFrom(loader.Library);
        Loader = loader;
        _applicationName = applicationName;
        _allowRayQuery = allowRayQuery;
        _wantedInstanceExtensions = wantedInstanceExtensions ?? [];
        _wantedDeviceExtensions = wantedDeviceExtensions ?? [];

        bool validation = enableValidation && IsLayerAvailable(ValidationLayerName);
        if (enableValidation && !validation)
        {
            Log.Warn($"{ValidationLayerName} is not installed; continuing without validation.");
        }

        CreateInstance(windowSurface, validation);
        if (validation)
        {
            CreateDebugMessenger();
        }

        if (!Vk.TryGetInstanceExtension(_instance, out KhrSurface khrSurface))
        {
            throw new NotSupportedException("VK_KHR_surface is not available.");
        }

        KhrSurface = khrSurface;
        _surface = loader is null ? windowSurface.Create<AllocationCallbacks>(_instance.ToHandle(), null).ToSurface() : CreateWin32Surface(loader);

        PickPhysicalDevice();
        CreateDevice();

        if (!Vk.TryGetDeviceExtension(_instance, _device, out KhrSwapchain khrSwapchain))
        {
            throw new NotSupportedException("VK_KHR_swapchain is not available.");
        }

        KhrSwapchain = khrSwapchain;

        if (SupportsRayQuery)
        {
            LoadAccelerationStructureApi();
        }

        CommandPoolCreateInfo poolInfo = new()
        {
            SType = StructureType.CommandPoolCreateInfo,
            Flags = CommandPoolCreateFlags.ResetCommandBufferBit,
            QueueFamilyIndex = GraphicsFamily,
        };
        Vk.CreateCommandPool(_device, &poolInfo, null, out _commandPool).Check();

        CreateDescriptorPool();
        Samplers = new SamplerSet(this);
    }

    /// <summary>The library Vulkan was taken from instead of the system's, or null.</summary>
    public VulkanLoader? Loader { get; }

    /// <summary>
    /// Vulkan taken from a library that stands in for the system's (vulkan-1.dll) and exports the
    /// same: its own functions where it has them, and every other one through its
    /// vkGetInstanceProcAddr and vkGetDeviceProcAddr - as Silk.NET's Vk.GetApi takes them from the system's.
    /// </summary>
    private static Vk LoadFrom(string library)
    {
        nint module = NativeLibrary.Load(library);
        var context = new MultiNativeContext(
            new LamdaNativeContext(name => NativeLibrary.TryGetExport(module, name, out nint found) ? found : 0), null);
        var vk = new Vk(context);
        context.Contexts[1] = new LamdaNativeContext(name =>
        {
            if (name.EndsWith("ProcAddr", StringComparison.Ordinal))
            {
                return 0;
            }

            nint found = vk.GetDeviceProcAddr(vk.CurrentDevice.GetValueOrDefault(), name);
            return found != 0 ? found : vk.GetInstanceProcAddr(vk.CurrentInstance.GetValueOrDefault(), name);
        });
        return vk;
    }

    /// <summary>
    /// The window's surface made through Vulkan as it was loaded (<see cref="Loader"/>), not through
    /// the windowing library's own: a stand-in library must see the surface made.
    /// </summary>
    private SurfaceKHR CreateWin32Surface(VulkanLoader loader)
    {
        if (!Vk.TryGetInstanceExtension(_instance, out KhrWin32Surface win32))
        {
            throw new NotSupportedException("VK_KHR_win32_surface is not available.");
        }

        Win32SurfaceCreateInfoKHR info = new()
        {
            SType = StructureType.Win32SurfaceCreateInfoKhr,
            Hinstance = loader.Win32Instance,
            Hwnd = loader.Win32Window,
        };
        win32.CreateWin32Surface(_instance, &info, null, out SurfaceKHR surface).Check();
        win32.Dispose();
        return surface;
    }

    public void WaitIdle() => Vk.DeviceWaitIdle(_device);

    /// <summary>
    /// Starts a one-off command buffer for setup work (e.g. generating textures at start-up).
    /// Finish it with <see cref="SubmitImmediate"/>.
    /// </summary>
    public CommandBuffer BeginImmediate()
    {
        CommandBufferAllocateInfo allocInfo = new()
        {
            SType = StructureType.CommandBufferAllocateInfo,
            CommandPool = _commandPool,
            Level = CommandBufferLevel.Primary,
            CommandBufferCount = 1,
        };
        Vk.AllocateCommandBuffers(_device, &allocInfo, out CommandBuffer cmd).Check();

        CommandBufferBeginInfo beginInfo = new()
        {
            SType = StructureType.CommandBufferBeginInfo,
            Flags = CommandBufferUsageFlags.OneTimeSubmitBit,
        };
        Vk.BeginCommandBuffer(cmd, &beginInfo).Check();
        return cmd;
    }

    /// <summary>Submits a command buffer from <see cref="BeginImmediate"/> and blocks until the GPU has finished it.</summary>
    public void SubmitImmediate(CommandBuffer cmd)
    {
        Vk.EndCommandBuffer(cmd).Check();

        SubmitInfo submitInfo = new()
        {
            SType = StructureType.SubmitInfo,
            CommandBufferCount = 1,
            PCommandBuffers = &cmd,
        };
        Vk.QueueSubmit(_graphicsQueue, 1, &submitInfo, default).Check();
        Vk.QueueWaitIdle(_graphicsQueue).Check();
        Vk.FreeCommandBuffers(_device, _commandPool, 1, &cmd);
    }

    /// <summary>Finds a memory type allowed by <paramref name="typeBits"/> that has all of <paramref name="properties"/>.</summary>
    public uint FindMemoryType(uint typeBits, MemoryPropertyFlags properties)
    {
        Vk.GetPhysicalDeviceMemoryProperties(_physicalDevice, out PhysicalDeviceMemoryProperties memory);
        for (int i = 0; i < memory.MemoryTypeCount; i++)
        {
            if ((typeBits & (1u << i)) != 0 && (memory.MemoryTypes[i].PropertyFlags & properties) == properties)
            {
                return (uint)i;
            }
        }

        throw new NotSupportedException($"No memory type with properties {properties}.");
    }

    public ShaderModule CreateShaderModule(ReadOnlySpan<byte> spirv)
    {
        fixed (byte* code = spirv)
        {
            ShaderModuleCreateInfo createInfo = new()
            {
                SType = StructureType.ShaderModuleCreateInfo,
                CodeSize = (nuint)spirv.Length,
                PCode = (uint*)code,
            };
            Vk.CreateShaderModule(_device, &createInfo, null, out ShaderModule module).Check();
            return module;
        }
    }

    private bool IsLayerAvailable(string layerName)
    {
        uint count = 0;
        Vk.EnumerateInstanceLayerProperties(&count, (LayerProperties*)null).Check();
        var layers = new LayerProperties[count];
        fixed (LayerProperties* p = layers)
        {
            Vk.EnumerateInstanceLayerProperties(&count, p).Check();
            for (uint i = 0; i < count; i++)
            {
                if (Marshal.PtrToStringUTF8((nint)p[i].LayerName) == layerName)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void CreateInstance(IVkSurface windowSurface, bool validation)
    {
        byte** required = windowSurface.GetRequiredExtensions(out uint requiredCount);
        var extensions = new List<string>(SilkMarshal.PtrToStringArray((nint)required, (int)requiredCount));
        if (validation)
        {
            extensions.Add(ExtDebugUtils.ExtensionName);
        }

        HashSet<string> offered = InstanceExtensionsOffered();
        foreach (string wanted in _wantedInstanceExtensions)
        {
            if (offered.Contains(wanted) && !extensions.Contains(wanted))
            {
                extensions.Add(wanted);
            }
        }

        _enabledExtensions.UnionWith(extensions);
        byte** extensionNames = (byte**)SilkMarshal.StringArrayToPtr(extensions.ToArray());
        byte** layerNames = validation ? (byte**)SilkMarshal.StringArrayToPtr(new[] { ValidationLayerName }) : null;
        byte* appName = (byte*)SilkMarshal.StringToPtr(_applicationName);
        try
        {
            ApplicationInfo appInfo = new()
            {
                SType = StructureType.ApplicationInfo,
                PApplicationName = appName,
                ApplicationVersion = new Version32(0, 1, 0),
                PEngineName = appName,
                EngineVersion = new Version32(0, 1, 0),
                ApiVersion = Vk.Version13,
            };

            InstanceCreateInfo createInfo = new()
            {
                SType = StructureType.InstanceCreateInfo,
                PApplicationInfo = &appInfo,
                EnabledExtensionCount = (uint)extensions.Count,
                PpEnabledExtensionNames = extensionNames,
                EnabledLayerCount = validation ? 1u : 0u,
                PpEnabledLayerNames = layerNames,
            };

            Vk.CreateInstance(&createInfo, null, out _instance).Check();
        }
        finally
        {
            SilkMarshal.Free((nint)appName);
            SilkMarshal.Free((nint)extensionNames);
            if (layerNames != null)
            {
                SilkMarshal.Free((nint)layerNames);
            }
        }
    }

    private HashSet<string> InstanceExtensionsOffered()
    {
        uint count = 0;
        Vk.EnumerateInstanceExtensionProperties((byte*)null, &count, (ExtensionProperties*)null).Check();
        var available = new ExtensionProperties[count];
        HashSet<string> names = [];
        fixed (ExtensionProperties* p = available)
        {
            Vk.EnumerateInstanceExtensionProperties((byte*)null, &count, p).Check();
            for (uint i = 0; i < count; i++)
            {
                names.Add(Marshal.PtrToStringUTF8((nint)p[i].ExtensionName) ?? string.Empty);
            }
        }

        return names;
    }

    private void CreateDebugMessenger()
    {
        if (!Vk.TryGetInstanceExtension(_instance, out ExtDebugUtils debugUtils))
        {
            return;
        }

        _debugUtils = debugUtils;

        DebugUtilsMessengerCreateInfoEXT createInfo = new()
        {
            SType = StructureType.DebugUtilsMessengerCreateInfoExt,
            MessageSeverity = DebugUtilsMessageSeverityFlagsEXT.WarningBitExt
                            | DebugUtilsMessageSeverityFlagsEXT.ErrorBitExt,
            MessageType = DebugUtilsMessageTypeFlagsEXT.GeneralBitExt
                        | DebugUtilsMessageTypeFlagsEXT.ValidationBitExt
                        | DebugUtilsMessageTypeFlagsEXT.PerformanceBitExt,
            PfnUserCallback = new PfnDebugUtilsMessengerCallbackEXT(&OnDebugMessage),
        };

        debugUtils.CreateDebugUtilsMessenger(_instance, &createInfo, null, out _debugMessenger).Check();
    }

    // A static unmanaged callback (not a delegate) so it works under Native AOT without marshalling stubs.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static Bool32 OnDebugMessage(
        DebugUtilsMessageSeverityFlagsEXT severity,
        DebugUtilsMessageTypeFlagsEXT types,
        DebugUtilsMessengerCallbackDataEXT* data,
        void* userData)
    {
        string message = Marshal.PtrToStringUTF8((nint)data->PMessage) ?? string.Empty;
        if ((severity & DebugUtilsMessageSeverityFlagsEXT.ErrorBitExt) != 0)
        {
            Log.Error($"[vulkan] {message}");
        }
        else
        {
            Log.Warn($"[vulkan] {message}");
        }

        return false; // do not abort the call that triggered the message
    }

    private void PickPhysicalDevice()
    {
        uint count = 0;
        Vk.EnumeratePhysicalDevices(_instance, &count, (PhysicalDevice*)null).Check();
        if (count == 0)
        {
            throw new NotSupportedException("No Vulkan-capable GPU found.");
        }

        PhysicalDevice* devices = stackalloc PhysicalDevice[(int)count];
        Vk.EnumeratePhysicalDevices(_instance, &count, devices).Check();

        int bestScore = 0;
        for (uint i = 0; i < count; i++)
        {
            int score = RateDevice(
                devices[i], out uint graphicsFamily, out uint presentFamily, out string name, out bool rayQuery);
            if (score > bestScore)
            {
                bestScore = score;
                _physicalDevice = devices[i];
                GraphicsFamily = graphicsFamily;
                PresentFamily = presentFamily;
                DeviceName = name;
                SupportsRayQuery = rayQuery;
            }
        }

        if (bestScore == 0)
        {
            throw new NotSupportedException(
                "No GPU supports Vulkan 1.3 (dynamic rendering, synchronization2) with presentation to this window.");
        }

        Vk.GetPhysicalDeviceProperties(_physicalDevice, out PhysicalDeviceProperties chosen);
        MaxImageDimension2D = chosen.Limits.MaxImageDimension2D;
        SampleCountFlags supported = chosen.Limits.FramebufferColorSampleCounts & chosen.Limits.FramebufferDepthSampleCounts;
        foreach (SampleCountFlags samples in (ReadOnlySpan<SampleCountFlags>)
                 [SampleCountFlags.Count8Bit, SampleCountFlags.Count4Bit, SampleCountFlags.Count2Bit])
        {
            if ((supported & samples) != 0)
            {
                MaxSampleCount = samples;
                break;
            }
        }
    }

    /// <returns>0 if the device is unusable, otherwise a score where discrete GPUs win.</returns>
    private int RateDevice(
        PhysicalDevice device, out uint graphicsFamily, out uint presentFamily, out string name, out bool rayQuery)
    {
        graphicsFamily = uint.MaxValue;
        presentFamily = uint.MaxValue;
        rayQuery = false;

        Vk.GetPhysicalDeviceProperties(device, out PhysicalDeviceProperties properties);
        name = Marshal.PtrToStringUTF8((nint)properties.DeviceName) ?? "unknown";

        if (properties.ApiVersion < (uint)Vk.Version13 || !SupportsExtension(device, KhrSwapchain.ExtensionName))
        {
            return 0;
        }

        PhysicalDeviceVulkan13Features features13 = new() { SType = StructureType.PhysicalDeviceVulkan13Features };
        PhysicalDeviceFeatures2 features = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &features13 };
        Vk.GetPhysicalDeviceFeatures2(device, &features);
        if (!features13.DynamicRendering || !features13.Synchronization2)
        {
            return 0;
        }

        uint familyCount = 0;
        Vk.GetPhysicalDeviceQueueFamilyProperties(device, &familyCount, (QueueFamilyProperties*)null);
        QueueFamilyProperties* families = stackalloc QueueFamilyProperties[(int)familyCount];
        Vk.GetPhysicalDeviceQueueFamilyProperties(device, &familyCount, families);

        const QueueFlags required = QueueFlags.GraphicsBit | QueueFlags.ComputeBit;
        for (uint i = 0; i < familyCount; i++)
        {
            bool graphics = (families[i].QueueFlags & required) == required;
            KhrSurface.GetPhysicalDeviceSurfaceSupport(device, i, _surface, out Bool32 canPresent).Check();

            if (graphics && canPresent)
            {
                // One family for both is simplest (no cross-queue image sharing).
                graphicsFamily = i;
                presentFamily = i;
                break;
            }

            if (graphics && graphicsFamily == uint.MaxValue) graphicsFamily = i;
            if (canPresent && presentFamily == uint.MaxValue) presentFamily = i;
        }

        if (graphicsFamily == uint.MaxValue || presentFamily == uint.MaxValue)
        {
            return 0;
        }

        rayQuery = _allowRayQuery && CanTraceRays(device);

        return properties.DeviceType switch
        {
            PhysicalDeviceType.DiscreteGpu => 1000,
            PhysicalDeviceType.IntegratedGpu => 100,
            _ => 10,
        };
    }

    /// <summary>Whether the device offers ray queries, with every extension and feature they depend on.</summary>
    private bool CanTraceRays(PhysicalDevice device)
    {
        foreach (string extension in RayQueryExtensions)
        {
            if (!SupportsExtension(device, extension))
            {
                return false;
            }
        }

        PhysicalDeviceRayQueryFeaturesKHR rayQuery = new() { SType = StructureType.PhysicalDeviceRayQueryFeaturesKhr };
        PhysicalDeviceAccelerationStructureFeaturesKHR acceleration = new()
        {
            SType = StructureType.PhysicalDeviceAccelerationStructureFeaturesKhr,
            PNext = &rayQuery,
        };
        PhysicalDeviceVulkan12Features features12 = new()
        {
            SType = StructureType.PhysicalDeviceVulkan12Features,
            PNext = &acceleration,
        };
        PhysicalDeviceFeatures2 features = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &features12 };
        Vk.GetPhysicalDeviceFeatures2(device, &features);

        return rayQuery.RayQuery && acceleration.AccelerationStructure && features12.BufferDeviceAddress;
    }

    private void LoadAccelerationStructureApi()
    {
        if (!Vk.TryGetDeviceExtension(_instance, _device, out KhrAccelerationStructure api))
        {
            SupportsRayQuery = false;
            return;
        }

        AccelerationStructures = api;

        PhysicalDeviceAccelerationStructurePropertiesKHR limits = new()
        {
            SType = StructureType.PhysicalDeviceAccelerationStructurePropertiesKhr,
        };
        PhysicalDeviceProperties2 properties = new() { SType = StructureType.PhysicalDeviceProperties2, PNext = &limits };
        Vk.GetPhysicalDeviceProperties2(_physicalDevice, &properties);
        AccelerationScratchAlignment = limits.MinAccelerationStructureScratchOffsetAlignment;
    }

    private bool SupportsExtension(PhysicalDevice device, string extensionName)
    {
        uint count = 0;
        Vk.EnumerateDeviceExtensionProperties(device, (byte*)null, &count, (ExtensionProperties*)null).Check();
        var available = new ExtensionProperties[count];
        fixed (ExtensionProperties* p = available)
        {
            Vk.EnumerateDeviceExtensionProperties(device, (byte*)null, &count, p).Check();
            for (uint i = 0; i < count; i++)
            {
                if (Marshal.PtrToStringUTF8((nint)p[i].ExtensionName) == extensionName)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void CreateDevice()
    {
        float priority = 1f;
        uint* families = stackalloc uint[] { GraphicsFamily, PresentFamily };
        uint queueCount = GraphicsFamily == PresentFamily ? 1u : 2u;

        DeviceQueueCreateInfo* queues = stackalloc DeviceQueueCreateInfo[(int)queueCount];
        for (uint i = 0; i < queueCount; i++)
        {
            queues[i] = new DeviceQueueCreateInfo
            {
                SType = StructureType.DeviceQueueCreateInfo,
                QueueFamilyIndex = families[i],
                QueueCount = 1,
                PQueuePriorities = &priority,
            };
        }

        // Optional ray-query features, chained in only when the device has them.
        PhysicalDeviceRayQueryFeaturesKHR rayQuery = new()
        {
            SType = StructureType.PhysicalDeviceRayQueryFeaturesKhr,
            RayQuery = true,
        };
        PhysicalDeviceAccelerationStructureFeaturesKHR acceleration = new()
        {
            SType = StructureType.PhysicalDeviceAccelerationStructureFeaturesKhr,
            PNext = &rayQuery,
            AccelerationStructure = true,
        };
        // Buffer addresses where the GPU has them: ray queries need them, and so does a vendor's upscaler (DLSS).
        PhysicalDeviceVulkan12Features offered12 = new() { SType = StructureType.PhysicalDeviceVulkan12Features };
        PhysicalDeviceFeatures2 offered = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &offered12 };
        Vk.GetPhysicalDeviceFeatures2(_physicalDevice, &offered);
        SupportsBufferDeviceAddress = offered12.BufferDeviceAddress;

        PhysicalDeviceVulkan12Features features12 = new()
        {
            SType = StructureType.PhysicalDeviceVulkan12Features,
            PNext = SupportsRayQuery ? &acceleration : null,
            BufferDeviceAddress = SupportsBufferDeviceAddress,
        };

        PhysicalDeviceVulkan13Features features13 = new()
        {
            SType = StructureType.PhysicalDeviceVulkan13Features,
            PNext = &features12,
            DynamicRendering = true,
            Synchronization2 = true,
            ShaderDemoteToHelperInvocation = true,   // 'discard' in a fragment shader; every Vulkan 1.3 device has it
        };
        PhysicalDeviceFeatures2 features = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &features13 };

        // Textures seen at a slant - the ground far off - are filtered along the slant where the GPU can.
        Vk.GetPhysicalDeviceFeatures(_physicalDevice, out PhysicalDeviceFeatures available);
        features.Features.SamplerAnisotropy = available.SamplerAnisotropy;
        SupportsAnisotropy = available.SamplerAnisotropy;
        features.Features.TextureCompressionBC = available.TextureCompressionBC;
        SupportsBlockCompression = available.TextureCompressionBC;

        var extensions = new List<string> { KhrSwapchain.ExtensionName };
        if (SupportsRayQuery)
        {
            extensions.AddRange(RayQueryExtensions);
        }

        foreach (string wanted in _wantedDeviceExtensions)
        {
            if (!extensions.Contains(wanted) && SupportsExtension(_physicalDevice, wanted))
            {
                extensions.Add(wanted);
            }
        }

        _enabledExtensions.UnionWith(extensions);
        byte** extensionNames = (byte**)SilkMarshal.StringArrayToPtr(extensions.ToArray());
        try
        {
            DeviceCreateInfo createInfo = new()
            {
                SType = StructureType.DeviceCreateInfo,
                PNext = &features,
                QueueCreateInfoCount = queueCount,
                PQueueCreateInfos = queues,
                EnabledExtensionCount = (uint)extensions.Count,
                PpEnabledExtensionNames = extensionNames,
            };
            Vk.CreateDevice(_physicalDevice, &createInfo, null, out _device).Check();
        }
        finally
        {
            SilkMarshal.Free((nint)extensionNames);
        }

        Vk.GetDeviceQueue(_device, GraphicsFamily, 0, out _graphicsQueue);
        Vk.GetDeviceQueue(_device, PresentFamily, 0, out _presentQueue);
    }

    private void CreateDescriptorPool()
    {
        DescriptorPoolSize* sizes = stackalloc DescriptorPoolSize[]
        {
            new DescriptorPoolSize { Type = DescriptorType.UniformBuffer, DescriptorCount = MaxDescriptorSets },
            new DescriptorPoolSize { Type = DescriptorType.CombinedImageSampler, DescriptorCount = MaxDescriptorSets * 4 },
            new DescriptorPoolSize { Type = DescriptorType.StorageImage, DescriptorCount = MaxDescriptorSets },
            new DescriptorPoolSize { Type = DescriptorType.StorageBuffer, DescriptorCount = MaxDescriptorSets },

            // Last, so that it can be left out on devices without ray queries.
            new DescriptorPoolSize { Type = DescriptorType.AccelerationStructureKhr, DescriptorCount = MaxDescriptorSets },
        };

        DescriptorPoolCreateInfo poolInfo = new()
        {
            SType = StructureType.DescriptorPoolCreateInfo,
            Flags = DescriptorPoolCreateFlags.FreeDescriptorSetBit,
            MaxSets = MaxDescriptorSets,
            PoolSizeCount = SupportsRayQuery ? 5u : 4u,
            PPoolSizes = sizes,
        };
        Vk.CreateDescriptorPool(_device, &poolInfo, null, out _descriptorPool).Check();
    }

    public void Dispose()
    {
        Samplers.Dispose();
        Vk.DestroyDescriptorPool(_device, _descriptorPool, null);
        Vk.DestroyCommandPool(_device, _commandPool, null);
        AccelerationStructures?.Dispose();
        KhrSwapchain.Dispose();
        Vk.DestroyDevice(_device, null);

        if (_debugUtils is not null)
        {
            _debugUtils.DestroyDebugUtilsMessenger(_instance, _debugMessenger, null);
            _debugUtils.Dispose();
        }

        KhrSurface.DestroySurface(_instance, _surface, null);
        KhrSurface.Dispose();
        Vk.DestroyInstance(_instance, null);
        Vk.Dispose();
    }
}
