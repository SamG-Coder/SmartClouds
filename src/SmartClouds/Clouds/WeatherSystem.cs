using System.Numerics;

namespace SmartClouds.Clouds;

/// <summary>
/// Makes the sky dynamic. Each update it:
/// <list type="bullet">
/// <item>eases the rendered <see cref="Settings"/> towards the <see cref="Target"/> preset, and</item>
/// <item>moves every noise field by the wind. The fields move at slightly different velocities,
/// so clouds do not just slide across the sky: they build, change shape and dissolve.</item>
/// </list>
/// The drifts are positions (integrated velocity), so changing the wind never makes clouds jump.
/// </summary>
internal sealed class WeatherSystem
{
    /// <summary>Real seconds a preset change takes.</summary>
    private const float TransitionSeconds = 10f;

    /// <summary>How fast the cloud shapes churn vertically, metres per second.</summary>
    private const float ShapeEvolutionSpeed = 0.7f;

    /// <summary>How fast the fine wisps rise through the clouds, metres per second.</summary>
    private const float DetailRiseSpeed = 1.6f;

    private const float DegreesToRadians = MathF.PI / 180f;

    private WeatherValues _from;
    private WeatherValues _to;
    private float _transitionElapsed = TransitionSeconds;

    private Vector3 _shapeDrift;
    private Vector3 _detailDrift;
    private Vector2 _coverageDriftA;
    private Vector2 _coverageDriftB;
    private Vector2 _highDrift;

    public CloudSettings Settings { get; } = new();

    public WeatherPreset Target { get; private set; }

    /// <summary>Offset of the shape noise in metres.</summary>
    public Vector3 ShapeDrift => _shapeDrift;

    /// <summary>Offset of the detail noise in metres.</summary>
    public Vector3 DetailDrift => _detailDrift;

    /// <summary>Offsets of the two coverage fields, in weather-map tiles.</summary>
    public Vector2 CoverageDriftA => _coverageDriftA;

    /// <inheritdoc cref="CoverageDriftA"/>
    public Vector2 CoverageDriftB => _coverageDriftB;

    /// <summary>Offset of the high cloud layer in metres.</summary>
    public Vector2 HighDrift => _highDrift;

    /// <summary>How far the main cloud layer was carried by the wind during the last update, in metres.</summary>
    public Vector3 LastCloudMotion { get; private set; }

    public WeatherSystem(WeatherPreset initial)
    {
        Target = initial;
        _from = _to = WeatherValues.From(initial);
        _to.ApplyTo(Settings);
    }

    /// <summary>Starts a smooth change to another preset, from whatever the sky looks like now.</summary>
    public void TransitionTo(WeatherPreset preset)
    {
        Target = preset;
        _from = WeatherValues.From(Settings);
        _to = WeatherValues.From(preset);
        _transitionElapsed = 0f;
    }

    /// <param name="realSeconds">Wall-clock time since the last update; drives preset transitions.</param>
    /// <param name="simulationSeconds">Simulated time since the last update; drives wind and evolution.</param>
    public void Update(float realSeconds, float simulationSeconds)
    {
        Blend(realSeconds);
        Advect(simulationSeconds);
    }

    /// <summary>
    /// Transitions take a fixed time and then stop exactly on the target, so that a paused sky is
    /// truly unchanging (the path tracer relies on that to keep refining its image).
    /// </summary>
    private void Blend(float realSeconds)
    {
        if (_transitionElapsed >= TransitionSeconds)
        {
            return;
        }

        _transitionElapsed = Math.Min(_transitionElapsed + realSeconds, TransitionSeconds);
        float t = _transitionElapsed / TransitionSeconds;
        WeatherValues.Lerp(_from, _to, t * t * (3f - 2f * t)).ApplyTo(Settings); // ease in and out
    }

