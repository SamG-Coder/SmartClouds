namespace SmartClouds.Core;

/// <summary>
/// Converts real frame time into simulation time. Real clouds drift slowly, so the simulation
/// normally runs faster than real time to make their motion readable.
/// </summary>
internal sealed class SimulationClock
{
    public const float MinTimeScale = 0.25f;
    public const float MaxTimeScale = 512f;

    private float _timeScale = 10f;

    /// <summary>Simulation seconds per real second.</summary>
    public float TimeScale
    {
        get => _timeScale;
        set => _timeScale = Math.Clamp(value, MinTimeScale, MaxTimeScale);
    }

    public bool Paused { get; set; }

    /// <summary>Total simulation seconds elapsed.</summary>
    public double Time { get; private set; }

    /// <summary>Advances the clock and returns the simulation seconds that passed (0 while paused).</summary>
    public float Advance(float realSeconds)
    {
        float delta = Paused ? 0f : realSeconds * TimeScale;
        Time += delta;
        return delta;
    }
}
