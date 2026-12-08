using System.Numerics;
using SmartCore.Rendering;
using SmartEngine.Graphics.Upscaling;
using SmartEngine.Ui;
using SmartEngine.Ui.Widgets;

namespace SmartCore.App;

/// <summary>What the player asked for on the settings page besides changing a setting.</summary>
/// <param name="Resume">Back to the game.</param>
/// <param name="Quit">Out of the game.</param>
/// <param name="Weather">A weather to change to (its number among the presets), or -1.</param>
/// <param name="Lawn">A lawn to change to (its number among the presets), or -1.</param>
internal readonly record struct SettingsAction(bool Resume = false, bool Quit = false, int Weather = -1, int Lawn = -1)
{
    /// <summary>Nothing asked for. (Not <c>default</c>: that would ask for the first weather and the first lawn.)</summary>
    public static readonly SettingsAction None = new(Resume: false, Quit: false, Weather: -1, Lawn: -1);
}

/// <summary>
/// The settings page: brought up with Escape once the mouse is free (the first Escape frees it),
/// in four sections - graphics, display, controls, the world. A setting changed here takes effect
/// at once where it can (the samples per pixel only when the game next starts), and is kept
/// (<see cref="SettingsStore"/>).
/// </summary>
internal sealed class SettingsScreen
{
    private enum Section { Graphics, Display, Controls, World }

    private static readonly string[] SectionNames = ["Graphics", "Display", "Controls", "World"];

    private const float Width = 760f;

    private Section _section;

    /// <summary>True while the page is up.</summary>
    public bool IsOpen { get; private set; }

    public void Open() => IsOpen = true;

