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
        if (!AppOptions.TryParse(args, out AppOptions options, out string? error))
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

        if (options.Map == MapKind.Biomes)
        {
            Log.Warn($"The land of seed {options.Seed} is made but not yet drawn in the game: playing on the flat map. --world-picture <png> draws it from above.");
        }

        try
        {
            using var app = new Application(options);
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
