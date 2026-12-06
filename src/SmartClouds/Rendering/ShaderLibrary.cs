namespace SmartClouds.Rendering;

/// <summary>
/// Loads SPIR-V that the build embedded in the executable (see build/Shaders.targets).
/// A shader is addressed by its source file name plus ".spv", e.g. "clouds.frag.spv".
/// </summary>
internal static class ShaderLibrary
{
    public static byte[] Load(string name)
    {
        using Stream stream = typeof(ShaderLibrary).Assembly.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException($"Embedded shader '{name}' was not found. Did the shader build step run?");

        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
