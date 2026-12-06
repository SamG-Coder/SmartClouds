using SmartEngine.Graphics.Vulkan;

namespace SmartTrees.Rendering;

/// <summary>The SPIR-V built from this project's <c>Shaders</c> folder, e.g. <c>Load("bark.frag.spv")</c>.</summary>
internal static class TreeShaders
{
    public static byte[] Load(string name) => ShaderLibrary.Load(typeof(TreeShaders).Assembly, name);
}
