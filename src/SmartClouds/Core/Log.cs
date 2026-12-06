namespace SmartClouds.Core;

/// <summary>Minimal console logger (no reflection, safe for Native AOT).</summary>
internal static class Log
{
    public static void Info(string message) => Console.WriteLine($"[info]  {message}");

    public static void Warn(string message) => Console.WriteLine($"[warn]  {message}");

    public static void Error(string message) => Console.Error.WriteLine($"[error] {message}");
}
