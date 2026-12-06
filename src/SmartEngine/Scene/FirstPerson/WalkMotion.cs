using System.Numerics;

namespace SmartEngine.Scene.FirstPerson;

/// <summary>How a person walks. Every length is in metres and every time in seconds.</summary>
public sealed record WalkSettings
{
    /// <summary>Height of the eyes above the ground, standing.</summary>
    public float EyeHeight { get; init; } = 1.6f;

    /// <summary>Height of the eyes above the ground, crouching.</summary>
    public float CrouchHeight { get; init; } = 0.85f;

    /// <summary>Walking, running and crouching speeds (m/s).</summary>
    public float WalkSpeed { get; init; } = 1.6f;
    public float RunSpeed { get; init; } = 5.5f;
    public float CrouchSpeed { get; init; } = 0.9f;

    /// <summary>How quickly the walker reaches the speed asked for: on the ground, and in the air (1/s).</summary>
    public float Grip { get; init; } = 10f;
    public float AirGrip { get; init; } = 1.5f;

    /// <summary>How high a jump takes the feet.</summary>
    public float JumpHeight { get; init; } = 0.45f;

    /// <summary>Acceleration of a fall (m/s²).</summary>
    public float Gravity { get; init; } = 9.81f;

    /// <summary>The tallest step taken in stride; anything higher is a drop to fall down.</summary>
    public float StepHeight { get; init; } = 0.35f;

    /// <summary>Time the body takes to follow the feet up or down a step, and to crouch or stand.</summary>
    public float StepTime { get; init; } = 0.09f;
    public float CrouchTime { get; init; } = 0.12f;

    /// <summary>How far the head rises and falls with each step at a walk; 0 for a head that glides.</summary>
    public float Bob { get; init; } = 0.010f;

    /// <summary>How far the head moves to either side over a pair of steps; 0 for none.</summary>
    public float Sway { get; init; } = 0.003f;

    /// <summary>Length of a step at a walk; steps lengthen with speed.</summary>
    public float Stride { get; init; } = 0.72f;
}

/// <summary>
/// Moves the camera like the eyes of someone on foot: it keeps its height above the ground,
/// steps up kerbs and down them, gathers speed and loses it, runs, crouches, jumps and falls,
/// and bobs a little with each step.
/// </summary>
public sealed class WalkMotion(IGround ground, WalkSettings? settings = null) : ICameraMotion
{
    public WalkSettings Settings { get; set; } = settings ?? new WalkSettings();

    // Where the walker is. The camera is not the walker: it is the walker's eyes, which bob and
    // sway about this spot without the walker going anywhere.
    private Vector2 _spot;          // over the ground (x, z)
    private Vector2 _velocity;      // over the ground (m/s)
    private float _feet;            // height of the feet (m)
    private float _fallSpeed;       // upwards positive (m/s)
    private bool _onGround;
    private float _eyeHeight;       // above the feet, as it is now
    private float _stride;          // how far through a pair of steps, 0 to 1
    private float _bobbing;         // how much of the bob is showing, 0 to 1
    private bool _jumpHeld;

    /// <summary>True while the feet are on the ground.</summary>
    public bool OnGround => _onGround;

    public void Enter(Camera camera)
    {
        Vector3 eye = camera.Position;
        float height = ground.HeightAt(new Vector2(eye.X, eye.Z));

        // The camera is taken to be at eye level. If that puts the feet in the air, they fall;
        // if it is lower than a standing person's eyes, the walker straightens up from there.
        _spot = new Vector2(eye.X, eye.Z);
        _feet = MathF.Max(eye.Y - Settings.EyeHeight, height);
        _eyeHeight = eye.Y - _feet;
        _onGround = _feet - height < 1e-3f;
        _velocity = Vector2.Zero;
        _fallSpeed = 0f;
        _stride = 0f;
        _bobbing = 0f;
        _jumpHeld = false;
    }

    public void Step(Camera camera, in CameraInput input, float seconds)
    {
        WalkSettings s = Settings;
        Vector2 forward = new(MathF.Sin(camera.Yaw), -MathF.Cos(camera.Yaw));
        Vector2 right = new(MathF.Cos(camera.Yaw), MathF.Sin(camera.Yaw));

        // Speed: towards what is asked for, quickly on the ground, hardly at all in the air.
        Vector2 wish = right * input.Move.X + forward * input.Move.Y;
        if (wish.LengthSquared() > 1f)
        {
            wish = Vector2.Normalize(wish);
        }

        bool crouching = input.Crouch && _onGround;
        float speed = crouching ? s.CrouchSpeed : input.Fast ? s.RunSpeed : s.WalkSpeed;
        float grip = _onGround ? s.Grip : s.AirGrip;
        _velocity += (wish * speed - _velocity) * (1f - MathF.Exp(-seconds * grip));

        _spot += _velocity * seconds;
        float height = ground.HeightAt(_spot);

        // Feet: on the ground they follow it, taking steps in stride; off it they fall.
        bool jump = input.Jump && !_jumpHeld;
        _jumpHeld = input.Jump;
        if (_onGround)
        {
            if (jump)
            {
                _fallSpeed = MathF.Sqrt(2f * s.Gravity * s.JumpHeight);
                _onGround = false;
            }
            else if (_feet - height > s.StepHeight)
            {
                _onGround = false; // walked off an edge
            }
            else
            {
                _feet += (height - _feet) * (1f - MathF.Exp(-seconds / s.StepTime));
            }
        }

        if (!_onGround)
        {
            _fallSpeed -= s.Gravity * seconds;
            _feet += _fallSpeed * seconds;
            if (_feet <= height)
            {
                _feet = height;
                _fallSpeed = 0f;
                _onGround = true;
            }
        }

        // Eyes: lower when crouching.
        float eyeTarget = crouching ? s.CrouchHeight : s.EyeHeight;
        _eyeHeight += (eyeTarget - _eyeHeight) * (1f - MathF.Exp(-seconds / s.CrouchTime));

        // Head: up and down once a step, side to side once a pair of steps, while walking.
        float pace = _velocity.Length();
        float walking = _onGround ? Math.Clamp(pace / s.WalkSpeed, 0f, 1f) : 0f;
        _bobbing += (walking - _bobbing) * (1f - MathF.Exp(-seconds * 8f));
        float stride = s.Stride * (1f + 0.35f * MathF.Max(pace / s.WalkSpeed - 1f, 0f));
        _stride = (_stride + pace * seconds / (2f * stride)) % 1f;
        float bob = MathF.Abs(MathF.Sin(_stride * MathF.Tau)) * s.Bob * _bobbing;
        Vector2 sway = right * (MathF.Sin(_stride * MathF.Tau) * s.Sway * _bobbing);

        camera.Position = new Vector3(_spot.X + sway.X, _feet + _eyeHeight - bob, _spot.Y + sway.Y);
    }
}
