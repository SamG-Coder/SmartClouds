namespace SmartCore.App;

/// <summary>A named way of looking at the scene; Tab steps through them.</summary>
/// <param name="EyeHeight">Height of the camera above the ground in metres.</param>
/// <param name="PitchDegrees">Elevation of the view; negative looks down, -90 is straight down.</param>
/// <param name="FovDegrees">Vertical field of view.</param>
internal sealed record ViewPreset(string Name, float EyeHeight, float PitchDegrees, float FovDegrees)
{
    /// <summary>Standing on the lawn, looking out over it: a third sky, two thirds grass.</summary>
    public static readonly ViewPreset Standing = new("Standing", 1.6f, -12f, 70f);

    /// <summary>Head back, looking at the clouds.</summary>
    public static readonly ViewPreset LookingUp = new("Looking up", 1.6f, 42f, 70f);

    /// <summary>Looking straight down at your feet.</summary>
    public static readonly ViewPreset LookingDown = new("Looking down", 1.2f, -90f, 50f);

    /// <summary>Lying in the grass.</summary>
    public static readonly ViewPreset BladeLevel = new("Blade level", 0.12f, 4f, 60f);

    public static IReadOnlyList<ViewPreset> All { get; } = [Standing, LookingUp, LookingDown, BladeLevel];
}
