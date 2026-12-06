using SmartEngine.Graphics.Vulkan;

namespace SmartRoads.Rendering;

/// <summary>The SPIR-V built from this project's <c>Shaders</c> folder, e.g. <c>Load("road.frag.spv")</c>.</summary>
internal static class RoadShaders
{
    public static byte[] Load(string name) => ShaderLibrary.Load(typeof(RoadShaders).Assembly, name);
}
