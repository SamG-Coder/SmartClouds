using SmartEngine.Graphics.Vulkan;

namespace SmartEarth.Rendering;

/// <summary>The SPIR-V built from this project's <c>Shaders</c> folder, e.g. <c>Load("earth.frag.spv")</c>.</summary>
internal static class EarthShaders
{
    public static byte[] Load(string name) => ShaderLibrary.Load(typeof(EarthShaders).Assembly, name);
}
