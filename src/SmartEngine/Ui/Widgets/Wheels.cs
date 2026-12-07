using System.Numerics;

namespace SmartEngine.Ui.Widgets;

/// <summary>A wheel of choices: a ring round a point, a piece of it to each choice, steered by pushing the mouse towards one.</summary>
public static class Wheels
{
    /// <summary>How far from the middle the mouse has to be pushed before it points at anything (px).</summary>
    public const float DeadZone = 34f;

    /// <summary>As far from the middle as the pointer of a wheel is let go (px): the wheel's outer edge.</summary>
    public const float Reach = 200f;

    /// <summary>Where the ring begins (px from the middle), and the round plate inside it ends a little short of.</summary>
    private const float Inner = 78f;
    private const float Hub = Inner - 6f;

    /// <summary>Room left between the pieces of the ring (px).</summary>
    private const float Gap = 5f;

    /// <summary>
    /// Draws a wheel, over everything and with the rest of the screen dimmed, and says which
    /// choice is pointed at. The wheel does not choose: whoever shows it decides what does (a
    /// key let go, a click) and acts on the number returned.
    /// </summary>
    /// <param name="centre">Its middle on the screen (px).</param>
    /// <param name="title">What is being chosen, written small in the middle.</param>
    /// <param name="names">The choices, clockwise from the top.</param>
    /// <param name="pointer">Where the wheel's pointer is, from the middle (px): the mouse's travel since the wheel came up.</param>
    /// <param name="current">The choice that is in force now, which is marked along its rim; -1 for none.</param>
    /// <param name="swatches">A colour to show with each choice, if there are as many as choices; a clear one shows nothing.</param>
    /// <param name="hint">A line under the wheel: how to choose, how to go back.</param>
    /// <returns>The number of the choice pointed at, or -1 while the pointer is near the middle.</returns>
    public static int Wheel(
        this UiContext ui, Vector2 centre, ReadOnlySpan<char> title, ReadOnlySpan<string> names, Vector2 pointer, int current,
        ReadOnlySpan<UiColour> swatches = default, ReadOnlySpan<char> hint = default)
    {
        UiTheme theme = ui.Theme;
        int count = names.Length;
        float span = MathF.Tau / count;
        float pushed = pointer.Length();
        float towards = MathF.Atan2(pointer.Y, pointer.X);

        // Which piece the pointer is pushed towards: the first is at the top.
        int over = -1;
        if (pushed > DeadZone)
        {
            float angle = towards + 0.5f * MathF.PI + 0.5f * span;
            over = (int)MathF.Floor(((angle % MathF.Tau + MathF.Tau) % MathF.Tau) / span) % count;
        }

        // The rest of the screen steps back.
        ui.Draw.Box(new UiRect(0f, 0f, ui.Size.X, ui.Size.Y), UiColour.Rgb(0, 0, 0, 0.30f));

        float labelAt = 0.5f * (Inner + Reach);
        float labelRoom = MathF.Min(2f * labelAt * MathF.Sin(0.5f * span), 150f) - 18f;
        for (int i = 0; i < count; i++)
        {
            float middle = -0.5f * MathF.PI + i * span;
            Vector2 outward = new(MathF.Cos(middle), MathF.Sin(middle));
            bool pointed = i == over;
            ui.Draw.Sector(centre, Inner, Reach, middle, 0.5f * span, pointed ? theme.Accent : theme.Panel, Gap);
            if (i == current)
            {
                // The choice in force: a line along its rim.
                ui.Draw.Sector(centre, Reach + 5f, Reach + 9f, middle, 0.5f * span, theme.Accent, Gap * Reach / (Reach + 7f));
            }

            Vector2 at = centre + outward * labelAt;
            UiColour ink = pointed ? theme.OnAccent : theme.Text;
            bool swatch = swatches.Length == count && swatches[i].A > 0f;
            Fitted(ui, new UiRect(at.X - 0.5f * labelRoom, at.Y - (swatch ? 0f : 12f), labelRoom, 24f), names[i], theme.TextSize, ink);
            if (swatch)
            {
                ui.Draw.Box(new UiRect(at.X - 14f, at.Y - 27f, 28f, 22f), swatches[i], 5f, 1.5f, ink.WithAlpha(0.55f));
            }
        }

        // The middle: what the wheel is for, and what is pointed at - or, pointing at nothing, what is in force.
        ui.Draw.Sector(centre, 0f, Hub, 0f, MathF.PI, theme.Panel, gap: 0f);
        ui.TextIn(new UiRect(centre.X - Hub, centre.Y - 31f, 2f * Hub, 16f), title, theme.SmallTextSize, theme.DimText);
        int named = over >= 0 ? over : current;
        if (named >= 0)
        {
            Fitted(
                ui, new UiRect(centre.X - Hub + 12f, centre.Y - 13f, 2f * Hub - 24f, 28f), names[named], theme.TextSize * 1.15f,
                over >= 0 ? theme.Accent : theme.Text);
        }

        // Which way the mouse has been pushed: a short arc on the edge of the middle, coming up as it leaves the centre.
        if (pushed > 4f)
        {
            UiColour mark = over >= 0 ? theme.Accent : theme.DimText.WithAlpha(MathF.Min(pushed / DeadZone, 1f));
            ui.Draw.Sector(centre, Hub - 9f, Hub - 4f, towards, 0.30f, mark, gap: 0f);
        }

        if (!hint.IsEmpty)
        {
            float width = ui.Draw.Font.Measure(hint, theme.SmallTextSize) + 28f;
            UiRect plate = new(MathF.Round(centre.X - 0.5f * width), centre.Y + Reach + 22f, width, 26f);
            ui.Draw.Box(plate, theme.Panel, 13f);
            ui.TextIn(plate, hint, theme.SmallTextSize, theme.DimText);
        }

        return over;
    }

    /// <summary>A line of text in the middle of a rectangle, made smaller if it would not fit across it.</summary>
    private static void Fitted(UiContext ui, UiRect rect, ReadOnlySpan<char> text, float size, UiColour colour)
    {
        float width = ui.Draw.Font.Measure(text, size);
        ui.TextIn(rect, text, width > rect.Width ? size * rect.Width / width : size, colour);
    }
}
