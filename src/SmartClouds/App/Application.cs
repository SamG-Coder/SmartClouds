using System.Diagnostics;
using Silk.NET.Input;
using Silk.NET.Input.Glfw;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using Silk.NET.Windowing.Glfw;
using SmartClouds.Clouds;
using SmartClouds.Core;
using SmartClouds.Rendering;
using SmartClouds.Scene;

namespace SmartClouds.App;

/// <summary>Owns the window, input, scene state and renderer, and runs the main loop.</summary>
internal sealed class Application : IDisposable
{
    private const string Title = "Smart Clouds";
    private const float DegreesToRadians = MathF.PI / 180f;

    /// <summary>Hours the sun moves per real second while a time-of-day key is held.</summary>
    private const float TimeOfDayKeySpeed = 1.5f;

    private readonly AppOptions _options;
    private readonly IWindow _window;
    private readonly IInputContext _input;
    private readonly IKeyboard? _keyboard;
    private readonly Renderer _renderer;

    private readonly Camera _camera = new();
    private readonly Sun _sun = new();
    private readonly SimulationClock _clock = new();
    private readonly WeatherSystem _weather;
    private readonly CameraController _cameraController;

    private RenderQuality _quality;
    private string? _pendingScreenshot;

    public Application(AppOptions options)
    {
        _options = options;
        _weather = new WeatherSystem(options.Weather);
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
        if (_keyboard is not null)
        {
            _keyboard.KeyDown += OnKeyDown;
        }

        _cameraController = new CameraController(_camera, _keyboard, mouse);

        _renderer = new Renderer(_window, options.VSync, options.Validation, options.RayTracing);
        _window.FramebufferResize += _ => _renderer.NotifyResized();

        _quality = options.Quality ?? RenderQuality.Fast;
        if (_quality == RenderQuality.PathTraced && !_renderer.SupportsPathTracing)
        {
            Log.Warn("Path tracing needs a GPU and driver with ray-query support; using the fast renderer instead.");
            _quality = RenderQuality.Fast;
        }

        Log.Info($"GPU: {_renderer.DeviceName}");
        Log.Info($"Quality: {QualityName} (R = switch)");
        Log.Info("Camera:  hold right mouse = look, WASD = move, Q/E = down/up, Shift = fast");
        Log.Info($"Weather: {string.Join(", ", WeatherPreset.All.Select((p, i) => $"{i + 1} = {p.Name}"))}");
        Log.Info("Time:    T/G = later/earlier in the day, Space = pause, -/= = slower/faster");
        Log.Info("Other:   R = fast / path traced, F12 = screenshot, Esc = quit");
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

            SceneUniforms scene = SceneUniforms.Create(_camera, _sun, _weather, (float)_clock.Time, size.X, size.Y);

            if (_renderer.DrawFrame(in scene, _weather.LastCloudMotion, _quality, screenshot))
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
        _cameraController.Update(realSeconds);
        _camera.Yaw += _options.TurnDegreesPerSecond * DegreesToRadians * realSeconds;

        if (_keyboard is not null)
        {
            if (_keyboard.IsKeyPressed(Key.T)) _sun.AdvanceHours(TimeOfDayKeySpeed * realSeconds);
            if (_keyboard.IsKeyPressed(Key.G)) _sun.AdvanceHours(-TimeOfDayKeySpeed * realSeconds);
        }

        float simulationSeconds = _clock.Advance(realSeconds);
        _sun.AdvanceHours(simulationSeconds / 3600f);
        _weather.Update(realSeconds, simulationSeconds);
    }

    private void ApplyStartOptions(AppOptions options)
    {
        if (options.TimeOfDay is { } timeOfDay) _sun.TimeOfDay = timeOfDay;
        if (options.TimeScale is { } timeScale) _clock.TimeScale = timeScale;
        if (options.YawDegrees is { } yaw) _camera.Yaw = yaw * DegreesToRadians;
        if (options.PitchDegrees is { } pitch) _camera.Pitch = Math.Clamp(pitch, -89f, 89f) * DegreesToRadians;
        if (options.FovDegrees is { } fov) _camera.FovY = Math.Clamp(fov, 10f, 140f) * DegreesToRadians;
        _clock.Paused = options.Paused;

        if (options.AdvanceSeconds > 0f)
        {
            // Wind and evolution are linear in time, so one big step equals many small ones.
            _weather.Update(0f, options.AdvanceSeconds);
        }
    }

    private void OnKeyDown(IKeyboard keyboard, Key key, int scancode)
    {
        switch (key)
        {
            case Key.Escape:
                _window.Close();
                break;
            case Key.F12:
                _pendingScreenshot = $"screenshot-{DateTime.Now:yyyyMMdd-HHmmss}.png";
                break;
            case Key.Space:
                _clock.Paused = !_clock.Paused;
                break;
            case Key.R:
                ToggleQuality();
                break;
            case Key.Minus:
                _clock.TimeScale *= 0.5f;
                break;
            case Key.Equal:
                _clock.TimeScale *= 2f;
                break;
            case >= Key.Number1 and <= Key.Number9:
                SelectWeather(key - Key.Number1);
                break;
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
        Log.Info($"Quality -> {QualityName}");
    }

    private void SelectWeather(int index)
    {
        if (index < WeatherPreset.All.Count)
        {
            _weather.TransitionTo(WeatherPreset.All[index]);
            Log.Info($"Weather -> {_weather.Target.Name}");
        }
    }

    private void UpdateTitle(double fps)
    {
        int hours = (int)_sun.TimeOfDay;
        int minutes = (int)((_sun.TimeOfDay - hours) * 60f);
        string speed = _clock.Paused ? "paused" : $"x{_clock.TimeScale:0.##}";

        _window.Title = $"{Title}  |  {fps:F0} fps  |  {QualityName}  |  {_weather.Target.Name}  |  {hours:00}:{minutes:00}  |  {speed}";
    }

    public void Dispose()
    {
        _renderer.Dispose();
        _input.Dispose();
        _window.Dispose();
    }
}
