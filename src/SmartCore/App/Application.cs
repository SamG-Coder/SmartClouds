using System.Diagnostics;
using System.Numerics;
using Silk.NET.Input;
using Silk.NET.Input.Glfw;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using Silk.NET.Windowing.Glfw;
using SmartBuildings.Build;
using SmartClouds.Clouds;
using SmartClouds.Rendering;
using SmartCore.Rendering;
using SmartWorld.Land;
using SmartWorld.Maps;
using SmartEarth.Ground;
using SmartEarth.Tools;
using SmartEngine;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Scene.Collision;
using SmartEngine.Scene.FirstPerson;
using SmartEngine.Ui;
using SmartGrass.Lawn;
using SmartRoads.Road;

namespace SmartCore.App;

/// <summary>Owns the window, input, scene state and renderer, and runs the main loop.</summary>
internal sealed class Application : IDisposable
{
    private const string Title = "Smart Core";
    private const float DegreesToRadians = MathF.PI / 180f;
    private const float RadiansToDegrees = 180f / MathF.PI;


    /// <summary>Hours the sun moves per real second while a time-of-day key is held.</summary>
    private const float TimeOfDayKeySpeed = 1.5f;

    /// <summary>
    /// The wind over the lawn as a share of the wind that moves the clouds three kilometres up:
    /// the air is slowed by the ground it drags over.
    /// </summary>
    private const float GroundWindShare = 0.25f;

    /// <summary>How fast the wind keys change the wind's strength, per real second, and how far they can take it.</summary>
    private const float WindKeySpeed = 1f;
    private const float MaxWindStrength = 4f;

    /// <summary>One exposure serves both: sunlit cloud and sunlit straw are about equally bright.</summary>
    private const float DefaultExposure = 0.30f;

    private readonly AppOptions _options;
    private readonly IWindow _window;
    private readonly IInputContext _input;
    private readonly IKeyboard? _keyboard;
    private readonly IMouse? _mouse;
    private readonly UiContext _ui = new(UiFont.LoadBuiltIn());
    private readonly Hand _hand = new();
    private readonly BuildMode _build;
    private readonly Hammer _hammer;
    private readonly PaintBrush _brush;
    private readonly Flooring _flooring;
    private readonly Inventory _pack;
    private readonly InventoryScreen _packScreen;
    private readonly SettingsScreen _settingsScreen = new();

    /// <summary>The settings as they are now (shown and changed on the settings page), as they were last taken up, and where they are kept (null: not kept).</summary>
    private readonly GameSettings _settings;
    private GameSettings _settingsApplied;
    private GameSettings _settingsSaved;
    private readonly string? _settingsPath;
    private long _settingsChangedAt;
    private readonly string[] _weatherNames = [.. WeatherPreset.All.Select(preset => preset.Name)];
    private readonly string[] _lawnNames = [.. LawnPreset.All.Select(preset => preset.Name)];

    /// <summary>How far the view turns for a pixel of the mouse's travel at a sensitivity of 1 (radians).</summary>
    private const float BaseSensitivity = 0.0022f;
    private readonly Groundwork _groundwork;
    private readonly Spade _spade;
    private readonly Rake _rake;
    private readonly Renderer _renderer;

    private readonly Camera _camera = new() { Exposure = DefaultExposure };
    private readonly Sun _sun = new();

    /// <summary>Real clouds drift slowly, so the sky's time runs ten times faster than real unless told otherwise.</summary>
    private readonly SimulationClock _clock = new() { TimeScale = 10f };

    private readonly WeatherSystem _weather;
    private readonly LawnSystem _lawn;
    private readonly RoadSystem _road;
    private readonly Wind _wind = new();
    private readonly FirstPersonCamera _view;
    private readonly CameraInputReader _controls;
    private readonly IGround _ground;
    private readonly LandAround? _land;                       // the land round the camera, on a map made from a seed; null on the flat one
    private readonly Earth _earth;

    private RenderQuality _quality;
    private bool _drawLawn;
    private bool _drawBuildings = true;
    private bool _hud;
    private bool _turnAsked;            // the turn key has been pressed since the hand's last frame
    private float _wheelTurned;
    private bool _useArmed;             // the button has been up since the mouse became the camera's: a press now is meant
    private bool _altArmed;
    private bool _itemHasMouse;         // the item in hand had a menu up last frame, steered with the mouse
    private readonly List<GroundRectangle> _pavedNear = [];   // the paved ground near the camera: earth is not dug from under it
    private int _earthSaved, _earthSeen;                      // the ground and the pack are written like the plan: once left alone a while
    private long _earthChangedAt;
    private Task? _earthWriting;                              // the ground is written by another thread: it can be large
    private readonly (Vector2 Point, float HalfWidth)[] _roadStrips;   // the road's paved strips, each by a point on its middle line
    private readonly Vector2 _acrossRoad;
    private double _earthPrepared;                            // seconds the earth's renderer has spent getting ready, over all frames
    private int _packSaved, _packSeen;
    private long _packChangedAt;
    private int _planSaved;
    private int _planSeen;              // the plan as it was when last looked at, and when that was: it is written once it has been left alone a while
    private long _planChangedAt;
    private readonly ObstacleGroups _solid = new();   // what is built, as things to run into: a group to each building
    private HashSet<SmartBuildings.Structure.Building> _solidOf = new(ReferenceEqualityComparer.Instance);
    private int _obstaclesVersion = -1;
    private float _windStrength = 1f;
    private float _lawnTime;
    private int _viewIndex;
    private string? _pendingScreenshot;

