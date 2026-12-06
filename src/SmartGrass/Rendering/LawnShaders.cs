using SmartEngine.Graphics.Vulkan;

namespace SmartGrass.Rendering;

/// <summary>The SPIR-V built from this project's <c>Shaders</c> folder, e.g. <c>Load("grass.frag.spv")</c>.</summary>
internal static class LawnShaders
{
    public static byte[] Load(string name) => ShaderLibrary.Load(typeof(LawnShaders).Assembly, name);
}
