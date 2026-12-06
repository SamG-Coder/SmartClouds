using System.Runtime.CompilerServices;
using Silk.NET.Vulkan;

namespace SmartClouds.Graphics.Vulkan;

internal sealed class VulkanException : Exception
{
    public Result Result { get; }

    public VulkanException(Result result, string? call)
        : base($"Vulkan call failed with {result}: {call}")
    {
        Result = result;
    }
}

internal static class ResultExtensions
{
    /// <summary>Throws unless the call returned <see cref="Result.Success"/>. The exception names the failing call.</summary>
    public static void Check(this Result result, [CallerArgumentExpression(nameof(result))] string? call = null)
    {
        if (result != Result.Success)
        {
            throw new VulkanException(result, call);
        }
    }
}
