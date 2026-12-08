using System.Text.Json;
using System.Text.Json.Serialization;
using SmartEngine;

namespace SmartCore.App;

/// <summary>
/// What the player has chosen on the settings page (SettingsScreen), kept between runs in a file
/// (<see cref="SettingsStore"/>). Options given on the command line win over these for that run.
/// </summary>
internal sealed class GameSettings
{
    // ---- Graphics ----

    /// <summary>How the picture is made from the scene: an upscaler's id (SmartEngine Graphics/Upscaling).</summary>
    public string Upscaler { get; set; } = "native";

    /// <summary>Samples per pixel for anti-aliasing: 2, 4 or 8. Taken up when the game next starts.</summary>
    public int Samples { get; set; } = 8;

    /// <summary>
    /// Frames shown for each one drawn by NVIDIA's frame generation: 1 for none, 2 to 6. Turning it on
    /// from off is taken up when the game next starts (Vulkan is then taken from NVIDIA Streamline).
    /// </summary>
    public int FrameGeneration { get; set; } = 1;

    /// <summary>The far ground drawn into kept pictures, tile by tile (true), or shaded from what covers it.</summary>
    public bool FarTiles { get; set; } = true;

    /// <summary>Clouds path traced (where the GPU can) rather than drawn the fast way.</summary>
    public bool PathTracedClouds { get; set; }

    // ---- Display ----

    /// <summary>Presenting waits for the display's refresh.</summary>
    public bool VSync { get; set; } = true;

    /// <summary>The camera's view from top to bottom (degrees).</summary>
    public float FieldOfView { get; set; } = 70f;

    /// <summary>The camera's exposure, as a share of the usual one.</summary>
    public float Brightness { get; set; } = 1f;

    /// <summary>The hand's slots and the item's menus on screen.</summary>
    public bool Hud { get; set; } = true;

    // ---- Controls ----

    /// <summary>How far the view turns for the mouse's travel, as a share of the usual.</summary>
    public float MouseSensitivity { get; set; } = 1f;

    // ---- World ----

    /// <summary>How many times faster than real the sky's time runs.</summary>
    public float TimeScale { get; set; } = 10f;

    /// <summary>The wind over the lawn, as a share of what the weather brings.</summary>
    public float Wind { get; set; } = 1f;

    /// <summary>A copy, to compare with later.</summary>
    public GameSettings Copy() => (GameSettings)MemberwiseClone();

    /// <summary>True if every setting is the same as another's.</summary>
    public bool SameAs(GameSettings other) =>
        Upscaler == other.Upscaler && FrameGeneration == other.FrameGeneration && Samples == other.Samples && FarTiles == other.FarTiles && PathTracedClouds == other.PathTracedClouds
        && VSync == other.VSync && FieldOfView == other.FieldOfView && Brightness == other.Brightness && Hud == other.Hud
        && MouseSensitivity == other.MouseSensitivity && TimeScale == other.TimeScale && Wind == other.Wind;
}

/// <summary>The settings as JSON, written by code made when the game is built (no reflection: it is compiled ahead of time).</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(GameSettings))]
internal sealed partial class GameSettingsJson : JsonSerializerContext;

/// <summary>
/// Where the settings are kept between runs: settings.json in the user's application data
/// (%APPDATA%\SmartCore on Windows), or a file named on the command line (--settings). A still
/// taken from the command line (--screenshot) neither reads nor writes them unless one is named:
/// what it shows should not depend on what was last chosen on the settings page.
/// </summary>
internal static class SettingsStore
{
    /// <summary>The usual place for the settings file.</summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SmartCore", "settings.json");

    /// <summary>The settings file a run uses, from its command line: null if it uses none.</summary>
    public static string? PathFor(string[] args)
    {
        int named = Array.IndexOf(args, "--settings");
        if (named >= 0 && named + 1 < args.Length)
        {
            return string.Equals(args[named + 1], "none", StringComparison.OrdinalIgnoreCase) ? null : args[named + 1];
        }

        return args.Contains("--screenshot") || args.Contains("--world-picture") ? null : DefaultPath;
    }

    /// <summary>The settings in a file; the usual ones if there is no file, or it cannot be read.</summary>
    public static GameSettings Load(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return new GameSettings();
        }

        try
        {
            string json = File.ReadAllText(path);
            GameSettings settings = JsonSerializer.Deserialize(json, GameSettingsJson.Default.GameSettings) ?? new GameSettings();
            Log.Info($"Settings: from {path}");
            return settings;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn($"The settings could not be read from {path} ({ex.Message}); using the usual ones.");
            return new GameSettings();
        }
    }

    /// <summary>Writes the settings to their file (through a file beside it, so that a crash never leaves half a file).</summary>
    public static void Save(string path, GameSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string written = path + ".new";
            File.WriteAllText(written, JsonSerializer.Serialize(settings, GameSettingsJson.Default.GameSettings));
            File.Move(written, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"The settings could not be written to {path}: {ex.Message}");
        }
    }
}
