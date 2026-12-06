namespace SmartEngine.Scene.FirstPerson;

/// <summary>
/// Turns the camera with the mouse. The view does not snap to the mouse but catches up with it
/// over a few hundredths of a second, which takes the jitter out of a hand without feeling slow.
/// </summary>
public sealed class MouseLook
{
    /// <summary>The steepest the view may look up or down (radians): straight up, straight down. The camera stays level there.</summary>
    public const float SteepestPitch = MathF.PI / 2f;

    /// <summary>Radians the view turns for each pixel the mouse travels.</summary>
    public float Sensitivity { get; set; } = 0.0022f;

    /// <summary>Seconds the view takes to catch up with the mouse; 0 follows it at once.</summary>
    public float Smoothing { get; set; } = 0.025f;

    // Where the view is heading; the camera follows.
    private float _yaw;
    private float _pitch;

    /// <summary>Takes the camera's direction as it is: call after turning the camera by other means.</summary>
    public void Adopt(Camera camera)
    {
        _yaw = camera.Yaw;
        _pitch = camera.Pitch;
    }

    /// <summary>Turns the view by so many radians: to the right, and upwards.</summary>
    public void Turn(float right, float up = 0f)
    {
        _yaw += right;
        _pitch = Math.Clamp(_pitch + up, -SteepestPitch, SteepestPitch);
    }

    /// <param name="travel">How far the mouse has moved since the last step, in pixels: x to the right, y downwards.</param>
    public void Step(Camera camera, System.Numerics.Vector2 travel, float seconds)
    {
        Turn(travel.X * Sensitivity, -travel.Y * Sensitivity);

        float follow = Smoothing <= 0f ? 1f : 1f - MathF.Exp(-seconds / Smoothing);
        camera.Yaw += (_yaw - camera.Yaw) * follow;
        camera.Pitch += (_pitch - camera.Pitch) * follow;
    }
}
