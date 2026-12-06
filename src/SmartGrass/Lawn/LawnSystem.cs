namespace SmartGrass.Lawn;

/// <summary>
/// Makes the lawn change over time: eases the rendered <see cref="Settings"/> towards the
/// <see cref="Target"/> preset, so a parched lawn greens up (or a green one dries out) in front of
/// the camera instead of being swapped for another.
/// </summary>
public sealed class LawnSystem
{
    /// <summary>Real seconds a preset change takes.</summary>
    private const float TransitionSeconds = 8f;

    private LawnValues _from;
    private LawnValues _to;
    private float _transitionElapsed = TransitionSeconds;

    public LawnSettings Settings { get; } = new();

    public LawnPreset Target { get; private set; }

    public LawnSystem(LawnPreset initial)
    {
        Target = initial;
        _from = _to = LawnValues.From(initial);
        _to.ApplyTo(Settings);
    }

    /// <summary>Starts a smooth change to another preset, from whatever the lawn looks like now.</summary>
    public void TransitionTo(LawnPreset preset)
    {
        Target = preset;
        _from = LawnValues.From(Settings);
        _to = LawnValues.From(preset);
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
        LawnValues.Lerp(_from, _to, t * t * (3f - 2f * t)).ApplyTo(Settings); // ease in and out
    }

    /// <summary>The settings a preset drives, as plain numbers that can be blended.</summary>
    private readonly record struct LawnValues(
        float Vitality, float Cover, float Patchiness, float BladeLength, float Thatch, float Weeds)
    {
        public static LawnValues From(LawnPreset preset) => new(
            preset.Vitality, preset.Cover, preset.Patchiness, preset.BladeLength, preset.Thatch, preset.Weeds);

        public static LawnValues From(LawnSettings settings) => new(
            settings.Vitality, settings.Cover, settings.Patchiness, settings.BladeLength, settings.Thatch, settings.Weeds);

        public static LawnValues Lerp(in LawnValues a, in LawnValues b, float t) => new(
            float.Lerp(a.Vitality, b.Vitality, t),
            float.Lerp(a.Cover, b.Cover, t),
            float.Lerp(a.Patchiness, b.Patchiness, t),
            float.Lerp(a.BladeLength, b.BladeLength, t),
            float.Lerp(a.Thatch, b.Thatch, t),
            float.Lerp(a.Weeds, b.Weeds, t));

        public void ApplyTo(LawnSettings settings)
        {
            settings.Vitality = Vitality;
            settings.Cover = Cover;
            settings.Patchiness = Patchiness;
            settings.BladeLength = BladeLength;
            settings.Thatch = Thatch;
            settings.Weeds = Weeds;
        }
    }
}
