using System.Numerics;
using System.Runtime.CompilerServices;

namespace SmartEngine.Ui.Widgets;

/// <summary>Panels: a dark sheet with things on it, as tall as what is put on it.</summary>
public static class Panels
{
    /// <summary>What <see cref="BeginPanel"/> hands back for <see cref="EndPanel"/>.</summary>
    public readonly record struct Panel(int Box, Vector2 Position, float Width);

    /// <summary>Starts a panel with its top left corner at a point; everything until <see cref="EndPanel"/> goes onto it, one thing under the other.</summary>
    public static Panel BeginPanel(this UiContext ui, Vector2 position, float width)
    {
        int box = ui.Draw.ReserveBox();
        float padding = ui.Theme.Padding;
        ui.BeginColumn(new UiRect(position.X + padding, position.Y + padding, width - 2f * padding, 1e6f));
        return new Panel(box, position, width);
    }

    /// <summary>Ends the panel: now that its height is known, its sheet is drawn under what was put on it. Returns the panel's rectangle.</summary>
    public static UiRect EndPanel(this UiContext ui, Panel panel)
    {
        float height = ui.EndColumn() + 2f * ui.Theme.Padding;
        UiRect rect = new(panel.Position.X, panel.Position.Y, panel.Width, height);
        ui.Draw.SetBox(panel.Box, rect, ui.Theme.Panel, ui.Theme.PanelRadius, 1f, ui.Theme.PanelEdge);
        ui.Claim(rect);
        return rect;
    }

    /// <summary>A thin line across the panel, between one group of things and the next.</summary>
    public static void Separator(this UiContext ui)
    {
        UiRect rect = ui.Next(1f);
        ui.Draw.Box(rect, ui.Theme.PanelEdge);
    }

    /// <summary>Empty room, so many pixels high.</summary>
    public static void Space(this UiContext ui, float height) => ui.Next(MathF.Max(height - ui.Theme.Spacing, 0.01f));
}