    /// <param name="settings">The settings kept from last time (the command line's options already won over them).</param>
    /// <param name="settingsPath">Where the settings are kept, or null if this run does not keep them.</param>
    public Application(AppOptions options, GameSettings settings, string? settingsPath)
    {
        _settings = settings;
        _settingsPath = settingsPath;
        if (options.Map == MapKind.Biomes)
        {
            // Nothing that is built, laid or dug yet stands on land that is not level: on a land made
            // from a seed there is no street and no house, and nothing is read from or written to the
            // files of the flat world.
            options = options with { Road = false, Buildings = null, PlanPath = null, EarthPath = null };
        }

        _options = options;
        _weather = new WeatherSystem(options.Weather);
        _lawn = new LawnSystem(options.LawnState);
        _road = new RoadSystem(options.RoadState);
        _drawLawn = options.Lawn;
        RoadLayout street = RoadLayout.Street;
        _acrossRoad = new Vector2(-street.Along.Y, street.Along.X);
        _roadStrips = options.Road ? [.. street.Paved().Select(strip => (street.PointBeside(strip.Offset), strip.HalfWidth + 0.03f))] : [];
        _earth = LoadEarth(options);
        _earth.Fixed = IsPaved;
        _earthSaved = _earthSeen = _earth.Version;
        if (options.Map == MapKind.Biomes)
        {
            var map = new BiomeMap(options.Seed);
            var asked = new Vector2(options.East ?? 0f, options.South ?? 0f);
            Vector2 start = options.East is null && options.South is null ? map.FindLand(asked) : asked;
            long began = Stopwatch.GetTimestamp();
            _land = new LandAround(map, start);
            _camera.Position = new Vector3(start.X, 0f, start.Y);
            Log.Info($"Map: {map.Name}; starting at {start.X:0} m east, {start.Y:0} m south; the land round it made in {Stopwatch.GetElapsedTime(began).TotalSeconds:0.00} s");
        }

        _ground = new DugGround(_land as IGround ?? (options.Road ? RoadLayout.Street : new FlatGround()), _earth);

        // On land the earth lies on the land: what it keeps is how far it has been dug or heaped from that.
        LandAround? landHere = _land;
        _earth.Under = landHere is null ? null : spot => landHere.GroundAt(spot);
        ApplyView(ViewPreset.Standing);
        ApplyStartOptions(options);

        // Native AOT has no reflection-based plugin discovery, so the GLFW backends are registered explicitly.
        GlfwWindowing.RegisterPlatform();
        GlfwInput.RegisterPlatform();

        WindowOptions windowOptions = WindowOptions.DefaultVulkan with
        {
            Title = Title,
            Size = new Vector2D<int>(options.Width, options.Height),

            // A run that only takes a still and ends never shows its window: nobody is there to look
            // at it, and it would be in the way of whoever is at the screen.
            IsVisible = options.ScreenshotPath is null,
        };

        _window = Window.Create(windowOptions);
        _window.Initialize();

        _input = _window.CreateInput();
        _keyboard = _input.Keyboards.Count > 0 ? _input.Keyboards[0] : null;
        IMouse? mouse = _input.Mice.Count > 0 ? _input.Mice[0] : null;
        _mouse = mouse;
        if (_keyboard is not null)
        {
            _keyboard.KeyDown += OnKeyDown;
        }

        // On foot unless told otherwise. A camera put at a height of its own is left there, flying:
        // that is what stills and measurements want.
        bool flying = options.Fly || options.EyeHeight is not null;
        _view = new FirstPersonCamera(_camera, _ground, flying ? CameraMode.Fly : CameraMode.Walk);
        _controls = new CameraInputReader(_keyboard, mouse);

        // What is built: whatever stands round the street, and what build mode adds to it by hand.
        // Building is done with the hammer, the first thing the hand carries.
        _build = new BuildMode(
            options.Buildings?.Standing ?? [], LoadPlan(options.PlanPath) ?? options.Buildings?.Start() ?? new GridPlan(),
            options.Road ? Neighbourhood.UnderFootpath : null);
        if (_land is not null)
        {
            // On land a building goes up only on flat ground, at the height it lies - dug, heaped and raked
            // as it is; and under every piece of it the ground is made level with it, cut or filled.
            _build.Plan.Terrain = _ground.HeightAt;
            _build.Plan.LaidOnGround += (min, max, height) => _earth.LevelTo(min, max, height);
        }

        _hammer = new Hammer(_build);
        _brush = new PaintBrush(_build);
        _hand.Put(0, _hammer);
        _hand.Put(1, _brush);

        // Working the ground: a spade and a rake, and a pack for the earth that comes out of it.
        _pack = new Inventory(_hand);
        _packScreen = new InventoryScreen(_pack);
        _groundwork = new Groundwork(_earth, _ground, _pack);
        _spade = new Spade(_groundwork);
        _rake = new Rake(_groundwork);
        _hand.Put(2, _spade);
        _hand.Put(3, _rake);

        // And for floors: what is laid on them, a square at a time.
        _flooring = new Flooring(_build);
        _hand.Put(4, _flooring);
        LoadPack();
        _packSaved = _packSeen = _pack.Version;
        _planSaved = _build.Plan.Version;
        RefreshObstacles();
        _view.Adopt();
        if (options.Item is { } slot)
        {
            TakeInHand(slot - 1);
        }

        _hud = options.Hud ?? (options.ScreenshotPath is null || options.Item is not null);

        _renderer = new Renderer(
            _window, options.VSync, options.Validation, options.Samples, options.RayTracing, options.Road,
            withBuildings: true, _ui.Draw.Font, _land, options.Profile, options.FullDetail, options.FarTiles, options.Upscaler,
            options.FrameGeneration);
        _window.FramebufferResize += _ => _renderer.NotifyResized();

        _quality = options.Quality ?? RenderQuality.Fast;
        if (_quality == RenderQuality.PathTraced && !_renderer.SupportsPathTracing)
        {
            Log.Warn("Path tracing needs a GPU and driver with ray-query support; using the fast cloud renderer instead.");
            _quality = RenderQuality.Fast;
        }

        Log.Info($"GPU: {_renderer.DeviceName}, {_renderer.Samples} samples per pixel");
        Log.Info("Camera:  click = take the mouse (Esc gives it back), or hold right mouse = look; WASD = move, Shift = run");
        Log.Info("         on foot: Space = jump, Ctrl = crouch;  F = fly / walk;  flying: Space or E = up, Q = down, wheel = speed");
        Log.Info("         V = next view");
        Log.Info($"Hand:    1-{Hand.Slots} = take a slot in hand, or put it away (on foot the wheel goes through them); 1 = {_hammer.Name}, also B");
        Log.Info("         with the hammer: look where a piece should go; left = place, right = remove, hold either for a row;");
        Log.Info("         hold Tab = build wheel (push the mouse to a choice, let go); walls go on the nearest line of the grid");
        Log.Info($"         2 = {_brush.Name}: left = paint the door, frame, skirting or lined wall looked at, right = take its colour, Tab = paints");
        Log.Info("         E = open or shut the door looked at");
        Log.Info($"         3 = {_spade.Name}: left = dig (the earth goes into the pack), right = tip a spadeful back out, R = which earth");
        Log.Info($"         4 = {_rake.Name}: hold left = rake - on lawn it bares the earth, on a heap it levels it; hold right = rake wide");
        Log.Info($"         5 = {_flooring.Name}: left = lay carpet on the square of floor or of stair looked at, right = take it up, Tab = carpets, R = take the one looked at");
        Log.Info("         I = the pack: click picks a thing up, click puts it down, Shift + click takes half; earth in hand is tipped out with left");
        Log.Info($"Weather: Z / X = previous / next of {string.Join(", ", WeatherPreset.All.Select(p => p.Name))}");
        Log.Info($"Lawn:    {string.Join(", ", LawnPreset.All.Select((p, i) => $"F{i + 1} = {p.Name}"))}, L = lawn on/off");
        Log.Info("Wind:    [ / ] = weaker/stronger over the lawn");
        Log.Info("Time:    T/G = later/earlier in the day, P = pause, -/= = slower/faster");
        Log.Info($"Road:    {string.Join(", ", RoadPreset.All.Select((p, i) => $"F{LawnPreset.All.Count + i + 1} = {p.Name}"))}");
        Log.Info($"Buildings: {options.Buildings?.Name ?? "none"} - {_build.Plan.Count} pieces on the grid, {_build.Estate.FaceCount} faces in all; N = on/off");
        Log.Info($"Other:   C = clouds fast / path traced (now {QualityName}), F12 = screenshot, Esc = give the mouse back, then the settings page");

        // The settings as this run starts with them: what was kept, with the command line's options over it.
        _settings.Upscaler = _renderer.Upscaler.Id;
        _settings.FrameGeneration = options.FrameGeneration;
        _settings.Samples = options.Samples;
        _settings.VSync = options.VSync;
        _settings.FarTiles = options.FarTiles;
        _settings.PathTracedClouds = _quality == RenderQuality.PathTraced;
        _settings.FieldOfView = MathF.Round(_camera.FovY * RadiansToDegrees);
        _settings.TimeScale = _clock.TimeScale;
        _settings.Hud = _hud;
        if (options.Exposure is { } exposure)
        {
            _settings.Brightness = exposure / DefaultExposure;
        }
        else
        {
            _camera.Exposure = DefaultExposure * _settings.Brightness;
        }

        _view.Look.Sensitivity = BaseSensitivity * _settings.MouseSensitivity;
        _windStrength = _settings.Wind;
        _settingsApplied = _settings.Copy();
        _settingsSaved = _settings.Copy();
        if (options.ShowSettings is { } section)
        {
            _settingsScreen.Open(section);
            _controls.CaptureOnClick = false;
        }
    }

