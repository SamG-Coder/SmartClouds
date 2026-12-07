using System.Numerics;

namespace SmartEngine.Ui;

/// <summary>What the pointer is doing to one widget this frame.</summary>
/// <param name="Hovered">It is over the widget.</param>
/// <param name="Held">Its button went down on the widget and is still down.</param>
/// <param name="Clicked">Its button has just come up over the widget it went down on.</param>
public readonly record struct UiPress(bool Hovered, bool Held, bool Clicked);

/// <summary>
/// The user interface, made afresh every frame: between <see cref="Begin"/> and <see cref="End"/>
/// the program says what there is - a panel, a button, a slider - and each call both draws the
/// thing and says what the user did to it. Nothing is kept from frame to frame but which widget
/// the pointer is holding, so there is no tree to build, keep in step or tear down.
/// <para>
/// The widgets themselves are not here: each is a small function in <c>Ui/Widgets</c> written
/// against the three things this class offers - where the next thing goes (<see cref="Next"/>),
/// what the pointer is doing to it (<see cref="Press"/>), and something to draw with
/// (<see cref="Draw"/>). A new widget is one more such function.
/// </para>
/// </summary>
public sealed class UiContext(UiFont font)
{
    /// <summary>A place things are being laid out in: down it, one under the other, or across it in columns.</summary>
    private struct Layout
    {
        public UiRect Bounds;
        public Vector2 Cursor;
        public int Columns;      // 0 = things go one under the other; otherwise across, in this many equal columns
        public float RowHeight;
    }

    private Layout[] _layouts = new Layout[16];
    private int _depth;
    private uint[] _scopes = new uint[16];
    private int _scopeDepth;
    private char[] _text = new char[2048];
    private int _textLength;
    private uint _active;
    private bool _wasDown;

    public UiDrawList Draw { get; } = new(font);

    public UiTheme Theme { get; set; } = UiTheme.Dark;

    public UiInput Input { get; private set; }

    /// <summary>The pointer's button went down this frame, or came up.</summary>
    public bool PointerPressed { get; private set; }
    public bool PointerReleased { get; private set; }

    /// <summary>
    /// True if the pointer is over something of the user interface's, or holding one of its widgets:
    /// whatever lies behind should then leave the pointer alone. Known as far as the interface has
    /// been declared this frame.
    /// </summary>
    public bool PointerOverUi { get; private set; }

    public Vector2 Size => Draw.Size;

    /// <summary>Starts a frame of interface on a surface of a size (px).</summary>
    public void Begin(in UiInput input, Vector2 size)
    {
        Input = input;
        PointerPressed = input.Present && input.Down && !_wasDown;
        PointerReleased = _wasDown && !(input.Present && input.Down);
        _wasDown = input.Present && input.Down;
        PointerOverUi = _active != 0;
        _depth = 0;
        _scopeDepth = 0;
        _textLength = 0;
        Draw.Clear(size);
    }

    /// <summary>Ends the frame: <see cref="Draw"/> now holds everything to put on screen.</summary>
    public void End()
    {
        if (!_wasDown)
        {
            _active = 0;
        }
    }

    // ---- Which widget is which ----

    /// <summary>A number for a widget, from its name and from the scopes it lies in. It only has to differ from its neighbours'.</summary>
    public uint Id(ReadOnlySpan<char> name)
    {
        uint hash = _scopeDepth > 0 ? _scopes[_scopeDepth - 1] : 2166136261u;
        foreach (char character in name)
        {
            hash = (hash ^ character) * 16777619u;
        }

        return hash == 0 ? 1u : hash;
    }

    /// <summary>From now until <see cref="PopScope"/>, widgets of the same name as others elsewhere are told apart by this number (a row of a list, say).</summary>
    public void PushScope(int number)
    {
        if (_scopeDepth == _scopes.Length)
        {
            Array.Resize(ref _scopes, _scopes.Length * 2);
        }

        uint outer = _scopeDepth > 0 ? _scopes[_scopeDepth - 1] : 2166136261u;
        _scopes[_scopeDepth++] = (outer ^ (uint)number) * 16777619u;
    }

    public void PopScope() => _scopeDepth--;

    // ---- What the pointer is doing ----

