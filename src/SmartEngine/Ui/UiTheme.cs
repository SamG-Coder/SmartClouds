namespace SmartEngine.Ui;

/// <summary>How the user interface looks: every size and colour its widgets use. Sizes are in pixels.</summary>
public sealed record UiTheme
{
    public float TextSize { get; init; } = 15f;
    public float SmallTextSize { get; init; } = 12f;

    /// <summary>Height of a row: a button, a slider, a line of text.</summary>
    public float RowHeight { get; init; } = 28f;

    /// <summary>Room between a panel's edge and what is in it, and between one thing and the next.</summary>
    public float Padding { get; init; } = 10f;
    public float Spacing { get; init; } = 6f;

    /// <summary>Radius of the corners of panels and of buttons.</summary>
    public float PanelRadius { get; init; } = 8f;
    public float ButtonRadius { get; init; } = 5f;

    public UiColour Panel { get; init; } = UiColour.Rgb(22, 24, 28, 0.90f);
    public UiColour PanelEdge { get; init; } = UiColour.Rgb(255, 255, 255, 0.10f);
    public UiColour Text { get; init; } = UiColour.Rgb(236, 238, 242);
    public UiColour DimText { get; init; } = UiColour.Rgb(160, 166, 176);
    public UiColour Button { get; init; } = UiColour.Rgb(58, 62, 70);
    public UiColour ButtonHover { get; init; } = UiColour.Rgb(76, 81, 92);
    public UiColour ButtonHeld { get; init; } = UiColour.Rgb(46, 49, 56);
    public UiColour Accent { get; init; } = UiColour.Rgb(232, 142, 62);
    public UiColour AccentHover { get; init; } = UiColour.Rgb(244, 160, 84);
    public UiColour OnAccent { get; init; } = UiColour.Rgb(24, 18, 12);
    public UiColour Track { get; init; } = UiColour.Rgb(40, 43, 49);

    /// <summary>Dark panels with a warm accent: readable over grass, sky and brick alike.</summary>
    public static UiTheme Dark { get; } = new();
}
