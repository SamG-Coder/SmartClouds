using System.Runtime.CompilerServices;

namespace SmartEngine.Ui;

/// <summary>
/// Text put together where it is used: <c>ui.Label($"{length:0.00} m")</c>. The compiler hands the
/// pieces of such a string to this type one by one, and they are written straight into the
/// interface's own buffer, so no string is ever made - a label can show a number that changes
/// every frame at no cost in memory.
/// </summary>
[InterpolatedStringHandler]
public ref struct UiText
{
    private readonly UiContext _ui;
    private readonly int _mark;

    public UiText(int literalLength, int formattedCount, UiContext ui)
    {
        _ui = ui;
        _mark = ui.TextMark;
    }

    public readonly void AppendLiteral(string text) => _ui.Append(text);

    public readonly void AppendFormatted(string? text) => _ui.Append(text);

    public readonly void AppendFormatted(ReadOnlySpan<char> text) => _ui.Append(text);

    public readonly void AppendFormatted<T>(T value) where T : ISpanFormattable => _ui.Append(value, default);

    public readonly void AppendFormatted<T>(T value, string? format) where T : ISpanFormattable => _ui.Append(value, format);

    /// <summary>The text, good until the end of the frame.</summary>
    public readonly ReadOnlySpan<char> Text => _ui.TextFrom(_mark);
}