    public void Run()
    {
        var stopwatch = Stopwatch.StartNew();
        double lastTime = 0;
        double titleTimer = 0;
        int titleFrames = 0;
        int renderedFrames = 0;

        while (!_window.IsClosing)
        {
            // Reflex's wait, while frames are generated: before the input is read.
            _renderer.FrameStarts();
            _window.DoEvents();
            if (_window.IsClosing)
            {
                break;
            }

            double now = stopwatch.Elapsed.TotalSeconds;
            double frameSeconds = now - lastTime;
            lastTime = now;

            // Clamp so a long stall (window drag, breakpoint) does not teleport anything.
            Update((float)Math.Min(frameSeconds, 0.1));

            Vector2D<int> size = _window.FramebufferSize;
            if (size.X <= 0 || size.Y <= 0)
            {
                Thread.Sleep(16); // minimised
                continue;
            }

            bool lastFrame = _options.FrameLimit > 0 && renderedFrames + 1 >= _options.FrameLimit;
            string? screenshot = _pendingScreenshot ?? (lastFrame ? _options.ScreenshotPath : null);

            bool drawn = _renderer.DrawFrame(
                _camera, _sun, _weather, (float)_clock.Time, _quality,
                _lawn.Settings, _wind, _lawnTime, _options.Road ? RoadLayout.Street : null, _road.Settings,
                _drawBuildings ? _build.Estate : null, _build.Ghost, _earth, _drawLawn,
                _hud || _settingsScreen.IsOpen || _packScreen.IsOpen ? _ui.Draw : null, screenshot);
            _earthPrepared += _renderer.EarthPrepareTime.TotalSeconds;
            if (drawn)
            {
                _pendingScreenshot = null;
                renderedFrames++;
                titleFrames++;
                if (lastFrame)
                {
                    if (_earth.ChunkCount > 0)
                    {
                        Log.Info(
                            $"Earth:   {_earth.ChunkCount} squares of worked ground; {_renderer.EarthBlocks} blocks of it drawn; "
                            + $"{_earthPrepared / renderedFrames * 1e6:0} us a frame to keep its picture and list them");
                    }

                    _window.Close();
                }
            }

            titleTimer += frameSeconds;
            if (titleTimer >= 0.5)
            {
                int shown = _renderer.TakeFramesShown();
                UpdateTitle(titleFrames / titleTimer, shown >= 0 ? shown / titleTimer : null);
                titleTimer = 0;
                titleFrames = 0;
            }
        }
    }

