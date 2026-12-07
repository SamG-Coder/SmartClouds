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
/// (the mouse moves so many pixels right and down) and <c>wait</c>. After the last step
/// nothing more is asked, except that the menu key stays as it was left.
/// </summary>
internal sealed class HandScript
{
    private readonly HandInput[] _steps;
    private readonly bool _menuAtEnd;
    private int _next;

    private HandScript(HandInput[] steps, bool menuAtEnd)
    {
        _steps = steps;
        _menuAtEnd = menuAtEnd;
    }

    /// <exception cref="ArgumentException">The text is not a script.</exception>
    public static HandScript Parse(string text)
    {
        var steps = new List<HandInput>();
        bool menu = false;
        foreach (string step in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            bool use = false, alt = false, turn = false;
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
                    case "look" when parts.Length == 3:
                        look += new Vector2(
                            float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture));
                        break;
                    default:
                        throw new ArgumentException(
                            $"'{word}' is not a step for the hand. Steps are menu, menu-up, use, alt, turn, look:x:y and wait.");
                }
            }

            steps.Add(new HandInput(use, alt, menu, look, turn));
        }

        return new HandScript([.. steps], menu);
    }

    /// <summary>What is asked in the next frame.</summary>
    public HandInput Next() =>
        _next < _steps.Length ? _steps[_next++] : new HandInput(Use: false, AltUse: false, _menuAtEnd, Vector2.Zero, Turn: false);
}
