using System.Numerics;

namespace SmartEngine.Scene.FirstPerson;

/// <summary>
/// What the person at the controls wants this frame, whatever device it came from. The camera's
/// parts (<see cref="MouseLook"/>, <see cref="WalkMotion"/>, <see cref="FlyMotion"/>) only ever
/// see this, so they know nothing of keyboards and mice.
/// </summary>
/// <param name="Look">How far the view should turn: x to the right, y downwards, in pixels of mouse travel.</param>
/// <param name="Move">Where to go: x = to the right, y = forwards, each from -1 to 1.</param>
/// <param name="Rise">Straight up (1) or down (-1); only flying uses it.</param>
/// <param name="Fast">Run, or fly fast.</param>
/// <param name="Crouch">Crouch, or fly slowly.</param>
/// <param name="Jump">Jump; walking only.</param>
/// <param name="SpeedSteps">Notches the flying speed should go up (positive) or down by.</param>
public readonly record struct CameraInput(
    Vector2 Look, Vector2 Move, float Rise, bool Fast, bool Crouch, bool Jump, float SpeedSteps);
