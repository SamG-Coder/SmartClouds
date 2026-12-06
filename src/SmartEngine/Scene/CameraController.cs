using System.Numerics;
using Silk.NET.Input;

namespace SmartEngine.Scene;

/// <summary>Fly-camera input: hold right mouse to look, WASD to move, Q/E down/up, Shift to go fast.</summary>
public sealed class CameraController
{
    private const float LookSensitivity = 0.0025f; // radians per pixel
    private const float FastMultiplier = 10f;
    private const float MaxPitch = 89f * MathF.PI / 180f;

    private readonly Camera _camera;
    private readonly IKeyboard? _keyboard;
    private readonly IMouse? _mouse;
    private readonly float _speed;

    private Vector2 _lastMouse;
    private bool _looking;
    private bool _skipNextDelta;

    /// <param name="speed">Metres per second without Shift.</param>
    public CameraController(Camera camera, IKeyboard? keyboard, IMouse? mouse, float speed)
    {
        _camera = camera;
        _keyboard = keyboard;
        _mouse = mouse;
        _speed = speed;
    }

    public void Update(float deltaSeconds)
    {
        UpdateLook();
        UpdateMovement(deltaSeconds);
    }

    private void UpdateLook()
    {
        if (_mouse is null)
        {
            return;
        }

        Vector2 position = _mouse.Position;
        bool wantLook = _mouse.IsButtonPressed(MouseButton.Right);

        if (wantLook != _looking)
        {
            _looking = wantLook;
            _mouse.Cursor.CursorMode = wantLook ? CursorMode.Disabled : CursorMode.Normal;
            _skipNextDelta = true; // the cursor position jumps when the mode changes
        }
        else if (_looking)
        {
            if (_skipNextDelta)
            {
                _skipNextDelta = false;
            }
            else
            {
                Vector2 delta = position - _lastMouse;
                _camera.Yaw += delta.X * LookSensitivity;
                _camera.Pitch = Math.Clamp(_camera.Pitch - delta.Y * LookSensitivity, -MaxPitch, MaxPitch);
            }
        }

        _lastMouse = position;
    }

    private void UpdateMovement(float deltaSeconds)
    {
        if (_keyboard is null)
        {
            return;
        }

        Vector3 direction = Vector3.Zero;
        if (_keyboard.IsKeyPressed(Key.W)) direction += _camera.Forward;
        if (_keyboard.IsKeyPressed(Key.S)) direction -= _camera.Forward;
        if (_keyboard.IsKeyPressed(Key.D)) direction += _camera.Right;
        if (_keyboard.IsKeyPressed(Key.A)) direction -= _camera.Right;
        if (_keyboard.IsKeyPressed(Key.E)) direction += Vector3.UnitY;
        if (_keyboard.IsKeyPressed(Key.Q)) direction -= Vector3.UnitY;

        if (direction == Vector3.Zero)
        {
            return;
        }

        float speed = _speed * (_keyboard.IsKeyPressed(Key.ShiftLeft) ? FastMultiplier : 1f);
        _camera.Position += Vector3.Normalize(direction) * speed * deltaSeconds;
    }
}