    private void Update(float realSeconds)
    {
        _view.Look.Turn(_options.TurnDegreesPerSecond * DegreesToRadians * realSeconds);
        CameraInput asked = _controls.Read();
        Vector2 mouseMoved = asked.Look;

        // On foot the wheel goes through the hand's slots; flying, it is the camera's speed.
        if (_view.Mode == CameraMode.Walk)
        {
            _wheelTurned += _controls.Captured ? asked.SpeedSteps : 0f;
            asked = asked with { SpeedSteps = 0f };
            int steps = (int)_wheelTurned;
            if (steps != 0)
            {
                _wheelTurned -= steps;
                _hand.Step(-steps);   // towards the player is the next slot
                HandChanged();
            }
        }

        // While the item in hand has a menu up the mouse steers that, and the camera keeps still.
        bool menu = !_packScreen.IsOpen && _hand.Item is not null && (_keyboard?.IsKeyPressed(Key.Tab) ?? false);
        if (menu || _itemHasMouse || _packScreen.IsOpen)
        {
            asked = asked with { Look = Vector2.Zero };
        }

        // With the settings page up the game keeps still under it.
        if (_settingsScreen.IsOpen)
        {
            asked = default;
        }

        _view.Update(asked, realSeconds);
        UpdateInterface(menu, mouseMoved, realSeconds);

        if (_keyboard is not null)
        {
            if (_keyboard.IsKeyPressed(Key.T)) _sun.AdvanceHours(TimeOfDayKeySpeed * realSeconds);
            if (_keyboard.IsKeyPressed(Key.G)) _sun.AdvanceHours(-TimeOfDayKeySpeed * realSeconds);
            if (_keyboard.IsKeyPressed(Key.RightBracket)) _settings.Wind += WindKeySpeed * realSeconds;
            if (_keyboard.IsKeyPressed(Key.LeftBracket)) _settings.Wind -= WindKeySpeed * realSeconds;
            _settings.Wind = Math.Clamp(_settings.Wind, 0f, MaxWindStrength);
        }

        TakeUpSettings();

        // The sky runs on its own, faster clock; the grass sways in real time.
        float skySeconds = _clock.Advance(realSeconds);
        _sun.AdvanceHours(skySeconds / 3600f);
        _weather.Update(realSeconds, skySeconds);

        float lawnSeconds = _clock.Paused ? 0f : realSeconds;
        _lawnTime += lawnSeconds;
        _lawn.Update(realSeconds);
        _road.Update(realSeconds);
        BlowOverLawn(lawnSeconds);
    }

    /// <summary>One wind for both: what moves the clouds also sways the grass, more gently and in the same direction.</summary>
    private void BlowOverLawn(float seconds)
    {
        CloudSettings sky = _weather.Settings;
        _wind.DirectionDegrees = sky.WindDirection * RadiansToDegrees;
        _wind.Speed = (_options.WindSpeed ?? sky.WindSpeed * GroundWindShare) * _windStrength;
        _wind.Update(seconds);
    }

    private void ApplyView(ViewPreset view)
    {
        Vector3 at = _camera.Position;
        _camera.Position = at with { Y = _ground.HeightAt(new Vector2(at.X, at.Z)) + view.EyeHeight };
        _camera.Pitch = view.PitchDegrees * DegreesToRadians;
        _camera.FovY = view.FovDegrees * DegreesToRadians;
    }

    private void ApplyStartOptions(AppOptions options)
    {
        Vector3 position = _camera.Position;
        if (options.East is { } east) position.X = east;
        if (options.South is { } south) position.Z = south;
        if (options.EyeHeight is { } eyeHeight) position.Y = _ground.HeightAt(new Vector2(position.X, position.Z)) + eyeHeight;
        _camera.Position = position;

        if (options.YawDegrees is { } yaw) _camera.Yaw = yaw * DegreesToRadians;
        if (options.PitchDegrees is { } pitch) _camera.Pitch = Math.Clamp(pitch, -90f, 90f) * DegreesToRadians;
        if (options.FovDegrees is { } fov) _camera.FovY = Math.Clamp(fov, 5f, 140f) * DegreesToRadians;
        if (options.Exposure is { } exposure) _camera.Exposure = exposure;

        if (options.TimeOfDay is { } timeOfDay) _sun.TimeOfDay = timeOfDay;
        if (options.TimeScale is { } timeScale) _clock.TimeScale = timeScale;
        _clock.Paused = options.Paused;

        if (options.AdvanceSeconds > 0f)
        {
            // Wind and evolution are linear in time, so one big step equals many small ones.
            _weather.Update(0f, options.AdvanceSeconds);
            BlowOverLawn(options.AdvanceSeconds / _clock.TimeScale);
        }
    }

