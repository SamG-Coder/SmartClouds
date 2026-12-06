using Silk.NET.Input;

namespace SmartEngine.Scene.FirstPerson;

/// <summary>Which keys and buttons do what. The defaults are the ones most games use.</summary>
public sealed record CameraBindings
{
    public Key Forward { get; init; } = Key.W;
    public Key Back { get; init; } = Key.S;
    public Key Left { get; init; } = Key.A;
    public Key Right { get; init; } = Key.D;

    /// <summary>Jump when walking; rise when flying.</summary>
    public Key Jump { get; init; } = Key.Space;

    /// <summary>Rise and sink when flying.</summary>
    public Key Up { get; init; } = Key.E;
    public Key Down { get; init; } = Key.Q;

    /// <summary>Run when walking; go fast when flying.</summary>
    public Key Fast { get; init; } = Key.ShiftLeft;

    /// <summary>Crouch when walking; go slowly when flying.</summary>
    public Key Crouch { get; init; } = Key.ControlLeft;

    /// <summary>Clicking this button in the window gives the mouse to the camera until it is released.</summary>
    public MouseButton Capture { get; init; } = MouseButton.Left;

    /// <summary>Holding this button looks around without giving the mouse away.</summary>
    public MouseButton LookWhileHeld { get; init; } = MouseButton.Right;
}
