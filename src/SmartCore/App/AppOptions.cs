using SmartClouds.Clouds;
using SmartClouds.Rendering;
using SmartEngine;
using SmartGrass.Lawn;
using SmartRoads.Road;

namespace SmartCore.App;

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

    /// <summary>Samples per pixel for anti-aliasing: 2, 4 or 8.</summary>
    public int Samples { get; init; } = 8;

    /// <summary>
    /// How the picture is made from the scene (SmartEngine Graphics/Upscaling): "native", "scale-85" to
    /// "scale-50" (drawn smaller and enlarged), "supersample-2x" or "-3x" (drawn larger and averaged
    /// down, like a camera). Null for the saved setting, or native.
    /// </summary>
    public string? Upscaler { get; init; }

    /// <summary>
    /// Frames shown for each one drawn, by NVIDIA's frame generation (SmartDlss, through Streamline):
    /// 1 for none, 2 to 6. More than 1 starts Streamline with the game, which Vulkan is then taken from.
    /// </summary>
    public int FrameGeneration { get; init; } = 1;

    /// <summary>Start with the settings page up, at a section (Graphics, Display, Controls, World): for stills of it.</summary>
    public string? ShowSettings { get; init; }

    /// <summary>Exit after this many rendered frames. 0 = run until the window is closed.</summary>
    public int FrameLimit { get; init; }

    /// <summary>Save the last rendered frame to this PNG before exiting (implies a frame limit).</summary>
    public string? ScreenshotPath { get; init; }

    /// <summary>How the clouds are rendered, or null for the default (fast).</summary>
    public RenderQuality? Quality { get; init; }

    /// <summary>False to ignore the GPU's ray-tracing support, which leaves only the fast cloud renderer.</summary>
    public bool RayTracing { get; init; } = true;

    /// <summary>False to show the sky alone, with no lawn under it.</summary>
    public bool Lawn { get; init; } = true;

    /// <summary>False to leave the street out: lawn everywhere.</summary>
    public bool Road { get; init; } = true;

    /// <summary>What is built around the street, or null for nothing.</summary>
    public Neighbourhood? Buildings { get; init; } = Neighbourhood.Street;

    /// <summary>True to start with the hammer in hand: in build mode.</summary>
    public bool Build => Item == 1;

    /// <summary>Which of the hand's slots to start with in hand, from 1 (1 is the hammer, 2 the brush), or null for an empty hand.</summary>
    public int? Item { get; init; }

    /// <summary>
    /// Whether the hand's slots and whatever the item in hand shows are drawn, or null for the
    /// usual: yes, except in a still (<see cref="ScreenshotPath"/>) that starts with nothing in hand.
    /// </summary>
    public bool? Hud { get; init; }

    /// <summary>What is asked of the item in hand, frame by frame, in place of the mouse and keys (see <see cref="HandScript"/>), or null.</summary>
    public HandScript? HandScript { get; init; }

    /// <summary>A file to keep what is built by hand in: read when the application starts, written whenever something is built. Null to keep nothing.</summary>
    public string? PlanPath { get; init; }

    /// <summary>
    /// The ground as it has been worked, to start from: "sample" for a garden with a hole, heaps and a raked bed in it,
    /// or the path of a file it was written to. Null to start from the file kept beside the plan's, if there is one.
    /// </summary>
    public string? EarthPath { get; init; }

    /// <summary>The map: level ground for ever, or an endless land made from <see cref="Seed"/>.</summary>
    public MapKind Map { get; init; } = MapKind.Flat;

    /// <summary>The number a land is made from: the same number, the same land.</summary>
    public int Seed { get; init; } = 1;

    /// <summary>A file to draw the map to, from above, in place of starting the game; or null.</summary>
    public string? WorldPicturePath { get; init; }

    /// <summary>The side of the square of the map that is drawn (m).</summary>
    public float WorldSpan { get; init; } = 24000f;

    /// <summary>Draw the lawn in full detail far out, with no stand-ins: a reference for stills (slow).</summary>
    public float FullDetail { get; init; }

    /// <summary>Time each part of every frame on the GPU, and log the averages.</summary>
    public bool Profile { get; init; }

    /// <summary>Draw the far ground into kept pictures of it, tile by tile, with the lawn's own passes (on), or shade it from what covers it (off).</summary>
    public bool FarTiles { get; init; } = true;

    /// <summary>State the road starts in.</summary>
    public RoadPreset RoadState { get; init; } = RoadPreset.Worn;

    /// <summary>Weather the sky starts with.</summary>
    public WeatherPreset Weather { get; init; } = WeatherPreset.Scattered;

    /// <summary>State the lawn starts in.</summary>
    public LawnPreset LawnState { get; init; } = LawnPreset.Parched;

    /// <summary>Starting local solar time in hours, or null for the default.</summary>
    public float? TimeOfDay { get; init; }

    /// <summary>Wind speed over the lawn in metres per second, or null to take it from the weather.</summary>
    public float? WindSpeed { get; init; }

    /// <summary>Simulation seconds per real second for the sky, or null for the default.</summary>
    public float? TimeScale { get; init; }

    /// <summary>Start with the simulation paused (useful for repeatable screenshots).</summary>
    public bool Paused { get; init; }

    /// <summary>Simulation seconds to skip before the first frame.</summary>
    public float AdvanceSeconds { get; init; }

    /// <summary>True to start in flight instead of on foot.</summary>
    public bool Fly { get; init; }

    /// <summary>Height of the camera above the ground in metres, or null for the default. Giving one starts the camera in flight, so that it stays there.</summary>
    public float? EyeHeight { get; init; }

    /// <summary>Where on the lawn the camera stands: metres east, or null for the default.</summary>
    public float? East { get; init; }

    /// <summary>Where on the lawn the camera stands: metres south, or null for the default.</summary>
    public float? South { get; init; }

    /// <summary>Starting camera heading in degrees (0 = north, 90 = east), or null for the default.</summary>
    public float? YawDegrees { get; init; }

    /// <summary>Starting camera elevation in degrees (negative looks down), or null for the default.</summary>
    public float? PitchDegrees { get; init; }

    /// <summary>Vertical field of view in degrees, or null for the default.</summary>
    public float? FovDegrees { get; init; }

    /// <summary>Multiplier on the scene's brightness before tone mapping, or null for the default.</summary>
    public float? Exposure { get; init; }

    /// <summary>Turns the camera steadily by this many degrees per second (0 = off).</summary>
    public float TurnDegreesPerSecond { get; init; }

    public static string Usage => $"""
        Usage: SmartCore [options]

        Window
          --width <px>           Window width (default 1600)
          --height <px>          Window height (default 900)
          --vsync | --no-vsync   Present mode (default: vsync)
          --validation | --no-validation
                                 Vulkan validation layers (default: on in Debug builds)
          --samples <2|4|8>      Samples per pixel for anti-aliasing (default 8)
          --upscaler <id>        How the picture is made from the scene: native, scale-85, scale-75, scale-67, scale-50
                                 (drawn smaller and enlarged), supersample-2x, supersample-3x (drawn larger and averaged
                                 down, like a camera: smooth grass, slow); with an NVIDIA RTX GPU, in the published game:
                                 dlss-dlaa, dlss-quality, dlss-balanced, dlss-performance, dlss-ultra-performance
                                 (the DLSS runtime nvngx_dlss.dll beside the game, or its folder in SMARTCORE_DLSS)
          --render-scale <1-3>   The same as --upscaler supersample-<n>x (1 = native)
          --frame-generation <1-6>  Frames shown for each one drawn by NVIDIA's frame generation (1 = off), with an
                                 RTX 40 or 50 GPU: NVIDIA Streamline's libraries beside the game, or their folder in
                                 SMARTCORE_STREAMLINE (sl.interposer, sl.common, sl.dlss_g, sl.reflex, sl.pcl, nvngx_dlssg)
          --show-settings <section>  Start with the settings page up at a section: graphics, display, controls, world
          --settings <file|none> Where the settings page's choices are kept (default %APPDATA%\SmartCore\settings.json;
                                 a run with --screenshot uses none unless one is named). Options here win over them

        Sky
          --weather <name>       {string.Join(", ", WeatherPreset.All.Select(p => p.Name))} (default Scattered)
          --quality <fast|path>  How the clouds are drawn: fast = one ray-march per pixel (default);
                                 path = path-traced scattering with hardware ray tracing, a slower reference
          --no-raytracing        Do not use hardware ray tracing even if the GPU has it
          --time <hours>         Local solar time, 0-24 (default 13.2)
          --timescale <x>        Speed of the sky relative to real time (default 10)

        Lawn
          --lawn <name>          {string.Join(", ", LawnPreset.All.Select(p => p.Name))} (default Parched)
          --wind <m/s>           Wind over the lawn (default: a quarter of the wind that moves the clouds)
          --no-lawn              Show the sky alone

        Road
          --road <name>          {string.Join(", ", RoadPreset.All.Select(p => p.Name))} (default Worn)
          --no-road              Leave the street out

        Buildings
          --buildings <name>     {string.Join(", ", Neighbourhood.All.Select(n => n.Name))} (default Street)
          --no-buildings         Leave the buildings out
          --build                Start with the hammer in hand: build mode (B, or 1, takes it up and puts it away)
          --item <1-8>           Start with that slot of the hand in hand: 1 is the hammer, 2 the brush, 3 the spade, 4 the rake,
                                 5 the flooring tool
          --hud | --no-hud       Draw the hand's slots and what the item in hand shows, or not
                                 (default: drawn, except in a --screenshot that starts with nothing in hand)
          --hand <steps>         Work the item in hand without the mouse, a step a frame, for stills of it:
                                 menu, menu-up, use, alt, turn, look:x:y, door, slot:n, view:yaw:pitch, wait; commas between steps, + within one, step*n for n frames
          --plan <file>          Keep what is built by hand in this file: read at the start, written at every change
                                 (the ground as it has been dug, and what is carried, are kept beside it)
          --earth <file|sample>  Start from ground written to a file, or from a sample garden: a hole, heaps, a raked bed

        World
          --map <flat|biomes>    The map: level ground for ever (default), or an endless land of seas, rivers,
                                 mountains and kinds of country made from a seed, each with its own grass and ground.
                                 On the land there is no street or house, and the tools are not handed out yet
          --seed <n>             The number a land is made from: the same number, the same land (default 1)
          --world-picture <png>  Draw the map from above to a PNG and exit, without opening a window: the square
                                 round where the camera would stand (--east, --south)
          --world-span <m>       The side of that square (default 24000)

        Time
          --paused               Start with everything paused
          --advance <seconds>    Skip this much of the sky's time before the first frame

        Camera
          --fly                  Start in flight instead of on foot (F switches)
          --eye-height <m>       Height above the ground (default 1.6); giving one starts in flight, at that height
          --east <m>             Where the camera stands, metres east of the origin
          --south <m>            Where the camera stands, metres south of the origin
          --yaw <degrees>        Heading: 0 = north, 90 = east
          --pitch <degrees>      Elevation: positive looks up, -90 is straight down (default -12)
          --fov <degrees>        Vertical field of view (default 70)
          --exposure <x>         Brightness multiplier (default 0.3)
          --turn <deg/s>         Turn the camera steadily

        Capture
          --frames <n>           Exit after n rendered frames
          --screenshot <png>     Save the last frame to a PNG, then exit (default 20 frames, 30 path traced)
          --full-detail [m]      Draw every blade, strand, leaf and stone at full density out to so far (default 300 m), with no stand-in
                                 colours: a reference to measure the far ground against. Slow - for stills with a narrow view
          --profile              Time each part of every frame on the GPU and log the averages (every 300 frames, and at the end)
          --no-far-tiles         Shade the far ground from what covers it instead of drawing it into kept pictures, tile by tile

          -h, --help             Show this help
        """;

    private static MapKind ParseMap(string[] args, ref int index)
    {
        string name = CommandLine.Value(args, ref index);
        return name.ToLowerInvariant() switch
        {
            "flat" or "plane" => MapKind.Flat,
            "biomes" or "biome" or "seed" => MapKind.Biomes,
            _ => throw new ArgumentException($"Unknown map '{name}': flat or biomes."),
        };
    }

    private const int DefaultScreenshotFrames = 20;   // (enough for the ground swatches, made one a frame, to be ready)
    private const int DefaultPathTracedScreenshotFrames = 30;

    /// <returns>False if the app should not start; <paramref name="error"/> is null when help was requested.</returns>
    /// <param name="start">What the options are before the command line's: the settings kept from last time, or null for the usual ones.</param>
    public static bool TryParse(string[] args, out AppOptions options, out string? error, AppOptions? start = null)
    {
        options = start ?? new AppOptions();
        error = null;

        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--width":
                        options = options with { Width = CommandLine.Int(args, ref i) };
                        break;
                    case "--height":
                        options = options with { Height = CommandLine.Int(args, ref i) };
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
                    case "--samples":
                        options = options with { Samples = CommandLine.Int(args, ref i) };
                        break;
                    case "--render-scale":
                        int scale = Math.Clamp(CommandLine.Int(args, ref i), 1, 3);
                        options = options with { Upscaler = scale == 1 ? "native" : $"supersample-{scale}x" };
                        break;
                    case "--upscaler":
                        options = options with { Upscaler = CommandLine.Value(args, ref i) };
                        break;
                    case "--frame-generation":
                        options = options with { FrameGeneration = Math.Clamp(CommandLine.Int(args, ref i), 1, 6) };
                        break;
                    case "--show-settings":
                        options = options with { ShowSettings = CommandLine.Value(args, ref i) };
                        break;
                    case "--settings":
                        CommandLine.Value(args, ref i);   // (read before the options: SettingsStore.PathFor)
                        break;
                    case "--weather":
                        options = options with { Weather = ParseWeather(args, ref i) };
                        break;
                    case "--quality":
                        options = options with { Quality = ParseQuality(args, ref i) };
                        break;
                    case "--no-raytracing":
                        options = options with { RayTracing = false };
                        break;
                    case "--time":
                        options = options with { TimeOfDay = CommandLine.Float(args, ref i) };
                        break;
                    case "--timescale":
                        options = options with { TimeScale = CommandLine.Float(args, ref i) };
                        break;
                    case "--lawn":
                        options = options with { LawnState = ParseLawn(args, ref i) };
                        break;
                    case "--wind":
                        options = options with { WindSpeed = CommandLine.Float(args, ref i) };
                        break;
                    case "--road":
                        options = options with { RoadState = ParseRoad(args, ref i) };
                        break;
                    case "--no-road":
                        options = options with { Road = false };
                        break;
                    case "--buildings":
                        options = options with { Buildings = ParseBuildings(args, ref i) };
                        break;
                    case "--build":
                        options = options with { Item = 1 };
                        break;
                    case "--item":
                        options = options with { Item = Math.Clamp(CommandLine.Int(args, ref i), 1, 8) };
                        break;
                    case "--hud":
                        options = options with { Hud = true };
                        break;
                    case "--no-hud":
                        options = options with { Hud = false };
                        break;
                    case "--hand":
                        options = options with { HandScript = HandScript.Parse(CommandLine.Value(args, ref i)) };
                        break;
                    case "--plan":
                        options = options with { PlanPath = CommandLine.Value(args, ref i) };
                        break;
                    case "--earth":
                        options = options with { EarthPath = CommandLine.Value(args, ref i) };
                        break;
                    case "--no-buildings":
                        options = options with { Buildings = null };
                        break;
                    case "--no-lawn":
                        options = options with { Lawn = false };
                        break;
                    case "--paused":
                        options = options with { Paused = true };
                        break;
                    case "--advance":
                        options = options with { AdvanceSeconds = CommandLine.Float(args, ref i) };
                        break;
                    case "--fly":
                        options = options with { Fly = true };
                        break;
                    case "--eye-height":
                        options = options with { EyeHeight = CommandLine.Float(args, ref i) };
                        break;
                    case "--east":
                        options = options with { East = CommandLine.Float(args, ref i) };
                        break;
                    case "--south":
                        options = options with { South = CommandLine.Float(args, ref i) };
                        break;
                    case "--yaw":
                        options = options with { YawDegrees = CommandLine.Float(args, ref i) };
                        break;
                    case "--pitch":
                        options = options with { PitchDegrees = CommandLine.Float(args, ref i) };
                        break;
                    case "--fov":
                        options = options with { FovDegrees = CommandLine.Float(args, ref i) };
                        break;
                    case "--exposure":
                        options = options with { Exposure = CommandLine.Float(args, ref i) };
                        break;
                    case "--turn":
                        options = options with { TurnDegreesPerSecond = CommandLine.Float(args, ref i) };
                        break;
                    case "--map":
                        options = options with { Map = ParseMap(args, ref i) };
                        break;
                    case "--seed":
                        options = options with { Seed = CommandLine.Int(args, ref i) };
                        break;
                    case "--world-picture":
                        options = options with { WorldPicturePath = CommandLine.Value(args, ref i) };
                        break;
                    case "--world-span":
                        options = options with { WorldSpan = CommandLine.Float(args, ref i) };
                        break;
                    case "--full-detail":
                        // An optional reach in metres may follow.
                        float reach = 300f;
                        if (i + 1 < args.Length && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float given))
                        {
                            reach = given;
                            i++;
                        }

                        options = options with { FullDetail = reach };
                        break;
                    case "--profile":
                        options = options with { Profile = true };
                        break;
                    case "--no-far-tiles":
                        options = options with { FarTiles = false };
                        break;
                    case "--frames":
                        options = options with { FrameLimit = CommandLine.Int(args, ref i) };
                        break;
                    case "--screenshot":
                        options = options with { ScreenshotPath = CommandLine.Value(args, ref i) };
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

        if (options.WorldSpan is not (>= 1f and <= 1e6f))
        {
            error = "--world-span must be between 1 and 1000000 metres.";
            return false;
        }

        if (options.Samples is not (2 or 4 or 8))
        {
            error = "--samples must be 2, 4 or 8.";
            return false;
        }

        if (options.EyeHeight is <= 0f)
        {
            error = "--eye-height must be above the ground.";
            return false;
        }

        if (options.ScreenshotPath is not null && options.FrameLimit == 0)
        {
            bool pathTraced = options.Quality == RenderQuality.PathTraced;
            options = options with { FrameLimit = pathTraced ? DefaultPathTracedScreenshotFrames : DefaultScreenshotFrames };
        }

        return true;
    }

    private static RenderQuality ParseQuality(string[] args, ref int index)
    {
        string value = CommandLine.Value(args, ref index);
        return value.ToLowerInvariant() switch
        {
            "fast" => RenderQuality.Fast,
            "path" => RenderQuality.PathTraced,
            _ => throw new ArgumentException($"Unknown quality '{value}'. Choose 'fast' or 'path'."),
        };
    }

    private static WeatherPreset ParseWeather(string[] args, ref int index)
    {
        string value = CommandLine.Value(args, ref index);
        return WeatherPreset.Find(value)
            ?? throw new ArgumentException(
                $"Unknown weather '{value}'. Choose one of: {string.Join(", ", WeatherPreset.All.Select(p => p.Name))}.");
    }

    private static Neighbourhood ParseBuildings(string[] args, ref int index)
    {
        string value = CommandLine.Value(args, ref index);
        return Neighbourhood.Find(value)
            ?? throw new ArgumentException(
                $"Unknown buildings '{value}'. Choose one of: {string.Join(", ", Neighbourhood.All.Select(n => n.Name))}.");
    }

    private static RoadPreset ParseRoad(string[] args, ref int index)
    {
        string value = CommandLine.Value(args, ref index);
        return RoadPreset.Find(value)
            ?? throw new ArgumentException(
                $"Unknown road '{value}'. Choose one of: {string.Join(", ", RoadPreset.All.Select(p => p.Name))}.");
    }

    private static LawnPreset ParseLawn(string[] args, ref int index)
    {
        string value = CommandLine.Value(args, ref index);
        return LawnPreset.Find(value)
            ?? throw new ArgumentException(
                $"Unknown lawn '{value}'. Choose one of: {string.Join(", ", LawnPreset.All.Select(p => p.Name))}.");
    }
}

/// <summary>The maps a game can be played on.</summary>
public enum MapKind
{
    /// <summary>Level ground for ever.</summary>
    Flat,

    /// <summary>An endless land made from a seed: seas, rivers, mountains, kinds of country.</summary>
    Biomes,
}
