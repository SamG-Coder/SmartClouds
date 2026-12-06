namespace SmartEngine.Scene.FirstPerson;

/// <summary>How a <see cref="FirstPersonCamera"/> moves.</summary>
public enum CameraMode
{
    /// <summary>On foot: held to the ground.</summary>
    Walk,

    /// <summary>In flight: anywhere above the ground.</summary>
    Fly,
}

/// <summary>
/// A first-person camera put together from parts: <see cref="MouseLook"/> turns it, and
/// <see cref="WalkMotion"/> or <see cref="FlyMotion"/> moves it, whichever <see cref="Mode"/> says.
/// It is driven by <see cref="CameraInput"/>, so it does not care where the input comes from
/// (<see cref="CameraInputReader"/> reads a keyboard and a mouse).
/// </summary>
public sealed class FirstPersonCamera
{
    private CameraMode _mode;

    public FirstPersonCamera(Camera camera, IGround ground, CameraMode mode = CameraMode.Walk, WalkSettings? walk = null, FlySettings? fly = null)
    {
        Camera = camera;
        Walk = new WalkMotion(ground, walk);
        Fly = new FlyMotion(ground, fly);
        _mode = mode;
        Adopt();
    }

    public Camera Camera { get; }

    /// <summary>The parts, for changing how each behaves.</summary>
    public MouseLook Look { get; } = new();
    public WalkMotion Walk { get; }
    public FlyMotion Fly { get; }

    /// <summary>Walking or flying. Changing it hands the camera over where it is: from flight it falls to its feet.</summary>
    public CameraMode Mode
    {
        get => _mode;
        set
        {
            if (value != _mode)
            {
                _mode = value;
                Motion.Enter(Camera);
            }
        }
    }

    /// <summary>Takes off, or comes down to walk.</summary>
    public void ToggleFly() => Mode = _mode == CameraMode.Fly ? CameraMode.Walk : CameraMode.Fly;

    /// <summary>
    /// Takes the camera as it is now, at rest: call after putting it somewhere or turning it by
    /// other means than <see cref="Update"/>.
    /// </summary>
    public void Adopt()
    {
        Look.Adopt(Camera);
        Motion.Enter(Camera);
    }

    /// <summary>Turns and moves the camera for one frame.</summary>
    public void Update(in CameraInput input, float seconds)
    {
        Look.Step(Camera, input.Look, seconds);
        Motion.Step(Camera, in input, seconds);
    }

    private ICameraMotion Motion => _mode == CameraMode.Fly ? Fly : Walk;
}
