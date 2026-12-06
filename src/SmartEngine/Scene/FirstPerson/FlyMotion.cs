using System.Numerics;

namespace SmartEngine.Scene.FirstPerson;

/// <summary>How the camera flies.</summary>
public sealed record FlySettings
{
    /// <summary>Speed to begin with (m/s); the scroll wheel changes it.</summary>
    public float Speed { get; init; } = 4f;

    /// <summary>How many times faster it goes with the fast key, and slower with the crouch key.</summary>
    public float FastFactor { get; init; } = 6f;
    public float SlowFactor { get; init; } = 0.2f;

    /// <summary>Each notch of the scroll wheel multiplies the speed by this.</summary>
    public float SpeedStep { get; init; } = 1.25f;

    /// <summary>The slowest and fastest the scroll wheel can make it (m/s).</summary>
    public float SlowestSpeed { get; init; } = 0.05f;
    public float FastestSpeed { get; init; } = 400f;

    /// <summary>How quickly it reaches the speed asked for (1/s).</summary>
    public float Grip { get; init; } = 8f;

    /// <summary>The closest it may come to the ground (m).</summary>
    public float Clearance { get; init; } = 0.03f;
}

/// <summary>
/// Moves the camera freely: forwards along the line of sight, sideways, straight up and down,
/// gathering and losing speed smoothly. It cannot go below the ground.
/// </summary>
public sealed class FlyMotion(IGround ground, FlySettings? settings = null) : ICameraMotion
{
    public FlySettings Settings { get; set; } = settings ?? new FlySettings();

    /// <summary>Speed without the fast or slow key (m/s).</summary>
    public float Speed { get; set; } = (settings ?? new FlySettings()).Speed;

    private Vector3 _velocity;

    public void Enter(Camera camera) => _velocity = Vector3.Zero;

    public void Step(Camera camera, in CameraInput input, float seconds)
    {
        FlySettings s = Settings;
        if (input.SpeedSteps != 0f)
        {
            Speed = Math.Clamp(Speed * MathF.Pow(s.SpeedStep, input.SpeedSteps), s.SlowestSpeed, s.FastestSpeed);
        }

        Vector3 wish = camera.Right * input.Move.X + camera.Forward * input.Move.Y + Vector3.UnitY * input.Rise;
        if (wish.LengthSquared() > 1f)
        {
            wish = Vector3.Normalize(wish);
        }

        float speed = Speed * (input.Fast ? s.FastFactor : input.Crouch ? s.SlowFactor : 1f);
        _velocity += (wish * speed - _velocity) * (1f - MathF.Exp(-seconds * s.Grip));

        Vector3 position = camera.Position + _velocity * seconds;
        float floor = ground.HeightAt(new Vector2(position.X, position.Z)) + s.Clearance;
        camera.Position = position with { Y = MathF.Max(position.Y, floor) };
    }
}