    private void Advect(float seconds)
    {
        CloudSettings s = Settings;
        Vector2 wind = Direction(s.WindDirection) * s.WindSpeed;
        LastCloudMotion = new Vector3(wind.X, 0f, wind.Y) * seconds;

        // Noise is sampled at (position + drift), so moving the clouds downwind means moving the drift upwind.
        Vector2 shapeStep = -wind * seconds;
        _shapeDrift += new Vector3(shapeStep.X, -ShapeEvolutionSpeed * seconds, shapeStep.Y);

        // Wisps travel a little faster than the body of the cloud and rise through it.
        Vector2 detailStep = shapeStep * 1.25f;
        _detailDrift += new Vector3(detailStep.X, -DetailRiseSpeed * seconds, detailStep.Y);

        // Two coverage fields: one moves with the clouds, the other slower and at an angle.
        // Where they overlap clouds form; as they slide apart the clouds thin out again.
        _coverageDriftA += shapeStep / s.WeatherTile;
        _coverageDriftB += -Direction(s.WindDirection + 25f * DegreesToRadians) * s.WindSpeed * 0.7f * seconds / s.WeatherTile;

        // Winds aloft are stronger and veer with height.
        _highDrift += -Direction(s.WindDirection + 35f * DegreesToRadians) * s.WindSpeed * 1.8f * seconds;

        // Every field repeats, so wrapping keeps the numbers small without any visible effect.
        _shapeDrift = Wrap(_shapeDrift, s.ShapeTile);
        _detailDrift = Wrap(_detailDrift, s.DetailTile);
        _coverageDriftA = Wrap(_coverageDriftA, 1f);
        _coverageDriftB = Wrap(_coverageDriftB, 1f);
        _highDrift = Wrap(_highDrift, s.HighTile);
    }

    private static Vector2 Direction(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    private static float Wrap(float value, float period) => value - period * MathF.Floor(value / period);

    private static Vector2 Wrap(Vector2 v, float period) => new(Wrap(v.X, period), Wrap(v.Y, period));

    private static Vector3 Wrap(Vector3 v, float period) => new(Wrap(v.X, period), Wrap(v.Y, period), Wrap(v.Z, period));

    /// <summary>The settings a preset drives, as plain numbers that can be blended.</summary>
    private readonly record struct WeatherValues(
        float Coverage,
        float CloudType,
        float Density,
        float WindSpeed,
        float WindDirection,
        float CirrusAmount,
        float RippleAmount)
    {
        public static WeatherValues From(WeatherPreset preset) => new(
            preset.Coverage, preset.CloudType, preset.Density, preset.WindSpeed,
            preset.WindDirectionDegrees * DegreesToRadians, preset.CirrusAmount, preset.RippleAmount);

        public static WeatherValues From(CloudSettings settings) => new(
            settings.Coverage, settings.CloudType, settings.Density, settings.WindSpeed,
            settings.WindDirection, settings.CirrusAmount, settings.RippleAmount);

        public static WeatherValues Lerp(in WeatherValues a, in WeatherValues b, float t) => new(
            float.Lerp(a.Coverage, b.Coverage, t),
            float.Lerp(a.CloudType, b.CloudType, t),
            float.Lerp(a.Density, b.Density, t),
            float.Lerp(a.WindSpeed, b.WindSpeed, t),
            a.WindDirection + MathF.IEEERemainder(b.WindDirection - a.WindDirection, 2f * MathF.PI) * t, // shortest way round
            float.Lerp(a.CirrusAmount, b.CirrusAmount, t),
            float.Lerp(a.RippleAmount, b.RippleAmount, t));

        public void ApplyTo(CloudSettings settings)
        {
            settings.Coverage = Coverage;
            settings.CloudType = CloudType;
            settings.Density = Density;
            settings.WindSpeed = WindSpeed;
            settings.WindDirection = WindDirection;
            settings.CirrusAmount = CirrusAmount;
            settings.RippleAmount = RippleAmount;
        }
    }
}
