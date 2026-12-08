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
/// door looked at), <c>slot:n</c> (the item in slot n of the hand is taken in hand, 1 to 8),
/// <c>view:yaw:pitch</c> (the camera turns so many degrees right and up) and <c>wait</c>. A step
/// written <c>step*n</c> is taken n frames running. After the last step nothing more is asked, except that the
/// menu key stays as it was left.
/// </summary>
internal sealed class HandScript
{
    private readonly HandInput[] _steps;
    private readonly bool[] _doors;
    private readonly int[] _slots;
    private readonly Vector2[] _views;
    private readonly bool _menuAtEnd;
    private int _next;

    private HandScript(HandInput[] steps, bool[] doors, int[] slots, Vector2[] views, bool menuAtEnd)
    {
        _views = views;
        _steps = steps;
        _doors = doors;
        _slots = slots;
        _menuAtEnd = menuAtEnd;
    }

    /// <summary>True if the step just taken also asked for the door looked at to be opened or shut.</summary>
    public bool Door => _next > 0 && _next <= _doors.Length && _doors[_next - 1] && !_doorTaken && (_doorTaken = true);

    private bool _doorTaken;

    /// <summary>The slot of the hand (0 to 7) the step just taken asks to be taken in hand, or -1.</summary>
    public int Slot => _next > 0 && _next <= _slots.Length ? _slots[_next - 1] : -1;

    /// <summary>How far the step just taken asks the camera to turn: degrees right (x) and up (y).</summary>
    public Vector2 View => _next > 0 && _next <= _views.Length ? _views[_next - 1] : Vector2.Zero;

    /// <exception cref="ArgumentException">The text is not a script.</exception>
    public static HandScript Parse(string text)
    {
        var steps = new List<HandInput>();
        var doors = new List<bool>();
        var slots = new List<int>();
        var views = new List<Vector2>();
        bool menu = false;
        foreach (string written in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            // A step may be taken so many frames running: step*n.
            int times = 1;
            string step = written;
            int star = written.LastIndexOf('*');
            if (star > 0 && int.TryParse(written[(star + 1)..], out int many) && many > 0)
            {
                (step, times) = (written[..star], many);
            }

            bool use = false, alt = false, turn = false, door = false;
            int slot = -1;
            Vector2 view = Vector2.Zero;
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
                    case "slot" when parts.Length == 2 && int.TryParse(parts[1], out int number) && number is >= 1 and <= 8:
                        slot = number - 1;
                        break;
                    case "view" when parts.Length == 3:
                        view += new Vector2(
                            float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture));
                        break;
                    case "look" when parts.Length == 3:
                        look += new Vector2(
                            float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture));
                        break;
                    default:
                        throw new ArgumentException(
                            $"'{word}' is not a step for the hand. Steps are menu, menu-up, use, alt, turn, look:x:y, door, slot:n, view:yaw:pitch and wait.");
                }
            }

            for (int time = 0; time < times; time++)
            {
                steps.Add(new HandInput(use, alt, menu, look, turn));
                doors.Add(door);
                slots.Add(slot);
                views.Add(view);
            }
        }

        return new HandScript([.. steps], [.. doors], [.. slots], [.. views], menu);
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