    private void OnKeyDown(IKeyboard keyboard, Key key, int scancode)
    {
        // With the settings page up, only Escape (which takes it down) means anything.
        if (_settingsScreen.IsOpen && key != Key.Escape)
        {
            return;
        }

        switch (key)
        {
            case Key.Escape:
                // The first Escape gives the mouse back (or closes the pack, or the settings page); with the mouse free, it brings up the settings page.
                if (_packScreen.IsOpen)
                {
                    ShowPack(false);
                }
                else if (_settingsScreen.IsOpen)
                {
                    ShowSettings(false);
                }
                else if (_controls.Captured)
                {
                    _controls.Release();
                }
                else
                {
                    ShowSettings(true);
                }

                break;
            case Key.I:
                ShowPack(!_packScreen.IsOpen);
                break;
            case Key.F:
                _view.ToggleFly();
                Log.Info($"Camera -> {(_view.Mode == CameraMode.Fly ? "flying" : "on foot")}");
                break;
            case Key.F12:
                _pendingScreenshot = $"screenshot-{DateTime.Now:yyyyMMdd-HHmmss}.png";
                break;
            case Key.P:
                _clock.Paused = !_clock.Paused;
                break;
            case Key.V:
                _viewIndex = (_viewIndex + 1) % ViewPreset.All.Count;
                ApplyView(ViewPreset.All[_viewIndex]);
                _view.Mode = _viewIndex == 0 ? CameraMode.Walk : CameraMode.Fly;   // only the first view is one for walking in
                _view.Adopt();
                Log.Info($"View -> {ViewPreset.All[_viewIndex].Name}");
                break;
            case Key.R:
                _turnAsked = true;
                break;
            case Key.C:
                _settings.PathTracedClouds = !_settings.PathTracedClouds;
                break;
            case Key.B:
                // The hammer, wherever in the hand it is.
                TakeInHand(_hand.Item == _hammer ? -1 : _hand.SlotOf(_hammer));
                break;
            case Key.E:
                // Opens the door looked at, or shuts it. (Flying, E also rises: that is the camera's.)
                _build.Interact(_camera);
                break;
            case Key.Z:
                StepWeather(-1);
                break;
            case Key.X:
                StepWeather(1);
                break;
            case Key.N:
                _drawBuildings = !_drawBuildings;
                _view.Walk.Obstacles = Obstacles;
                Log.Info(_drawBuildings ? "Buildings -> on" : "Buildings -> off");
                break;
            case Key.L:
                _drawLawn = !_drawLawn;
                Log.Info(_drawLawn ? "Lawn -> on" : "Lawn -> off (sky alone)");
                break;
            case Key.Minus:
                _settings.TimeScale = _clock.TimeScale * 0.5f;
                break;
            case Key.Equal:
                _settings.TimeScale = _clock.TimeScale * 2f;
                break;
            case >= Key.Number1 and < Key.Number1 + Hand.Slots:
                // A slot's number takes it in hand, or puts it away again.
                int slot = key - Key.Number1;
                TakeInHand(slot == _hand.Selected ? -1 : slot);
                break;
            case >= Key.F1 and <= Key.F11:
                // The function keys go to the lawn's presets first and the road's after them.
                int preset = key - Key.F1;
                if (preset < LawnPreset.All.Count)
                {
                    SelectLawn(preset);
                }
                else
                {
                    SelectRoad(preset - LawnPreset.All.Count);
                }

                break;
        }
    }

    /// <summary>What the walker runs into: the buildings, while they are there.</summary>
    private IObstacles Obstacles => _drawBuildings ? _solid : ObstacleField.Empty;

    /// <summary>
    /// Takes a slot of the hand in hand, or with -1 nothing. An item is used looking: the mouse
    /// is the camera's from then on.
    /// </summary>
    private void TakeInHand(int slot)
    {
        if (slot != _hand.Selected)
        {
            _hand.Select(slot);
            HandChanged();
        }
    }

    /// <summary>
    /// Brings the pack up on the screen, or takes it down. While it is up the mouse is a pointer
    /// for moving things about, and the camera and whatever is in hand keep still.
    /// </summary>
    private void ShowPack(bool show)
    {
        if (show == _packScreen.IsOpen)
        {
            return;
        }

        if (show)
        {
            _packScreen.Open();
            _controls.Release();
            _controls.CaptureOnClick = false;
        }
        else
        {
            _packScreen.Close();
            _controls.CaptureOnClick = true;
            if (_hand.Item is not null)
            {
                _controls.Capture();
            }
        }
    }

    /// <summary>Something else is in hand than was.</summary>
    private void HandChanged()
    {
        if (_hand.Item is { } item)
        {
            if (!_packScreen.IsOpen)
            {
                _controls.Capture();
            }

            Log.Info($"Hand -> {item.Name}");
        }
        else
        {
            Log.Info(_hand.Selected < 0 ? "Hand -> empty" : $"Hand -> slot {_hand.Selected + 1}, which is empty");
        }
    }

