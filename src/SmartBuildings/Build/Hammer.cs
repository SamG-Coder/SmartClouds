using System.Numerics;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Ui;

namespace SmartBuildings.Build;

/// <summary>
/// The hammer: the item that builds. With it in hand the player is in build mode
/// (<see cref="BuildMode"/>): the main button puts the piece in hand down, the other takes one
/// up, the menu key brings up the build wheel. Put away, the world is just the world again.
/// </summary>
public sealed class Hammer(BuildMode build) : IItem
{
    /// <summary>What the hammer builds with, and on.</summary>
    public BuildMode Build { get; } = build;

    public string Name => "Hammer";

    public bool InHand(UiContext ui, Camera camera, in HandInput input) => Build.Frame(ui, camera, in input);

    public void PutAway() => Build.PutAway();

    public void DrawIcon(UiDrawList draw, UiRect within, UiColour ink)
    {
        // A handle from the lower left to the upper right, and a head across the top of it.
        Vector2 foot = new(within.X + 0.12f * within.Width, within.Y + 0.92f * within.Height);
        Vector2 top = new(within.X + 0.66f * within.Width, within.Y + 0.30f * within.Height);
        Vector2 across = Vector2.Normalize(new Vector2(top.Y - foot.Y, foot.X - top.X)) * (0.34f * within.Width);
        draw.Line(foot, top, 0.11f * within.Width, ink);
        draw.Line(top - across, top + across, 0.30f * within.Width, ink);
    }
}
