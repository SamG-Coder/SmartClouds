using System.Reflection;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// Loads SPIR-V that the build embedded in an assembly (see build/Shaders.targets). Every project
/// with a Shaders folder carries its own; a shader is addressed by its source file name plus
/// ".spv", e.g. "clouds.frag.spv".
/// </summary>
public static class ShaderLibrary
{
    /// <summary>
    /// The vertex shader of every full-screen pass: one triangle that covers the screen, made from
    /// the vertex number alone (<c>Shaders/fullscreen.vert</c> in this project).
    /// </summary>
    public static byte[] FullscreenVertex { get; } = Load(typeof(ShaderLibrary).Assembly, "fullscreen.vert.spv");

    /// <param name="assembly">The assembly whose project the shader belongs to.</param>
    public static byte[] Load(Assembly assembly, string name)
    {
        using Stream stream = assembly.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException(
                $"Embedded shader '{name}' was not found in {assembly.GetName().Name}. Did the shader build step run?");

        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
