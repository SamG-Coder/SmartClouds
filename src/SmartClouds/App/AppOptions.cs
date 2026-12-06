using System.Globalization;
using SmartClouds.Clouds;
using SmartClouds.Rendering;

namespace SmartClouds.App;

/// <summary>Command-line configuration for one run of the application.</summary>
internal sealed record AppOptions
{
    public int Width { get; init; } = 1600;
    public int Height { get; init; } = 900;
    public bool VSync { get; init; } = true;

    /// <summary>Vulkan validation layers. On by default in Debug builds, off in Release.</summary>
#if DEBUG
    public bool Validation { get; init; } = true;
#else
    public bool Validation { get; init; }
#endif

    /// <summary>Exit after this many rendered frames. 0 = run until the window is closed.</summary>
    public int FrameLimit { get; init; }

    /// <summary>Save the last rendered frame to this PNG before exiting (implies a frame limit).</summary>
    public string? ScreenshotPath { get; init; }

    /// <summary>How the clouds are rendered, or null for the default (fast).</summary>
    public RenderQuality? Quality { get; init; }

    /// <summary>False to ignore the GPU's ray-tracing support, which leaves only the fast renderer.</summary>
    public bool RayTracing { get; init; } = true;

    /// <summary>Weather the sky starts with.</summary>
    public WeatherPreset Weather { get; init; } = WeatherPreset.Broken;

    /// <summary>Starting local solar time in hours, or null for the default.</summary>
    public float? TimeOfDay { get; init; }

    /// <summary>Simulation seconds per real second, or null for the default.</summary>
    public float? TimeScale { get; init; }

    /// <summary>Start with the simulation paused (useful for repeatable screenshots).</summary>
    public bool Paused { get; init; }

    /// <summary>Simulation seconds to skip before the first frame.</summary>
    public float AdvanceSeconds { get; init; }

    /// <summary>Starting camera heading in degrees (0 = north, 90 = east), or null for the default.</summary>
    public float? YawDegrees { get; init; }

    /// <summary>Starting camera elevation in degrees above the horizon, or null for the default.</summary>
    public float? PitchDegrees { get; init; }

    /// <summary>Vertical field of view in degrees, or null for the default.</summary>
    public float? FovDegrees { get; init; }

    /// <summary>Turns the camera steadily by this many degrees per second (0 = off). Handy for demos and for testing motion.</summary>
    public float TurnDegreesPerSecond { get; init; }

    public static string Usage => $"""
        Usage: SmartClouds [options]

        Window
          --width <px>           Window width (default 1600)
          --height <px>          Window height (default 900)
          --vsync | --no-vsync   Present mode (default: vsync)
          --validation | --no-validation
                                 Vulkan validation layers (default: on in Debug builds)

        Rendering
          --quality <fast|path>  fast = one ray-march per pixel (default); path = path-traced
                                 scattering with hardware ray tracing, slower, a reference
          --no-raytracing        Do not use hardware ray tracing even if the GPU has it

        Sky
          --weather <name>       {string.Join(", ", WeatherPreset.All.Select(p => p.Name))} (default Broken)
          --time <hours>         Local solar time, 0-24 (default 13.2)
          --timescale <x>        Simulation speed relative to real time (default 10)
          --paused               Start with the simulation paused
          --advance <seconds>    Skip this much simulation time before the first frame

        Camera
          --yaw <degrees>        Heading: 0 = north, 90 = east
          --pitch <degrees>      Elevation above the horizon
          --fov <degrees>        Vertical field of view
          --turn <deg/s>         Turn the camera steadily (pan across the sky)

        Capture
          --frames <n>           Exit after n rendered frames
          --screenshot <png>     Save the last frame to a PNG, then exit (default 30 frames)

          -h, --help             Show this help
        """;

    private const int DefaultScreenshotFrames = 30;

