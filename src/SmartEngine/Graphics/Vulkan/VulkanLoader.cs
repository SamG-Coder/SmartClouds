namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// A library to take Vulkan from instead of the system's loader (vulkan-1.dll): one that stands in
/// for it and exports the same, such as NVIDIA Streamline's sl.interposer.dll. The window's surface
/// is then made through it too, from the window's Win32 handles.
/// </summary>
/// <param name="Library">The library's full path.</param>
/// <param name="Win32Window">The window's handle (HWND).</param>
/// <param name="Win32Instance">The module that made the window (HINSTANCE).</param>
public sealed record VulkanLoader(string Library, nint Win32Window, nint Win32Instance);
