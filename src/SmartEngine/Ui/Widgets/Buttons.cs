namespace SmartEngine.Ui.Widgets;

/// <summary>Things to click.</summary>
public static class Buttons
{
    /// <summary>A button. True in the frame it is clicked.</summary>
    public static bool Button(this UiContext ui, ReadOnlySpan<char> text) => Draw(ui, text, chosen: false);

    /// <summary>A button that shows whether what it stands for is chosen - one of a set of tools, an option that is on. True in the frame it is clicked.</summary>
    public static bool Choice(this UiContext ui, ReadOnlySpan<char> text, bool chosen) => Draw(ui, text, chosen);

    private static bool Draw(UiContext ui, ReadOnlySpan<char> text, bool chosen)
    {
        UiRect rect = ui.Next();
        UiPress press = ui.Press(ui.Id(text), rect);
        UiTheme theme = ui.Theme;
        UiColour fill = chosen
            ? (press.Hovered ? theme.AccentHover : theme.Accent)
            : press.Held ? theme.ButtonHeld : press.Hovered ? theme.ButtonHover : theme.Button;
        ui.Draw.Box(rect, fill, theme.ButtonRadius);
        ui.TextIn(rect, text, theme.TextSize, chosen ? theme.OnAccent : theme.Text);
        return press.Clicked;
    }
}