    /// <returns>False if the app should not start; <paramref name="error"/> is null when help was requested.</returns>
    public static bool TryParse(string[] args, out AppOptions options, out string? error)
    {
        options = new AppOptions();
        error = null;

        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--width":
                        options = options with { Width = ParseInt(args, ref i) };
                        break;
                    case "--height":
                        options = options with { Height = ParseInt(args, ref i) };
                        break;
                    case "--vsync":
                        options = options with { VSync = true };
                        break;
                    case "--no-vsync":
                        options = options with { VSync = false };
                        break;
                    case "--validation":
                        options = options with { Validation = true };
                        break;
                    case "--no-validation":
                        options = options with { Validation = false };
                        break;
                    case "--quality":
                        options = options with { Quality = ParseQuality(args, ref i) };
                        break;
                    case "--no-raytracing":
                        options = options with { RayTracing = false };
                        break;
                    case "--weather":
                        options = options with { Weather = ParseWeather(args, ref i) };
                        break;
                    case "--time":
                        options = options with { TimeOfDay = ParseFloat(args, ref i) };
                        break;
                    case "--timescale":
                        options = options with { TimeScale = ParseFloat(args, ref i) };
                        break;
                    case "--paused":
                        options = options with { Paused = true };
                        break;
                    case "--advance":
                        options = options with { AdvanceSeconds = ParseFloat(args, ref i) };
                        break;
                    case "--yaw":
                        options = options with { YawDegrees = ParseFloat(args, ref i) };
                        break;
                    case "--pitch":
                        options = options with { PitchDegrees = ParseFloat(args, ref i) };
                        break;
                    case "--fov":
                        options = options with { FovDegrees = ParseFloat(args, ref i) };
                        break;
                    case "--turn":
                        options = options with { TurnDegreesPerSecond = ParseFloat(args, ref i) };
                        break;
                    case "--frames":
                        options = options with { FrameLimit = ParseInt(args, ref i) };
                        break;
                    case "--screenshot":
                        options = options with { ScreenshotPath = Value(args, ref i) };
                        break;
                    case "-h" or "--help":
                        return false;
                    default:
                        error = $"Unknown argument '{args[i]}'.";
                        return false;
                }
            }
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }

        if (options.Width <= 0 || options.Height <= 0 || options.FrameLimit < 0 || options.AdvanceSeconds < 0)
        {
            error = "--width and --height must be positive; --frames and --advance must not be negative.";
            return false;
        }

        if (options.ScreenshotPath is not null && options.FrameLimit == 0)
        {
            options = options with { FrameLimit = DefaultScreenshotFrames };
        }

        return true;
    }

    private static string Value(string[] args, ref int index)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Missing value for '{args[index]}'.");
        }

        return args[++index];
    }

    private static int ParseInt(string[] args, ref int index)
    {
        string option = args[index];
        string value = Value(args, ref index);
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
        {
            throw new FormatException($"'{value}' is not a valid whole number for '{option}'.");
        }

        return result;
    }

    private static float ParseFloat(string[] args, ref int index)
    {
        string option = args[index];
        string value = Value(args, ref index);
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float result) || !float.IsFinite(result))
        {
            throw new FormatException($"'{value}' is not a valid number for '{option}'.");
        }

        return result;
    }

    private static RenderQuality ParseQuality(string[] args, ref int index)
    {
        string value = Value(args, ref index);
        return value.ToLowerInvariant() switch
        {
            "fast" => RenderQuality.Fast,
            "path" => RenderQuality.PathTraced,
            _ => throw new ArgumentException($"Unknown quality '{value}'. Choose 'fast' or 'path'."),
        };
    }

    private static WeatherPreset ParseWeather(string[] args, ref int index)
    {
        string value = Value(args, ref index);
        return WeatherPreset.Find(value)
            ?? throw new ArgumentException(
                $"Unknown weather '{value}'. Choose one of: {string.Join(", ", WeatherPreset.All.Select(p => p.Name))}.");
    }
}
