using System.Numerics;
using System.Runtime.CompilerServices;

namespace SmartEngine.Ui.Widgets;

/// <summary>Text.</summary>
public static class Labels
{
    /// <summary>A line of text.</summary>
    public static void Label(this UiContext ui, ReadOnlySpan<char> text) => Write(ui, text, ui.Theme.TextSize, ui.Theme.Text, ui.Theme.RowHeight * 0.8f);

    /// <inheritdoc cref="Label(UiContext, ReadOnlySpan{char})"/>
    public static void Label(this UiContext ui, [InterpolatedStringHandlerArgument(nameof(ui))] ref UiText text) => ui.Label(text.Text);

    /// <summary>A line of smaller, dimmer text: a hint, a caption.</summary>
    public static void Hint(this UiContext ui, ReadOnlySpan<char> text) => Write(ui, text, ui.Theme.SmallTextSize, ui.Theme.DimText, ui.Theme.RowHeight * 0.65f);

    /// <inheritdoc cref="Hint(UiContext, ReadOnlySpan{char})"/>
    public static void Hint(this UiContext ui, [InterpolatedStringHandlerArgument(nameof(ui))] ref UiText text) => ui.Hint(text.Text);

    /// <summary>The heading of a panel or of a group of things on it.</summary>
    public static void Heading(this UiContext ui, ReadOnlySpan<char> text) => Write(ui, text, ui.Theme.TextSize * 1.1f, ui.Theme.Accent, ui.Theme.RowHeight * 0.9f);

    /// <summary>Text in the middle of a rectangle, or against its left side.</summary>
    public static void TextIn(this UiContext ui, UiRect rect, ReadOnlySpan<char> text, float size, UiColour colour, bool centred = true)
    {
        float width = ui.Draw.Font.Measure(text, size);
        float x = centred ? rect.X + 0.5f * (rect.Width - width) : rect.X;
        float y = rect.Y + 0.5f * (rect.Height - ui.Draw.Font.LineHeightAt(size));
        ui.Draw.Text(new Vector2(MathF.Round(x), MathF.Round(y)), text, size, colour);
    }

    private static void Write(UiContext ui, ReadOnlySpan<char> text, float size, UiColour colour, float height) =>
        ui.TextIn(ui.Next(height), text, size, colour, centred: false);
}