    /// <summary>
    /// One frame of user interface: the hand's slots, and whatever the item in hand shows and does.
    /// Whatever it built is then solid, and kept.
    /// </summary>
    /// <param name="menu">The key for the item's own menu is held.</param>
    /// <param name="mouseMoved">How far the mouse has moved since last frame (px).</param>
    private void UpdateInterface(bool menu, Vector2 mouseMoved, float seconds)
    {
        Vector2D<int> pixels = _window.FramebufferSize;
        if (pixels.X <= 0 || pixels.Y <= 0)
        {
            return;
        }

        // The buttons work while they are held - but not a press that only gave the mouse to the
        // camera: a button counts once it has been up with the mouse the camera's.
        bool captured = _controls.Captured;
        bool use = _mouse?.IsButtonPressed(MouseButton.Left) ?? false;
        bool alt = _mouse?.IsButtonPressed(MouseButton.Right) ?? false;
        _useArmed = captured && (_useArmed || !use);
        _altArmed = captured && (_altArmed || !alt);
        HandInput input = _options.HandScript?.Next()
            ?? new HandInput(use && _useArmed, alt && _altArmed, menu, captured ? mouseMoved : Vector2.Zero, _turnAsked);
        _turnAsked = false;
        if (_options.HandScript?.Slot is >= 0 and var slotAsked)
        {
            TakeInHand(slotAsked);
        }

        if (_options.HandScript?.View is { } turned && turned != Vector2.Zero)
        {
            // (As the mouse turns it, at once: the look follows where it is told to head.)
            _view.Look.Turn(turned.X * DegreesToRadians, turned.Y * DegreesToRadians);
            _camera.Yaw += turned.X * DegreesToRadians;
            _camera.Pitch = Math.Clamp(_camera.Pitch + turned.Y * DegreesToRadians, -MathF.PI / 2f, MathF.PI / 2f);
        }

        // With the pack up, the mouse is a pointer on it and whatever is in hand is left alone.
        UiInput pointer = new(default, Down: false, Present: false);
        if (_packScreen.IsOpen || _settingsScreen.IsOpen)
        {
            input = default;
            if (_mouse is not null)
            {
                Vector2D<int> window = _window.Size;
                Vector2 scale = new((float)pixels.X / Math.Max(window.X, 1), (float)pixels.Y / Math.Max(window.Y, 1));
                pointer = new UiInput(_mouse.Position * scale, use);
            }
        }

        // The paved ground near by, which a spade does not go into.
        _build.Estate.PavingNear(new Vector2(_camera.Position.X, _camera.Position.Z), Groundwork.Reach + 3f, _pavedNear);
        if (_options.HandScript?.Door == true)
        {
            _build.Interact(_camera);
        }

        _ui.Begin(in pointer, new Vector2(pixels.X, pixels.Y));
        _itemHasMouse = _hand.Frame(_ui, _camera, in input);
        _packScreen.Frame(_ui, half: _keyboard?.IsKeyPressed(Key.ShiftLeft) ?? false);
        SettingsAction asked = _settingsScreen.Frame(_ui, _settings, new SettingsScreen.Facts(
            _renderer, _renderer.Samples, _renderer.SupportsPathTracing, _settingsPath, _weatherNames, _weather.Target.Name, _lawnNames, _lawn.Target.Name));
        _ui.End();

        if (asked.Weather >= 0)
        {
            _weather.TransitionTo(WeatherPreset.All[asked.Weather]);
        }

        if (asked.Lawn >= 0)
        {
            SelectLawn(asked.Lawn);
        }

        if (asked.Resume)
        {
            ShowSettings(false);
        }

        if (asked.Quit)
        {
            _window.Close();
        }

        // Whatever changed the plan - the hammer, the brush, a door pushed open - is built now.
        _build.Update(seconds);

        RefreshObstacles();
        SavePlan();
        SaveEarth();
        SavePack();
    }

    /// <summary>The file kept beside the plan's for something else of the same world, or null if no plan file was named.</summary>
    private string? Beside(string extension) => _options.PlanPath is { } plan ? Path.ChangeExtension(plan, extension) : null;

    /// <summary>The ground as it was left last time, or as asked for, or untouched.</summary>
    private static Earth LoadEarth(AppOptions options)
    {
        if (string.Equals(options.EarthPath, "sample", StringComparison.OrdinalIgnoreCase))
        {
            return EarthSamples.Garden();
        }

        string? path = options.EarthPath ?? (options.PlanPath is { } plan ? Path.ChangeExtension(plan, ".earth") : null);
        if (path is not null && File.Exists(path))
        {
            try
            {
                using FileStream file = File.OpenRead(path);
                Earth earth = Earth.Load(file);
                Log.Info($"Earth:   the ground as it was left, from {path}");
                return earth;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Log.Warn($"The ground could not be read from {path}: {ex.Message}");
            }
        }

        return new Earth();
    }

    /// <summary>
    /// Writes the ground to its file beside the plan's, once it has been left alone a moment, or at
    /// once if that is asked for. Only what changed is packed again, and the writing itself is
    /// left to another thread: however much ground has been worked, the game does not wait for it.
    /// </summary>
    private void SaveEarth(bool now = false)
    {
        if (_earth.Version != _earthSeen)
        {
            _earthSeen = _earth.Version;
            _earthChangedAt = Environment.TickCount64;
        }

        if (Beside(".earth") is { } path && _options.EarthPath is null && _earth.Version != _earthSaved
            && (now || Environment.TickCount64 - _earthChangedAt >= SaveAfterQuiet))
        {
            if (_earthWriting is { IsCompleted: false })
            {
                if (!now)
                {
                    return;   // the last writing is still going: this one takes its turn after it
                }

                _earthWriting.Wait();
            }

            _earthSaved = _earth.Version;
            EarthRecord record = _earth.Record();
            _earthWriting = Task.Run(() => WriteEarth(record, path));
        }

        if (now)
        {
            _earthWriting?.Wait();
        }
    }

