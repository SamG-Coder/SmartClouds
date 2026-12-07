using System.Numerics;
using Silk.NET.Input;

namespace SmartEngine.Scene.FirstPerson;

/// <summary>
/// Turns keyboard and mouse into <see cref="CameraInput"/>. The mouse looks around in two ways:
/// click in the window and it belongs to the camera (the pointer disappears) until
/// <see cref="Release"/> is called; or hold the look button and it looks only while held.
/// </summary>
public sealed class CameraInputReader
{
    private readonly IKeyboard? _keyboard;
    private readonly IMouse? _mouse;
    private readonly CameraBindings _bindings;

    private Vector2 _lastMouse;
    private bool _looking;
    private bool _skipNextDelta;
    private float _scrolled;

    public CameraInputReader(IKeyboard? keyboard, IMouse? mouse, CameraBindings? bindings = null)
    {
        _keyboard = keyboard;
        _mouse = mouse;
        _bindings = bindings ?? new CameraBindings();

        if (mouse is not null)
        {
            mouse.MouseDown += (_, button) =>
            {
                if (button == _bindings.Capture && CaptureOnClick)
                {
                    Capture();
                }
            };
            mouse.Scroll += (_, wheel) => _scrolled += wheel.Y;
        }
    }

    /// <summary>
    /// True (as it is unless set) if a click in the window gives the mouse to the camera. Set it to false
    /// while the pointer is needed for something else - a user interface - and looking is by the held button only.
    /// </summary>
    public bool CaptureOnClick { get; set; } = true;

    /// <summary>True while the mouse belongs to the camera.</summary>
    public bool Captured { get; private set; }

    /// <summary>Gives the mouse to the camera: the pointer disappears and every movement turns the view.</summary>
    public void Capture() => Captured = _mouse is not null;

    /// <summary>Gives the mouse back.</summary>
    public void Release() => Captured = false;

    /// <summary>What is wanted right now. Call once a frame: mouse travel and scrolling are counted since the last call.</summary>
    public CameraInput Read()
    {
        Vector2 look = ReadLook();
        float scrolled = _scrolled;
        _scrolled = 0f;

        if (_keyboard is null)
        {
            return new CameraInput(look, Vector2.Zero, 0f, false, false, false, scrolled);
        }

        // The jump key also rises: when flying there is nothing to jump from.
        bool jump = _keyboard.IsKeyPressed(_bindings.Jump);
        Vector2 move = new(Axis(_bindings.Right, _bindings.Left), Axis(_bindings.Forward, _bindings.Back));
        float rise = Math.Clamp(Axis(_bindings.Up, _bindings.Down) + (jump ? 1f : 0f), -1f, 1f);
        return new CameraInput(
            look, move, rise, _keyboard.IsKeyPressed(_bindings.Fast), _keyboard.IsKeyPressed(_bindings.Crouch), jump, scrolled);
    }

    private float Axis(Key positive, Key negative) =>
        (_keyboard!.IsKeyPressed(positive) ? 1f : 0f) - (_keyboard.IsKeyPressed(negative) ? 1f : 0f);

    private Vector2 ReadLook()
    {
        if (_mouse is null)
        {
            return Vector2.Zero;
        }

        Vector2 position = _mouse.Position;
        bool wantLook = Captured || _mouse.IsButtonPressed(_bindings.LookWhileHeld);
        Vector2 travel = Vector2.Zero;

        if (wantLook != _looking)
        {
            _looking = wantLook;
            _mouse.Cursor.CursorMode = wantLook ? CursorMode.Disabled : CursorMode.Normal;
            _skipNextDelta = true; // the pointer's position jumps when it is hidden or shown
        }
        else if (_looking)
        {
            if (_skipNextDelta)
            {
                _skipNextDelta = false;
            }
            else
            {
                travel = position - _lastMouse;
            }
        }

        _lastMouse = position;
        return travel;
    }
}
