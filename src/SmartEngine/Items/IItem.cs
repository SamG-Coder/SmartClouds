using System.Numerics;
using SmartEngine.Scene;
using SmartEngine.Ui;

namespace SmartEngine.Items;

/// <summary>What the player asks of the thing in hand in one frame, whatever keys and buttons that came from.</summary>
/// <param name="Use">The main button is held.</param>
/// <param name="AltUse">The other button is held.</param>
/// <param name="Menu">The key that brings up the item's own menu is held.</param>
/// <param name="Look">How far the mouse has moved since last frame (px): for an item whose menu is steered with it.</param>
/// <param name="Turn">The key that turns what is in hand was pressed this frame.</param>
public readonly record struct HandInput(bool Use, bool AltUse, bool Menu, Vector2 Look, bool Turn);

/// <summary>
/// What the keys and buttons behind a <see cref="HandInput"/> are called, for an item that tells
/// the player what does what. Whoever reads the keyboard says; these are the usual ones.
/// </summary>
public sealed record HandKeys(string Use = "left click", string AltUse = "right click", string Menu = "Tab", string Turn = "R")
{
    public static HandKeys Usual { get; } = new();
}

/// <summary>
/// Something that can be held in the hand and used: a hammer, a tool, anything. An item is given
/// each frame it is in hand, with what the player is asking of it, and does whatever it does -
/// in the world, and on the screen. The hand knows nothing else about its items
/// (<see cref="Hand"/>), so a new one is one more class.
/// </summary>
public interface IItem
{
    /// <summary>What the item is called on its slot.</summary>
    string Name { get; }

    /// <summary>
    /// One frame in hand. Call between the interface's Begin and End.
    /// </summary>
    /// <returns>True if the item is using the mouse itself this frame (it has a menu up): the camera should then not turn with it.</returns>
    bool InHand(UiContext ui, Camera camera, in HandInput input);

    /// <summary>The item is being put away: whatever it had half done is dropped.</summary>
    void PutAway();

    /// <summary>Draws a small picture of the item for its slot.</summary>
    /// <param name="within">The room there is for it (px).</param>
    /// <param name="ink">The colour to draw it in.</param>
    void DrawIcon(UiDrawList draw, UiRect within, UiColour ink);
}