    /// <summary>What the pointer is doing to the widget that occupies a rectangle.</summary>
    public UiPress Press(uint id, UiRect rect)
    {
        bool over = Input.Present && rect.Contains(Input.Pointer);
        bool hovered = over && (_active == 0 || _active == id);
        if (hovered && PointerPressed)
        {
            _active = id;
        }

        bool held = _active == id;
        if (over || held)
        {
            PointerOverUi = true;
        }

        return new UiPress(hovered, held, held && PointerReleased && over);
    }

    /// <summary>Says that a rectangle belongs to the interface: the pointer over it is not over the world.</summary>
    public void Claim(UiRect rect)
    {
        if (Input.Present && rect.Contains(Input.Pointer))
        {
            PointerOverUi = true;
        }
    }

    // ---- Where things go ----

    /// <summary>Starts laying things out one under the other within a rectangle.</summary>
    public void BeginColumn(UiRect bounds) => Push(new Layout { Bounds = bounds, Cursor = new Vector2(bounds.X, bounds.Y) });

    /// <summary>Ends the column and returns how far down it was filled (px from its top).</summary>
    public float EndColumn()
    {
        Layout column = _layouts[--_depth];
        return MathF.Max(column.Cursor.Y - Theme.Spacing - column.Bounds.Y, 0f);
    }

    /// <summary>Starts a row of so many equal columns in the current column; the next things go across it.</summary>
    public void BeginRow(int columns, float height = 0f)
    {
        height = height > 0f ? height : Theme.RowHeight;
        UiRect row = Next(height);
        Push(new Layout { Bounds = row, Cursor = new Vector2(row.X, row.Y), Columns = Math.Max(columns, 1), RowHeight = height });
    }

    public void EndRow() => _depth--;

    /// <summary>The rectangle for the next thing: the full width of a column and so high, or the next cell of a row.</summary>
    public UiRect Next(float height = 0f)
    {
        ref Layout layout = ref _layouts[_depth - 1];
        if (layout.Columns > 0)
        {
            float width = (layout.Bounds.Width - Theme.Spacing * (layout.Columns - 1)) / layout.Columns;
            UiRect cell = new(layout.Cursor.X, layout.Bounds.Y, width, layout.RowHeight);
            layout.Cursor.X += width + Theme.Spacing;
            return cell;
        }

        height = height > 0f ? height : Theme.RowHeight;
        UiRect rect = new(layout.Bounds.X, layout.Cursor.Y, layout.Bounds.Width, height);
        layout.Cursor.Y += height + Theme.Spacing;
        return rect;
    }

    private void Push(Layout layout)
    {
        if (_depth == _layouts.Length)
        {
            Array.Resize(ref _layouts, _layouts.Length * 2);
        }

        _layouts[_depth++] = layout;
    }

    // ---- Text put together on the spot ----
    // Widgets take text as characters, not strings; UiText (an interpolated-string handler) writes
    // "$"{value:0.0} m"" straight into this buffer, so that showing a number costs no memory.

    /// <summary>Text put together on the spot, as characters that are good until the end of the frame: <c>ui.Format($"{width:0.00} m")</c>.</summary>
    public ReadOnlySpan<char> Format([System.Runtime.CompilerServices.InterpolatedStringHandlerArgument("")] ref UiText text) => text.Text;

    internal int TextMark => _textLength;

    internal ReadOnlySpan<char> TextFrom(int mark) => _text.AsSpan(mark, _textLength - mark);

    internal void Append(ReadOnlySpan<char> text)
    {
        Reserve(text.Length);
        text.CopyTo(_text.AsSpan(_textLength));
        _textLength += text.Length;
    }

    internal void Append<T>(T value, ReadOnlySpan<char> format) where T : ISpanFormattable
    {
        Reserve(32);
        int written;
        while (!value.TryFormat(_text.AsSpan(_textLength), out written, format, System.Globalization.CultureInfo.InvariantCulture))
        {
            Reserve(_text.Length);
        }

        _textLength += written;
    }

    private void Reserve(int more)
    {
        if (_textLength + more > _text.Length)
        {
            Array.Resize(ref _text, Math.Max(_text.Length * 2, _textLength + more));
        }
    }
}
