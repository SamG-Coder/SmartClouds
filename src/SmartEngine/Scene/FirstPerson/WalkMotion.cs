using System.Numerics;
using SmartEngine.Scene.Collision;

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

    /// <summary>Time the eyes take to follow the feet up or down a step, and to crouch or stand.</summary>
    public float StepTime { get; init; } = 0.10f;
    public float CrouchTime { get; init; } = 0.12f;

    /// <summary>How far the head rises and falls with each step at a walk; 0 for a head that glides.</summary>
    public float Bob { get; init; } = 0.010f;

    /// <summary>How far the head moves to either side over a pair of steps; 0 for none.</summary>
    public float Sway { get; init; } = 0.003f;

    /// <summary>Length of a step at a walk; steps lengthen with speed.</summary>
    public float Stride { get; init; } = 0.72f;

    /// <summary>
    /// How much a slope slows the walker: on ground that rises or falls so much per metre, the pace
    /// is one over one plus this many times that. A flight of stairs (0.57) is taken at under half the
    /// pace of level ground, as people take them.
    /// </summary>
    public float SlopeSlows { get; init; } = 2.0f;

    /// <summary>... and a little less going down than going up.</summary>
    public float DownhillSlows { get; init; } = 1.5f;

    /// <summary>Half the width of the body: how near the eyes come to a wall.</summary>
    public float Radius { get; init; } = 0.22f;

    /// <summary>How far the top of the head is above the eyes.</summary>
    public float HeadRoom { get; init; } = 0.12f;
}

/// <summary>
/// Moves the camera like the eyes of someone on foot: it keeps its height above the ground,
/// steps up kerbs and down them, climbs stairs as a slope and more slowly than it walks on the
/// level, gathers speed and loses it, runs, crouches, jumps and falls, and bobs a little with each step. What is solid stops it: it slides along walls, steps up
/// onto what is low enough, and can jump onto what a jump reaches.
/// </summary>
public sealed class WalkMotion(IGround ground, WalkSettings? settings = null) : ICameraMotion
{
    public WalkSettings Settings { get; set; } = settings ?? new WalkSettings();

    /// <summary>What stands in the way and can be stood on, besides the ground. Nothing unless set.</summary>
    public IObstacles Obstacles { get; set; } = ObstacleField.Empty;

    // Where the walker is. The camera is not the walker: it is the walker's eyes, which bob and
    // sway about this spot without the walker going anywhere.
    private Vector2 _spot;          // over the ground (x, z)
    private Vector2 _velocity;      // over the ground (m/s)
    private float _feet;            // height of the feet (m)
    private float _eyesBehind;      // how far the eyes have still to go to catch up with a step the feet took (m): the feet take a step at once, the eyes glide after
    private float _pace = 1f;       // the share of its level pace the ground lets the walker keep: less on a slope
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
        float height = FloorAt(new Vector2(eye.X, eye.Z), eye.Y - Settings.EyeHeight + Settings.StepHeight);

        // The camera is taken to be at eye level. If that puts the feet in the air, they fall;
        // if it is lower than a standing person's eyes, the walker straightens up from there.
        _spot = new Vector2(eye.X, eye.Z);
        _feet = MathF.Max(eye.Y - Settings.EyeHeight, height);
        _eyeHeight = eye.Y - _feet;
        _onGround = _feet - height < 1e-3f;
        _velocity = Vector2.Zero;
        _fallSpeed = 0f;
        _eyesBehind = 0f;
        _pace = 1f;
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

        // How steeply the ground rises the way the walker wants to go: a slope, or a flight of stairs, slows the pace.
        float slope = 0f;
        if (_onGround && wish.LengthSquared() > 1e-6f)
        {
            const float Ahead = 0.12f;
            Vector2 way = Vector2.Normalize(wish) * Ahead;
            float reach = _feet + s.StepHeight;
            slope = Math.Clamp((FloorAt(_spot + way, reach) - FloorAt(_spot - way, reach)) / (2f * Ahead), -1f, 1f);
        }

