using SmartEngine.Graphics.Vulkan;

namespace SmartBuildings.Rendering;

/// <summary>The SPIR-V built from this project's <c>Shaders</c> folder, e.g. <c>Load("wall.frag.spv")</c>.</summary>
internal static class BuildingShaders
{
    public static byte[] Load(string name) => ShaderLibrary.Load(typeof(BuildingShaders).Assembly, name);
}
