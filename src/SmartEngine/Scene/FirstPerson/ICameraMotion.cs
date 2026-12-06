namespace SmartEngine.Scene.FirstPerson;

/// <summary>
/// A way of moving a camera about: on foot, in flight. <see cref="FirstPersonCamera"/> has one of
/// each and hands the camera from one to the other.
/// </summary>
public interface ICameraMotion
{
    /// <summary>Takes over the camera where it is and as it is, at rest.</summary>
    void Enter(Camera camera);

    /// <summary>Moves the camera for one frame.</summary>
    void Step(Camera camera, in CameraInput input, float seconds);
}