        float slowed = 1f / (1f + (slope > 0f ? s.SlopeSlows : s.DownhillSlows) * MathF.Abs(slope));
        _pace += (slowed - _pace) * (1f - MathF.Exp(-seconds * 6f));

        bool crouching = input.Crouch && _onGround;
        float speed = (crouching ? s.CrouchSpeed : input.Fast ? s.RunSpeed : s.WalkSpeed) * _pace;
        float grip = _onGround ? s.Grip : s.AirGrip;
        _velocity += (wish * speed - _velocity) * (1f - MathF.Exp(-seconds * grip));

        // Over the ground, as far as nothing solid is in the way; what is, takes the speed that ran into it.
        Vector2 wanted = _spot + _velocity * seconds;
        Vector2 reached = Obstacles.Move(_spot, wanted, s.Radius, _feet + s.StepHeight, _feet + _eyeHeight + s.HeadRoom);
        if (reached != wanted && seconds > 0f)
        {
            _velocity = (reached - _spot) / seconds;
        }

        _spot = reached;
        float height = FloorAt(_spot, _feet + s.StepHeight);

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
                // The feet take the step at once - they are where the ground is, for whatever stops the
                // body or lets it by - and the eyes are left that far behind, to glide after them.
                _eyesBehind = Math.Clamp(_eyesBehind + _feet - height, -s.StepHeight, s.StepHeight);
                _feet = height;
            }
        }

        if (!_onGround)
        {
            _fallSpeed -= s.Gravity * seconds;
            _feet += _fallSpeed * seconds;

            // A head that meets something overhead goes no higher.
            float ceiling = Obstacles.CeilingAt(_spot, _feet + s.StepHeight) - _eyeHeight - s.HeadRoom;
            if (_feet > ceiling && _fallSpeed > 0f)
            {
                _feet = MathF.Max(ceiling, height);
                _fallSpeed = 0f;
            }
            if (_feet <= height)
            {
                _feet = height;
                _fallSpeed = 0f;
                _onGround = true;
            }
        }

        // Eyes: lower when crouching; and catching up with whatever step the feet have taken.
        float eyeTarget = crouching ? s.CrouchHeight : s.EyeHeight;
        _eyeHeight += (eyeTarget - _eyeHeight) * (1f - MathF.Exp(-seconds / s.CrouchTime));
        _eyesBehind *= MathF.Exp(-seconds / s.StepTime);

        // Head: up and down once a step, side to side once a pair of steps, while walking.
        float pace = _velocity.Length();
        float walking = _onGround ? Math.Clamp(pace / (s.WalkSpeed * _pace), 0f, 1f) : 0f;
        _bobbing += (walking - _bobbing) * (1f - MathF.Exp(-seconds * 8f));

        // (On a slope the steps are shorter: on stairs, one to a tread.)
        float stride = s.Stride * (1f + 0.35f * MathF.Max(pace / s.WalkSpeed - 1f, 0f)) * (0.25f + 0.75f * _pace);
        _stride = (_stride + pace * seconds / (2f * stride)) % 1f;
        float bob = MathF.Abs(MathF.Sin(_stride * MathF.Tau)) * s.Bob * _bobbing;
        Vector2 sway = right * (MathF.Sin(_stride * MathF.Tau) * s.Sway * _bobbing);

        camera.Position = new Vector3(_spot.X + sway.X, _feet + _eyesBehind + _eyeHeight - bob, _spot.Y + sway.Y);
    }

    /// <summary>What is underfoot at a spot: the ground, or whatever stands on it that is no higher than <paramref name="reach"/>.</summary>
    private float FloorAt(Vector2 spot, float reach) => MathF.Max(ground.HeightAt(spot), Obstacles.FloorAt(spot, reach));
}
