using System.Diagnostics;
using System.Numerics;
using SmartEngine;
using SmartCore.App;
using SmartWorld.Maps;

namespace SmartCore;

internal static class Program
{
    private static int Main(string[] args)
    {
        // The settings kept from last time, if this run keeps them; the command line's options win over them.
        string? settingsPath = SettingsStore.PathFor(args);
        GameSettings settings = SettingsStore.Load(settingsPath);
        AppOptions? start = settingsPath is null ? null : new AppOptions
        {
            Upscaler = settings.Upscaler,
            FrameGeneration = settings.FrameGeneration,
            Samples = settings.Samples,
            VSync = settings.VSync,
            FarTiles = settings.FarTiles,
            Quality = settings.PathTracedClouds ? SmartClouds.Rendering.RenderQuality.PathTraced : SmartClouds.Rendering.RenderQuality.Fast,
            FovDegrees = settings.FieldOfView,
            TimeScale = settings.TimeScale,
            Hud = settings.Hud,
        };

        if (!AppOptions.TryParse(args, out AppOptions options, out string? error, start))
        {
            if (error is not null)
            {
                Log.Error(error);
            }

            Console.WriteLine(AppOptions.Usage);
            return error is null ? 0 : 2;
        }

        if (options.WorldPicturePath is { } picture)
        {
            return DrawWorld(options, picture);
        }

        try
        {
            using var app = new Application(options, settings, settingsPath);
            app.Run();
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            return 1;
        }
    }

    /// <summary>Draws the map from above to a file: no window, no game.</summary>
    private static int DrawWorld(AppOptions options, string path)
    {
        const int Pixels = 1200;
        try
        {
            IWorldMap map = options.Map == MapKind.Biomes ? new BiomeMap(options.Seed) : new FlatMap();
            long began = Stopwatch.GetTimestamp();
            WorldPicture.Save(path, map, new Vector2(options.East ?? 0f, options.South ?? 0f), options.WorldSpan, Pixels);
            Log.Info($"{map.Name}: {options.WorldSpan / 1000f:0.###} km across at {options.WorldSpan / Pixels:0.###} m a dot, drawn in {Stopwatch.GetElapsedTime(began).TotalSeconds:0.00} s to {path}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error(ex.Message);
            return 1;
        }
    }
}
