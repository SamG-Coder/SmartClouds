namespace SmartRoads.Road;

/// <summary>
/// The road's state over time: eases from whatever it looks like now to the chosen preset, so
/// that switching never pops.
/// </summary>
public sealed class RoadSystem
{
    /// <summary>Real seconds a preset change takes.</summary>
    private const float TransitionSeconds = 6f;

    private RoadSettings _from;
    private RoadSettings _to;
    private float _transitionElapsed = TransitionSeconds;

    public RoadSettings Settings { get; private set; }

    public RoadPreset Target { get; private set; }

    public RoadSystem(RoadPreset initial)
    {
        Target = initial;
        Settings = _from = _to = initial.Settings;
    }

    /// <summary>Starts a smooth change to another preset, from whatever the road looks like now.</summary>
    public void TransitionTo(RoadPreset preset)
    {
        Target = preset;
        _from = Settings;
        _to = preset.Settings;
        _transitionElapsed = 0f;
    }

    /// <param name="realSeconds">Wall-clock time since the last update.</param>
    public void Update(float realSeconds)
    {
        if (_transitionElapsed >= TransitionSeconds)
        {
            return;
        }

        _transitionElapsed = Math.Min(_transitionElapsed + realSeconds, TransitionSeconds);
        float t = _transitionElapsed / TransitionSeconds;
        Settings = RoadSettings.Lerp(_from, _to, t * t * (3f - 2f * t)); // ease in and out
    }
}
