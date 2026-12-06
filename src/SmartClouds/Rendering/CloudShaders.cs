using SmartEngine.Graphics.Vulkan;

namespace SmartClouds.Rendering;

/// <summary>The SPIR-V built from this project's <c>Shaders</c> folder, e.g. <c>Load("composite.frag.spv")</c>.</summary>
internal static class CloudShaders
{
    public static byte[] Load(string name) => ShaderLibrary.Load(typeof(CloudShaders).Assembly, name);
}
