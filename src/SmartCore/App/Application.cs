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
using SmartEngine;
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
    private readonly BuildMode _build;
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

    private RenderQuality _quality;
    private bool _drawLawn;
    private bool _drawBuildings = true;
    private bool _building;
    private int _pieceAsked = -1;       // what the keys have asked of build mode since its last frame
    private bool _turnAsked;
    private float _wheelTurned;
    private bool _placeArmed;           // the button has been up since the mouse became the camera's: a press now is meant
    private bool _removeArmed;
    private int _planSaved;
    private ObstacleField _obstacles = ObstacleField.Empty;
    private int _obstaclesVersion = -1;
    private float _windStrength = 1f;
    private float _lawnTime;
    private int _viewIndex;
    private string? _pendingScreenshot;

    public Application(AppOptions options)
    {
        _options = options;
        _weather = new WeatherSystem(options.Weather);
        _lawn = new LawnSystem(options.LawnState);
        _road = new RoadSystem(options.RoadState);
        _drawLawn = options.Lawn;
        _ground = options.Road ? RoadLayout.Street : new FlatGround();
        ApplyView(ViewPreset.Standing);
        ApplyStartOptions(options);

        // Native AOT has no reflection-based plugin discovery, so the GLFW backends are registered explicitly.
        GlfwWindowing.RegisterPlatform();
        GlfwInput.RegisterPlatform();

        WindowOptions windowOptions = WindowOptions.DefaultVulkan with
        {
            Title = Title,
            Size = new Vector2D<int>(options.Width, options.Height),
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
        _build = new BuildMode(
            options.Buildings?.Standing ?? [], LoadPlan(options.PlanPath) ?? options.Buildings?.Start() ?? new GridPlan());
        _planSaved = _build.Plan.Version;
        RefreshObstacles();
        _view.Adopt();
        SetBuilding(options.Build);

        _renderer = new Renderer(
            _window, options.VSync, options.Validation, options.Samples, options.RayTracing, options.Road,
            withBuildings: true, _ui.Draw.Font);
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
        Log.Info("         Tab = next view");
        Log.Info($"Weather: {string.Join(", ", WeatherPreset.All.Select((p, i) => $"{i + 1} = {p.Name}"))}");
        Log.Info($"Lawn:    {string.Join(", ", LawnPreset.All.Select((p, i) => $"F{i + 1} = {p.Name}"))}, L = lawn on/off");
        Log.Info("Wind:    [ / ] = weaker/stronger over the lawn");
        Log.Info("Time:    T/G = later/earlier in the day, P = pause, -/= = slower/faster");
        Log.Info($"Road:    {string.Join(", ", RoadPreset.All.Select((p, i) => $"F{LawnPreset.All.Count + i + 1} = {p.Name}"))}");
        Log.Info($"Buildings: {options.Buildings?.Name ?? "none"} - {_build.Plan.Count} pieces on the grid, {_build.Estate.FaceCount} faces in all; N = on/off");
        Log.Info($"Other:   R = clouds fast / path traced (now {QualityName}), F12 = screenshot, Esc = quit (or give the mouse back)");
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
                _drawBuildings ? _build.Estate : null, _drawLawn, _ui.Draw, screenshot);
            if (drawn)
            {
                _pendingScreenshot = null;
                renderedFrames++;
                titleFrames++;
                if (lastFrame)
                {
                    _window.Close();
                }
            }

            titleTimer += frameSeconds;
            if (titleTimer >= 0.5)
            {
                UpdateTitle(titleFrames / titleTimer);
                titleTimer = 0;
                titleFrames = 0;
            }
        }
    }

    private void Update(float realSeconds)
    {
        _view.Look.Turn(_options.TurnDegreesPerSecond * DegreesToRadians * realSeconds);
        // In build mode the wheel chooses bricks; otherwise it is the camera's.
        CameraInput asked = _controls.Read();
        if (_building)
        {
            _wheelTurned += asked.SpeedSteps;
            asked = asked with { SpeedSteps = 0f };
        }

        _view.Update(asked, realSeconds);
        UpdateInterface();

        if (_keyboard is not null)
        {
            if (_keyboard.IsKeyPressed(Key.T)) _sun.AdvanceHours(TimeOfDayKeySpeed * realSeconds);
            if (_keyboard.IsKeyPressed(Key.G)) _sun.AdvanceHours(-TimeOfDayKeySpeed * realSeconds);
            if (_keyboard.IsKeyPressed(Key.RightBracket)) _windStrength += WindKeySpeed * realSeconds;
            if (_keyboard.IsKeyPressed(Key.LeftBracket)) _windStrength -= WindKeySpeed * realSeconds;
            _windStrength = Math.Clamp(_windStrength, 0f, MaxWindStrength);
        }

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
        if (options.EyeHeight is { } eyeHeight) position.Y = eyeHeight;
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
        switch (key)
        {
            case Key.Escape:
                // The first Escape gives the mouse back; with the mouse free, Escape quits.
                if (_controls.Captured)
                {
                    _controls.Release();
                }
                else
                {
                    _window.Close();
                }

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
            case Key.Tab:
                _viewIndex = (_viewIndex + 1) % ViewPreset.All.Count;
                ApplyView(ViewPreset.All[_viewIndex]);
                _view.Mode = _viewIndex == 0 ? CameraMode.Walk : CameraMode.Fly;   // only the first view is one for walking in
                _view.Adopt();
                Log.Info($"View -> {ViewPreset.All[_viewIndex].Name}");
                break;
            case Key.R:
                // Building, R turns the piece in hand; otherwise it changes how the clouds are drawn.
                if (_building)
                {
                    _turnAsked = true;
                }
                else
                {
                    ToggleQuality();
                }

                break;
            case Key.B:
                SetBuilding(!_building);
                Log.Info(_building ? "Build mode -> on: look where a piece should go; left click places, right click removes" : "Build mode -> off");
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
                _clock.TimeScale *= 0.5f;
                break;
            case Key.Equal:
                _clock.TimeScale *= 2f;
                break;
            case >= Key.Number1 and <= Key.Number9:
                // Building, the numbers take a piece in hand; otherwise they change the weather.
                if (_building)
                {
                    _pieceAsked = key - Key.Number1;
                }
                else
                {
                    SelectWeather(key - Key.Number1);
                }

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
    private ObstacleField Obstacles => _drawBuildings ? _obstacles : ObstacleField.Empty;

    /// <summary>Goes into build mode or out of it. Building is done looking: the mouse is the camera's while it lasts.</summary>
    private void SetBuilding(bool building)
    {
        _building = building;
        if (building)
        {
            _controls.Capture();
        }
    }

    /// <summary>One frame of user interface: build mode's, while it is on. Whatever it built is then solid, and kept.</summary>
    private void UpdateInterface()
    {
        Vector2D<int> pixels = _window.FramebufferSize;
        if (pixels.X <= 0 || pixels.Y <= 0)
        {
            return;
        }

        _ui.Begin(new UiInput(default, Down: false, Present: false), new Vector2(pixels.X, pixels.Y));
        if (_building)
        {
            // The buttons build while they are held - but not a press that only gave the mouse back
            // to the camera: a button counts once it has been up with the mouse the camera's.
            bool captured = _controls.Captured;
            bool place = _mouse?.IsButtonPressed(MouseButton.Left) ?? false;
            bool remove = _mouse?.IsButtonPressed(MouseButton.Right) ?? false;
            _placeArmed = captured && (_placeArmed || !place);
            _removeArmed = captured && (_removeArmed || !remove);

            int bricks = (int)_wheelTurned;
            _build.Frame(_ui, _camera, new BuildInput(
                Placing: place && _placeArmed, Removing: remove && _removeArmed,
                Turn: _turnAsked, Select: _pieceAsked, NextBrick: bricks));

            _wheelTurned -= bricks;
        }

        _pieceAsked = -1;
        _turnAsked = false;
        _ui.End();
        RefreshObstacles();
        SavePlan();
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

    /// <summary>Writes what has been built by hand to its file, if it has changed and a file was named.</summary>
    private void SavePlan()
    {
        if (_options.PlanPath is { } path && _build.Plan.Version != _planSaved)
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

    /// <summary>Makes what build mode has built solid, if it has built anything since last time.</summary>
    private void RefreshObstacles()
    {
        if (_build.Version != _obstaclesVersion)
        {
            _obstaclesVersion = _build.Version;
            _obstacles = new ObstacleField(_build.Estate.Obstacles);
            _view.Walk.Obstacles = Obstacles;
        }
    }

    private string QualityName => _quality == RenderQuality.PathTraced ? "path traced" : "fast";

    private void ToggleQuality()
    {
        if (!_renderer.SupportsPathTracing)
        {
            Log.Warn("Path tracing is not available on this GPU.");
            return;
        }

        _quality = _quality == RenderQuality.PathTraced ? RenderQuality.Fast : RenderQuality.PathTraced;
        Log.Info($"Clouds -> {QualityName}");
    }

    private void SelectRoad(int index)
    {
        if (index < RoadPreset.All.Count)
        {
            _road.TransitionTo(RoadPreset.All[index]);
            Log.Info($"Road -> {_road.Target.Name}");
        }
    }

    private void SelectWeather(int index)
    {
        if (index < WeatherPreset.All.Count)
        {
            _weather.TransitionTo(WeatherPreset.All[index]);
            Log.Info($"Weather -> {_weather.Target.Name}");
        }
    }

    private void SelectLawn(int index)
    {
        if (index < LawnPreset.All.Count)
        {
            _lawn.TransitionTo(LawnPreset.All[index]);
            Log.Info($"Lawn -> {_lawn.Target.Name}");
        }
    }

    private void UpdateTitle(double fps)
    {
        int hours = (int)_sun.TimeOfDay;
        int minutes = (int)((_sun.TimeOfDay - hours) * 60f);
        string speed = _clock.Paused ? "paused" : $"x{_clock.TimeScale:0.##}";
        string lawn = _drawLawn ? _lawn.Target.Name : "no lawn";

        _window.Title =
            $"{Title}  |  {fps:F0} fps  |  {_weather.Target.Name}, {QualityName}  |  {lawn}  |  {hours:00}:{minutes:00}  |  {speed}";
    }

    public void Dispose()
    {
        _renderer.Dispose();
        _input.Dispose();
        _window.Dispose();
    }
}