    /// <summary>Writes a record of the ground to a file: beside it first and then in its place, so that the file is never half written.</summary>
    private static void WriteEarth(EarthRecord record, string path)
    {
        try
        {
            if (Path.GetDirectoryName(Path.GetFullPath(path)) is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
            }

            string partly = path + ".part";
            using (var file = new FileStream(partly, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            {
                record.Write(file);
            }

            File.Move(partly, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"The ground could not be written to {path}: {ex.Message}");
        }
    }

    /// <summary>The things a pack can hold that are not earth: each has a place of its own somewhere in it.</summary>
    private IItem[] Tools => [_hammer, _brush, _spade, _rake, _flooring];

    /// <summary>
    /// Puts what the player carries where it was last time, from the file beside the plan's: a line
    /// to each place that holds something - its number, what it is, and for earth how many litres.
    /// </summary>
    private void LoadPack()
    {
        if (Beside(".pack") is not { } path || !File.Exists(path))
        {
            return;
        }

        try
        {
            string[] lines = File.ReadAllLines(path);
            for (int slot = 0; slot < _pack.Slots; slot++)
            {
                _pack.Put(slot, null);
            }

            foreach (string line in lines)
            {
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || !int.TryParse(parts[0], out int slot) || slot < 0 || slot >= _pack.Slots || _pack[slot] is not null)
                {
                    continue;
                }

                if (Tools.FirstOrDefault(tool => tool.Name == parts[1]) is { } tool)
                {
                    _pack.Put(slot, tool);
                }
                else if (parts.Length >= 3 && Enum.TryParse(parts[1], out Soil soil)
                    && float.TryParse(parts[2], System.Globalization.CultureInfo.InvariantCulture, out float litres) && litres > 0f)
                {
                    _pack.Put(slot, new SoilStack(soil, MathF.Min(litres, SoilStack.MostLitres), _groundwork));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"The pack could not be read from {path}: {ex.Message}");
        }

        // Whatever tool the file did not place still has to be somewhere.
        foreach (IItem tool in Tools)
        {
            bool placed = false;
            for (int slot = 0; slot < _pack.Slots; slot++)
            {
                placed |= ReferenceEquals(_pack[slot], tool);
            }

            if (!placed)
            {
                int free = Enumerable.Range(0, _pack.Slots).FirstOrDefault(slot => _pack[slot] is null, -1);
                if (free >= 0)
                {
                    _pack.Put(free, tool);
                }
            }
        }
    }

    /// <summary>Writes what the player carries to its file beside the plan's, once it has been left alone a moment, or at once if that is asked for.</summary>
    private void SavePack(bool now = false)
    {
        if (_pack.Version != _packSeen)
        {
            _packSeen = _pack.Version;
            _packChangedAt = Environment.TickCount64;
        }

        if (Beside(".pack") is { } path && _pack.Version != _packSaved && !_packScreen.IsOpen
            && (now || Environment.TickCount64 - _packChangedAt >= SaveAfterQuiet))
        {
            _packSaved = _pack.Version;
            var text = new System.Text.StringBuilder();
            for (int slot = 0; slot < _pack.Slots; slot++)
            {
                if (_pack[slot] is SoilStack earth)
                {
                    text.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"{slot} {earth.Soil} {earth.Amount:0.###}");
                }
                else if (_pack[slot] is { } tool)
                {
                    text.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"{slot} {tool.Name}");
                }
            }

            try
            {
                if (Path.GetDirectoryName(Path.GetFullPath(path)) is { Length: > 0 } folder)
                {
                    Directory.CreateDirectory(folder);
                }

                File.WriteAllText(path, text.ToString());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"The pack could not be written to {path}: {ex.Message}");
            }
        }
    }

    /// <summary>True if a spot of the ground has something laid on it - the road, a path, a slab: earth is not dug there, nor tipped out.</summary>
    private bool IsPaved(Vector2 spot)
    {
        // (Asked of every point a tool reaches: nothing here is worked out afresh.)
        foreach ((Vector2 point, float halfWidth) in _roadStrips)
        {
            if (MathF.Abs(Vector2.Dot(spot - point, _acrossRoad)) < halfWidth)
            {
                return true;
            }
        }

        foreach (GroundRectangle paved in _pavedNear)
        {
            if (paved.Beyond(spot) < 0.03f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What was built by hand last time, if a file was named for it and is there.</summary>
    private static GridPlan? LoadPlan(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        GridPlan plan = GridPlan.FromText(File.ReadAllText(path));
        Log.Info($"Plan:    {plan.Count} pieces built by hand, from {path}");
        return plan;
    }

    /// <summary>How long what is built has to have been left alone before it is written to its file (ms): not at every piece of a row being laid.</summary>
    private const long SaveAfterQuiet = 1200;

    /// <summary>
    /// Writes what has been built by hand to its file, if a file was named and the plan has
    /// changed - once it has been left alone a moment, or at once if that is asked for.
    /// </summary>
    private void SavePlan(bool now = false)
    {
        if (_build.Plan.Version != _planSeen)
        {
            _planSeen = _build.Plan.Version;
            _planChangedAt = Environment.TickCount64;
        }

        if (_options.PlanPath is { } path && _build.Plan.Version != _planSaved
            && (now || Environment.TickCount64 - _planChangedAt >= SaveAfterQuiet))
        {
            _planSaved = _build.Plan.Version;
            try
            {
                if (Path.GetDirectoryName(Path.GetFullPath(path)) is { Length: > 0 } folder)
                {
                    Directory.CreateDirectory(folder);
                }

                File.WriteAllText(path, _build.Plan.ToText());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"What was built could not be written to {path}: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Makes what build mode has built solid, if it has built anything since last time: the
    /// buildings that are new are put among the solid things, those that are gone taken out.
    /// </summary>
    private void RefreshObstacles()
    {
        if (_build.Version != _obstaclesVersion)
        {
            _obstaclesVersion = _build.Version;
            SmartBuildings.Structure.Estate estate = _build.Estate;
            var now = new HashSet<SmartBuildings.Structure.Building>(estate.Buildings, ReferenceEqualityComparer.Instance);
            foreach (SmartBuildings.Structure.Building gone in _solidOf)
            {
                if (!now.Contains(gone))
                {
                    _solid.Remove(gone);
                }
            }

            foreach (SmartBuildings.Structure.Building building in now)
            {
                if (!_solidOf.Contains(building))
                {
                    _solid.Set(building, estate.ObstaclesOf(building));
                }
            }

            _solidOf = now;
            _view.Walk.Obstacles = Obstacles;

            // Whatever has just been laid on the ground lies on level ground: no heap pokes through it.
            // (On land it was laid only on ground made flat where it stands, and the earth's heights are
            // from the land as it was: levelling them to nothing would bring the slope back under it.)
            Vector2 here = new(_camera.Position.X, _camera.Position.Z);
            estate.PavingNear(here, 10f, _pavedNear);
            if (_pavedNear.Count > 0 && _earth.ChunkCount > 0 && _land is null)
            {
                _earth.LevelUnder(spot => _pavedNear.Exists(paved => paved.Beyond(spot) < 0f), here - new Vector2(10f), here + new Vector2(10f));
            }
        }
    }

    private string QualityName => _quality == RenderQuality.PathTraced ? "path traced" : "fast";

    private void SelectRoad(int index)
    {
        if (index < RoadPreset.All.Count)
        {
            _road.TransitionTo(RoadPreset.All[index]);
            Log.Info($"Road -> {_road.Target.Name}");
        }
    }

    /// <summary>Changes the weather to the one so many along from what it is heading for, round and round.</summary>
    private void StepWeather(int by)
    {
        int count = WeatherPreset.All.Count;
        int now = 0;
        for (int i = 0; i < count; i++)
        {
            if (WeatherPreset.All[i].Name == _weather.Target.Name)
            {
                now = i;
            }
        }

        _weather.TransitionTo(WeatherPreset.All[((now + by) % count + count) % count]);
        Log.Info($"Weather -> {_weather.Target.Name}");
    }

    private void SelectLawn(int index)
    {
        if (index < LawnPreset.All.Count)
        {
            _lawn.TransitionTo(LawnPreset.All[index]);
            Log.Info($"Lawn -> {_lawn.Target.Name}");
        }
    }

    /// <param name="shownFps">Frames a second that went to the screen, drawn and generated, while frames are generated; null if not.</param>
    private void UpdateTitle(double fps, double? shownFps = null)
    {
        int hours = (int)_sun.TimeOfDay;
        int minutes = (int)((_sun.TimeOfDay - hours) * 60f);
        string speed = _clock.Paused ? "paused" : $"x{_clock.TimeScale:0.##}";
        string lawn = _drawLawn ? _lawn.Target.Name : "no lawn";

        _window.Title =
            $"{Title}  |  {(shownFps is { } shown && _renderer.FrameGenerationMultiplier > 1 ? $"{shown:F0} fps ({fps:F0} drawn)" : $"{fps:F0} fps")}  |  "
            + $"{_weather.Target.Name}, {QualityName}  |  {lawn}  |  {hours:00}:{minutes:00}  |  {speed}";
    }

    /// <summary>
    /// Brings the settings page up, or takes it down. While it is up the mouse is a pointer, and the
    /// game keeps still under it.
    /// </summary>
    private void ShowSettings(bool show)
    {
        if (show == _settingsScreen.IsOpen)
        {
            return;
        }

        if (show)
        {
            _settingsScreen.Open();
            _controls.Release();
            _controls.CaptureOnClick = false;
        }
        else
        {
            _settingsScreen.Close();
            _controls.CaptureOnClick = true;
            if (_hand.Item is not null)
            {
                _controls.Capture();
            }

            SaveSettings(now: true);
        }
    }

    /// <summary>Takes up whatever setting changed since last frame, and keeps the settings once they have been left alone a moment.</summary>
    private void TakeUpSettings()
    {
        GameSettings now = _settings, was = _settingsApplied;
        if (!now.SameAs(was))
        {
            if (now.Upscaler != was.Upscaler)
            {
                _renderer.ChooseUpscaler(now.Upscaler);
            }

            if (now.FrameGeneration != was.FrameGeneration)
            {
                _renderer.FrameGenerationMultiplier = now.FrameGeneration;
            }

            if (now.FarTiles != was.FarTiles)
            {
                _renderer.FarTiles = now.FarTiles;
            }

            if (now.PathTracedClouds != was.PathTracedClouds)
            {
                now.PathTracedClouds &= _renderer.SupportsPathTracing;
                _quality = now.PathTracedClouds ? RenderQuality.PathTraced : RenderQuality.Fast;
                Log.Info($"Clouds -> {QualityName}");
            }

            if (now.VSync != was.VSync)
            {
                _renderer.VSync = now.VSync;
            }

            if (now.FieldOfView != was.FieldOfView)
            {
                _camera.FovY = now.FieldOfView * DegreesToRadians;
            }

            if (now.Brightness != was.Brightness)
            {
                _camera.Exposure = DefaultExposure * now.Brightness;
            }

            _hud = now.Hud;
            _view.Look.Sensitivity = BaseSensitivity * now.MouseSensitivity;
            _clock.TimeScale = now.TimeScale;
            _windStrength = now.Wind;
            _settingsApplied = now.Copy();
            _settingsChangedAt = Stopwatch.GetTimestamp();
        }

        SaveSettings(now: false);
    }

    /// <summary>Writes the settings to their file - half a second after the last change, or at once if asked - if this run keeps them and they changed.</summary>
    private void SaveSettings(bool now)
    {
        if (_settingsPath is null || _settings.SameAs(_settingsSaved)
            || (!now && Stopwatch.GetElapsedTime(_settingsChangedAt).TotalSeconds < 0.5))
        {
            return;
        }

        SettingsStore.Save(_settingsPath, _settings);
        _settingsSaved = _settings.Copy();
    }

    public void Dispose()
    {
        SaveSettings(now: true);
        SavePlan(now: true);
        if (_packScreen.IsOpen)
        {
            _packScreen.Close();
        }

        SaveEarth(now: true);
        SavePack(now: true);
        _renderer.Dispose();
        _land?.Dispose();
        _input.Dispose();
        _window.Dispose();
    }
}
