using System.Runtime.InteropServices;

namespace SmartClouds.Graphics.Vulkan;

/// <summary>
/// One placed copy of a bottom-level acceleration structure, in the exact 64-byte layout Vulkan
/// reads from an instance buffer (<c>VkAccelerationStructureInstanceKHR</c>).
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 64)]
internal unsafe struct AccelerationStructureInstance
{
    private const uint VisibleToAllRays = 0xFFu << 24;

    /// <summary>3x4 transform, row by row.</summary>
    private fixed float _transform[12];

    /// <summary>Low 24 bits: custom index. High 8 bits: visibility mask.</summary>
    private uint _customIndexAndMask;

    /// <summary>Low 24 bits: shader binding table offset (unused with ray queries). High 8 bits: instance flags.</summary>
    private uint _offsetAndFlags;

    /// <summary>GPU address of the bottom-level structure.</summary>
    private ulong _structureAddress;

    /// <summary>An instance of the structure at <paramref name="structureAddress"/>, moved by (x, y, z).</summary>
    public static AccelerationStructureInstance Translated(ulong structureAddress, float x, float y, float z)
    {
        AccelerationStructureInstance instance = default;
        instance._transform[0] = 1f;
        instance._transform[3] = x;
        instance._transform[5] = 1f;
        instance._transform[7] = y;
        instance._transform[10] = 1f;
        instance._transform[11] = z;
        instance._customIndexAndMask = VisibleToAllRays;
        instance._structureAddress = structureAddress;
        return instance;
    }
}
