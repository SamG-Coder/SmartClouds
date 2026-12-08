using System.Diagnostics;

namespace SmartDlss.Ngx;

/// <summary>
/// An NGX parameter block (nvsdk_ngx_params.h NVSDK_NGX_Parameter): a C++ object whose methods are
/// reached through its table of virtual functions, called here from C# by their places in it. The
/// class declares eight Set overloads, eight Get overloads and Reset; the Microsoft compiler lays
/// each run of overloads out in reverse order, so the table runs: Set(void*) 0, Set(ID3D12Resource*) 1,
/// Set(ID3D11Resource*) 2, Set(int) 3, Set(unsigned) 4, Set(double) 5, Set(float) 6, Set(unsigned long
/// long) 7, then the Gets in the same order from 8, and Reset 16 (as NVIDIA's own static library calls
/// them). A method's first argument is the object; names are UTF-8 and end in a zero byte.
/// </summary>
internal readonly unsafe struct NgxParameters(nint handle)
{
    private const int SetPointer = 0, SetInt = 3, SetUInt = 4, SetFloat = 6;
    private const int GetPointer = 8, GetInt = 11, GetUInt = 12, GetFloat = 14;

    public nint Handle => handle;

    public bool IsNull => handle == 0;

    private nint Method(int slot) => (*(nint**)handle)[slot];

    // Names are u8 literals: the compiler ends each with a zero byte beyond its length.
    private static byte* Name(ReadOnlySpan<byte> name, byte* pointer)
    {
        Debug.Assert(pointer[name.Length] == 0, "a parameter's name must end in a zero byte");
        return pointer;
    }

    public void Set(ReadOnlySpan<byte> name, uint value)
    {
        fixed (byte* n = name)
        {
            ((delegate* unmanaged<nint, byte*, uint, void>)Method(SetUInt))(handle, Name(name, n), value);
        }
    }

    public void Set(ReadOnlySpan<byte> name, int value)
    {
        fixed (byte* n = name)
        {
            ((delegate* unmanaged<nint, byte*, int, void>)Method(SetInt))(handle, Name(name, n), value);
        }
    }

    public void Set(ReadOnlySpan<byte> name, float value)
    {
        fixed (byte* n = name)
        {
            ((delegate* unmanaged<nint, byte*, float, void>)Method(SetFloat))(handle, Name(name, n), value);
        }
    }

    public void Set(ReadOnlySpan<byte> name, void* value)
    {
        fixed (byte* n = name)
        {
            ((delegate* unmanaged<nint, byte*, void*, void>)Method(SetPointer))(handle, Name(name, n), value);
        }
    }

    public bool TryGet(ReadOnlySpan<byte> name, out uint value)
    {
        uint got = 0;
        int result;
        fixed (byte* n = name)
        {
            result = ((delegate* unmanaged<nint, byte*, uint*, int>)Method(GetUInt))(handle, Name(name, n), &got);
        }

        value = got;
        return !NgxResult.Failed(result);
    }

    public bool TryGet(ReadOnlySpan<byte> name, out int value)
    {
        int got = 0;
        int result;
        fixed (byte* n = name)
        {
            result = ((delegate* unmanaged<nint, byte*, int*, int>)Method(GetInt))(handle, Name(name, n), &got);
        }

        value = got;
        return !NgxResult.Failed(result);
    }

    public bool TryGet(ReadOnlySpan<byte> name, out float value)
    {
        float got = 0f;
        int result;
        fixed (byte* n = name)
        {
            result = ((delegate* unmanaged<nint, byte*, float*, int>)Method(GetFloat))(handle, Name(name, n), &got);
        }

        value = got;
        return !NgxResult.Failed(result);
    }

    public bool TryGet(ReadOnlySpan<byte> name, out nint value)
    {
        nint got = 0;
        int result;
        fixed (byte* n = name)
        {
            result = ((delegate* unmanaged<nint, byte*, nint*, int>)Method(GetPointer))(handle, Name(name, n), &got);
        }

        value = got;
        return !NgxResult.Failed(result);
    }
}