    /// <summary>Brings the page up at a section, by its name (Graphics, Display, Controls, World); the first if there is none of that name.</summary>
    public void Open(string section)
    {
        int at = Array.FindIndex(SectionNames, name => string.Equals(name, section, StringComparison.OrdinalIgnoreCase));
        _section = (Section)Math.Max(at, 0);
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    /// <summary>What the page needs to know of the game to show it.</summary>
    /// <param name="Renderer">The upscalers it offers, and which can be used.</param>
    /// <param name="SamplesInUse">Samples per pixel the game was started with.</param>
    /// <param name="PathTracing">True if the clouds can be path traced on this GPU.</param>
    /// <param name="SavedTo">Where the settings are kept, or null if this run does not keep them.</param>
    /// <param name="Weathers">The weather presets' names, and the one now.</param>
    /// <param name="Lawns">The lawn presets' names, and the one now.</param>
    public readonly record struct Facts(
        Renderer Renderer, int SamplesInUse, bool PathTracing, string? SavedTo,
        IReadOnlyList<string> Weathers, string Weather, IReadOnlyList<string> Lawns, string Lawn);

    /// <summary>One frame of the page, if it is up: draws it, and changes <paramref name="settings"/> as the player does.</summary>
    public SettingsAction Frame(UiContext ui, GameSettings settings, in Facts facts)
    {
        if (!IsOpen)
        {
            return SettingsAction.None;
        }

        UiTheme theme = ui.Theme;

        // A veil over the game, and the page in the middle of it.
        ui.Draw.Box(new UiRect(0f, 0f, ui.Size.X, ui.Size.Y), theme.Panel.WithAlpha(0.45f));
        ui.Claim(new UiRect(0f, 0f, ui.Size.X, ui.Size.Y));
        Panels.Panel panel = ui.BeginPanel(new Vector2(MathF.Round(0.5f * (ui.Size.X - Width)), MathF.Max(40f, 0.08f * ui.Size.Y)), Width);
        ui.Heading("SETTINGS");

        ui.PushScope(1);
        ui.BeginRow(SectionNames.Length);
        for (int i = 0; i < SectionNames.Length; i++)
        {
            if (ui.Choice(SectionNames[i], (int)_section == i))
            {
                _section = (Section)i;
            }
        }

        ui.EndRow();
        ui.PopScope();
        ui.Separator();

        SettingsAction action = SettingsAction.None;
        switch (_section)
        {
            case Section.Graphics:
                Graphics(ui, settings, in facts);
                break;
            case Section.Display:
                Display(ui, settings);
                break;
            case Section.Controls:
                Controls(ui, settings);
                break;
            default:
                action = World(ui, settings, in facts);
                break;
        }

        ui.Separator();
        ui.Hint(facts.SavedTo is { } path ? ui.Format($"Kept in {path}") : "This run does not keep its settings.");
        ui.PushScope(9);
        ui.BeginRow(2);
        bool resume = ui.Button("Resume  (Esc)");
        bool quit = ui.Button("Quit");
        ui.EndRow();
        ui.PopScope();
        ui.EndPanel(panel);
        return action with { Resume = resume, Quit = quit };
    }

    private static void Graphics(UiContext ui, GameSettings settings, in Facts facts)
    {
        ui.Label("Upscaler - how the picture is made from the scene");
        ui.PushScope(10);

        // Those that can be used here, three to a row; then those that cannot, each with why not.
        IUpscaler? chosen = null;
        List<IUpscaler> usable = facts.Renderer.Upscalers.Where(upscaler => Renderer.WhyNot(upscaler) is null).ToList();
        for (int first = 0; first < usable.Count; first += 3)
        {
            ui.BeginRow(3);
            for (int i = first; i < Math.Min(first + 3, usable.Count); i++)
            {
                IUpscaler upscaler = usable[i];
                bool selected = string.Equals(settings.Upscaler, upscaler.Id, StringComparison.OrdinalIgnoreCase);
                chosen = selected ? upscaler : chosen;
                if (ui.Choice(upscaler.Name, selected))
                {
                    settings.Upscaler = upscaler.Id;
                }
            }

            ui.EndRow();
        }

        foreach (IGrouping<string, IUpscaler> unusable in facts.Renderer.Upscalers
                     .Where(upscaler => Renderer.WhyNot(upscaler) is not null)
                     .GroupBy(upscaler => Renderer.WhyNot(upscaler)!))
        {
            ui.Hint(ui.Format($"{string.Join(", ", unusable.Select(upscaler => upscaler.Name))}:"));
            ui.Hint(ui.Format($"    {unusable.Key}."));
        }

        ui.PopScope();
        if (chosen is not null)
        {
            ui.Hint(chosen.Description);
        }

        FrameGeneration(ui, settings, facts.Renderer);

        ui.Space(6f);
        ui.Label("Anti-aliasing - samples per pixel");
        ui.PushScope(11);
        ui.BeginRow(3);
        foreach (int samples in (ReadOnlySpan<int>)[2, 4, 8])
        {
            if (ui.Choice(ui.Format($"{samples}"), settings.Samples == samples))
            {
                settings.Samples = samples;
            }
        }

        ui.EndRow();
        ui.PopScope();
        if (settings.Samples != facts.SamplesInUse)
        {
            ui.Hint(ui.Format($"Taken up when the game next starts (now {facts.SamplesInUse})."));
        }

        ui.Space(6f);
        ui.Label("Far ground");
        settings.FarTiles = Pair(ui, 12, "Drawn into kept tiles", "Shaded", settings.FarTiles);

        ui.Label("Clouds");
        if (facts.PathTracing)
        {
            settings.PathTracedClouds = Pair(ui, 13, "Path traced", "Fast", settings.PathTracedClouds);
        }
        else
        {
            ui.Hint("Fast (path tracing needs a GPU with ray queries).");
        }
    }

    /// <summary>NVIDIA's frame generation: off, or frames shown for each one drawn - as many as this GPU can.</summary>
    private static void FrameGeneration(UiContext ui, GameSettings settings, Renderer renderer)
    {
        ui.Space(6f);
        ui.Label("Frame generation - frames shown for each one drawn (NVIDIA DLSS)");
        string? why = renderer.FrameGenerationUnavailable;
        bool started = renderer.FrameGenerationMultiplier > 1 || why is null;

        // Not started this run: any can be chosen, for the next; started, as many as the GPU can.
        int most = why is null ? renderer.MostFrameGeneration : 6;
        ui.PushScope(14);
        ui.BeginRow(most);
        for (int multiplier = 1; multiplier <= most; multiplier++)
        {
            if (ui.Choice(multiplier == 1 ? "Off" : ui.Format($"{multiplier}x"), settings.FrameGeneration == multiplier))
            {
                settings.FrameGeneration = multiplier;
            }
        }

        ui.EndRow();
        ui.PopScope();
        if (why is not null && !started && settings.FrameGeneration > 1)
        {
            ui.Hint("Taken up when the game next starts.");
        }
        else if (why is not null && settings.FrameGeneration > 1)
        {
            ui.Hint(ui.Format($"Unavailable: {why}."));
        }
        else if (settings.FrameGeneration > 1)
        {
            ui.Hint("Made between the frames drawn from their motion; vertical sync is off while it is on.");
        }
    }

    private static void Display(UiContext ui, GameSettings settings)
    {
        ui.Label("Vertical sync");
        settings.VSync = Pair(ui, 20, "On", "Off", settings.VSync);

        float fov = settings.FieldOfView;
        if (ui.Slider("Field of view (top to bottom)", ref fov, 40f, 110f, 1f, "0", "deg"))
        {
            settings.FieldOfView = fov;
        }

        float brightness = settings.Brightness;
        if (ui.Slider("Brightness", ref brightness, 0.5f, 2f, 0.05f, "0.00", "x"))
        {
            settings.Brightness = brightness;
        }

        ui.Label("Hand and menus on screen");
        settings.Hud = Pair(ui, 21, "Shown", "Hidden", settings.Hud);
    }

    private static void Controls(UiContext ui, GameSettings settings)
    {
        float sensitivity = settings.MouseSensitivity;
        if (ui.Slider("Mouse sensitivity", ref sensitivity, 0.25f, 3f, 0.05f, "0.00", "x"))
        {
            settings.MouseSensitivity = sensitivity;
        }

        ui.Space(6f);
        ui.Label("Keys");
        foreach (string line in Keys)
        {
            ui.Hint(line);
        }
    }

    private static readonly string[] Keys =
    [
        "Click - the mouse looks (Esc frees it; Esc again: this page)   -   hold right mouse - look while held",
        "W A S D - move   -   Shift - run   -   Space - jump   -   Ctrl - crouch   -   F - fly / walk   -   V - next view",
        "Flying: Space or E - up   -   Q - down   -   wheel - speed",
        "1 to 8 - take a slot in hand   -   Tab (held) - the item's wheel   -   I - the pack   -   E - a door",
        "Z / X - weather   -   F1 to F8 - lawn   -   T / G - later / earlier   -   P - pause   -   - / = - time slower / faster",
        "[ / ] - wind   -   L - lawn on / off   -   N - buildings on / off   -   C - clouds fast / path traced   -   F12 - screenshot",
    ];

    private static SettingsAction World(UiContext ui, GameSettings settings, in Facts facts)
    {
        float timeScale = settings.TimeScale;
        if (ui.Slider("Time of day: how many times faster than real", ref timeScale, 0f, 60f, 1f, "0", "x"))
        {
            settings.TimeScale = timeScale;
        }

        float wind = settings.Wind;
        if (ui.Slider("Wind over the lawn", ref wind, 0f, 4f, 0.1f, "0.0", "x"))
        {
            settings.Wind = wind;
        }

        int weather = Presets(ui, 30, "Weather", facts.Weathers, facts.Weather);
        int lawn = Presets(ui, 31, "Lawn", facts.Lawns, facts.Lawn);
        return new SettingsAction(Weather: weather, Lawn: lawn);
    }

    /// <summary>A row of presets, three to a row: the number of the one clicked, or -1.</summary>
    private static int Presets(UiContext ui, int scope, string title, IReadOnlyList<string> names, string now)
    {
        ui.Label(title);
        ui.PushScope(scope);
        int clicked = -1;
        for (int first = 0; first < names.Count; first += 3)
        {
            ui.BeginRow(3);
            for (int i = first; i < Math.Min(first + 3, names.Count); i++)
            {
                if (ui.Choice(names[i], names[i] == now))
                {
                    clicked = i;
                }
            }

            ui.EndRow();
        }

        ui.PopScope();
        return clicked;
    }

    /// <summary>Two choices side by side for a setting that is on or off: its value afterwards.</summary>
    private static bool Pair(UiContext ui, int scope, string on, string off, bool value)
    {
        ui.PushScope(scope);
        ui.BeginRow(2);
        if (ui.Choice(on, value))
        {
            value = true;
        }

        if (ui.Choice(off, !value))
        {
            value = false;
        }

        ui.EndRow();
        ui.PopScope();
        return value;
    }
}
