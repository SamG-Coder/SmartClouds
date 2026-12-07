using System.Runtime.CompilerServices;

namespace SmartEngine.Ui.Widgets;

/// <summary>Numbers set by dragging.</summary>
public static class Sliders
{
    /// <summary>
    /// A slider: a name and the value above a track with a handle to drag. True in a frame in which
    /// the value changed.
    /// </summary>
    /// <param name="step">The value moves in steps this large; 0 for any value.</param>
    /// <param name="format">How the value is written, e.g. "0.00"; and <paramref name="unit"/> after it.</param>
    public static bool Slider(
        this UiContext ui, ReadOnlySpan<char> name, ref float value, float least, float most, float step = 0f,
        string format = "0.00", ReadOnlySpan<char> unit = default)
    {
        UiTheme theme = ui.Theme;
        UiRect caption = ui.Next(theme.RowHeight * 0.7f);
        ui.TextIn(caption, name, theme.SmallTextSize, theme.DimText, centred: false);

        // The value, against the right side.
        int mark = ui.TextMark;
        ui.Append(value, format);
        if (!unit.IsEmpty)
        {
            ui.Append(" ");
            ui.Append(unit);
        }

        ReadOnlySpan<char> written = ui.TextFrom(mark);
        float width = ui.Draw.Font.Measure(written, theme.SmallTextSize);
        ui.TextIn(caption with { X = caption.Right - width, Width = width }, written, theme.SmallTextSize, theme.Text, centred: false);

        // The track, and the handle that is dragged along it.
        UiRect row = ui.Next(theme.RowHeight * 0.7f);
        UiPress press = ui.Press(ui.Id(name), row);
        float before = value;
        const float Handle = 14f;
        float travel = MathF.Max(row.Width - Handle, 1f);
        if (press.Held)
        {
            float share = Math.Clamp((ui.Input.Pointer.X - row.X - 0.5f * Handle) / travel, 0f, 1f);
            value = float.Lerp(least, most, share);
            if (step > 0f)
            {
                value = MathF.Round(value / step) * step;
            }

            value = Math.Clamp(value, least, most);
        }

        float at = Math.Clamp((value - least) / MathF.Max(most - least, 1e-6f), 0f, 1f);
        UiRect track = new(row.X, row.Y + 0.5f * row.Height - 3f, row.Width, 6f);
        ui.Draw.Box(track, theme.Track, 3f);
        ui.Draw.Box(track with { Width = 0.5f * Handle + travel * at }, theme.Accent.WithAlpha(0.75f), 3f);
        UiRect handle = new(row.X + travel * at, row.Y + 0.5f * row.Height - 0.5f * Handle, Handle, Handle);
        ui.Draw.Box(handle, press.Held || press.Hovered ? theme.AccentHover : theme.Accent, 0.5f * Handle);
        return value != before;
    }
}
