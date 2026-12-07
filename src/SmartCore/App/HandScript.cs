using System.Globalization;
using System.Numerics;
using SmartEngine.Items;

namespace SmartCore.App;

/// <summary>
/// What is asked of the item in hand, frame by frame, with nobody at the mouse: for stills and
/// tests of an item's own interface (the build wheel, say). Written as steps with commas between,
/// one step to a frame, each step one or more of these joined by '+':
/// <c>menu</c> (the menu key goes down, and stays down), <c>menu-up</c> (it comes up),
/// <c>use</c> and <c>alt</c> (the buttons, for the one frame), <c>turn</c>, <c>look:x:y</c>
/// (the mouse moves so many pixels right and down), <c>door</c> (the key that opens and shuts the
/// door looked at) and <c>wait</c>. After the last step nothing more is asked, except that the
/// menu key stays as it was left.
/// </summary>
internal sealed class HandScript
{
    private readonly HandInput[] _steps;
    private readonly bool[] _doors;
    private readonly bool _menuAtEnd;
    private int _next;

    private HandScript(HandInput[] steps, bool[] doors, bool menuAtEnd)
    {
        _steps = steps;
        _doors = doors;
        _menuAtEnd = menuAtEnd;
    }

    /// <summary>True if the step just taken also asked for the door looked at to be opened or shut.</summary>
    public bool Door => _next > 0 && _next <= _doors.Length && _doors[_next - 1] && !_doorTaken && (_doorTaken = true);

    private bool _doorTaken;

    /// <exception cref="ArgumentException">The text is not a script.</exception>
    public static HandScript Parse(string text)
    {
        var steps = new List<HandInput>();
        var doors = new List<bool>();
        bool menu = false;
        foreach (string step in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            bool use = false, alt = false, turn = false, door = false;
            Vector2 look = Vector2.Zero;
            foreach (string word in step.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = word.Split(':');
                switch (parts[0])
                {
                    case "menu":
                        menu = true;
                        break;
                    case "menu-up":
                        menu = false;
                        break;
                    case "use":
                        use = true;
                        break;
                    case "alt":
                        alt = true;
                        break;
                    case "turn":
                        turn = true;
                        break;
                    case "wait":
                        break;
                    case "door":
                        door = true;
                        break;
                    case "look" when parts.Length == 3:
                        look += new Vector2(
                            float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture));
                        break;
                    default:
                        throw new ArgumentException(
                            $"'{word}' is not a step for the hand. Steps are menu, menu-up, use, alt, turn, look:x:y, door and wait.");
                }
            }

            steps.Add(new HandInput(use, alt, menu, look, turn));
            doors.Add(door);
        }

        return new HandScript([.. steps], [.. doors], menu);
    }

    /// <summary>What is asked in the next frame.</summary>
    public HandInput Next()
    {
        _doorTaken = false;
        if (_next < _steps.Length)
        {
            return _steps[_next++];
        }

        _next = _steps.Length + 1;
        return new HandInput(Use: false, AltUse: false, _menuAtEnd, Vector2.Zero, Turn: false);
    }
}
