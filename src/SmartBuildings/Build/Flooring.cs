using System.Numerics;
using SmartBuildings.Finishes;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Ui;
using SmartEngine.Ui.Widgets;

namespace SmartBuildings.Build;

/// <summary>
/// The flooring tool: the item that lays what a floor is finished with (<see cref="FloorCovering"/>) -
/// carpet, so far. With it in hand the main button lays the covering on the tool on the square
/// looked at - one cell of a slab, or the four steps of a stair in one cell - and the other takes
/// up what is there; held, either goes on from square to square. The menu key brings up the wheel
/// of coverings, which are the floor's own colours and not the paints'; the turn key takes the
/// covering looked at onto the tool.
/// </summary>
public sealed class Flooring(BuildMode build) : IItem
{
    /// <summary>How far away a floor can be covered (m).</summary>
    private const float Reach = 6f;

    private enum What
    {
        Nothing,
        Floor,
        Stairs,
        NotAFloor,
    }

    private readonly string[] _names = [.. FloorCovering.All.Select(covering => covering.Name)];
    private readonly UiColour[] _swatches = [.. FloorCovering.All.Select(covering => Shown(covering.Swatch))];
    private bool _wheelUp;
    private Vector2 _pointer;
    private bool _menuWasHeld;
    private bool _useWasHeld;
    private bool _altWasHeld;
    private bool _buttonsSpent;

    /// <summary>The covering on the tool: its number in <see cref="FloorCovering.All"/>.</summary>
    public int Covering { get; set; }

    /// <summary>What the keys and buttons are called, for the hints on the screen.</summary>
    public HandKeys Keys { get; init; } = HandKeys.Usual;

    public string Name => "Flooring";

    /// <summary>A covering's colour as the screen shows it.</summary>
    private static UiColour Shown(Vector3 colour) => new(colour.X, colour.Y, colour.Z, 1f);

    public bool InHand(UiContext ui, Camera camera, in HandInput input)
    {
        bool menuPressed = input.Menu && !_menuWasHeld;
        bool menuReleased = !input.Menu && _menuWasHeld;
        bool usePressed = input.Use && !_useWasHeld;
        bool altPressed = input.AltUse && !_altWasHeld;
        _menuWasHeld = input.Menu;
        _useWasHeld = input.Use;
        _altWasHeld = input.AltUse;
        UiTheme theme = ui.Theme;

        if (!_wheelUp && menuPressed)
        {
            _wheelUp = true;
            _pointer = Vector2.Zero;
            menuPressed = false;
        }

        if (_wheelUp)
        {
            // The wheel of coverings: push the mouse to one, let go.
            _pointer += input.Look;
            float far = _pointer.Length();
            if (far > Wheels.Reach)
            {
                _pointer *= Wheels.Reach / far;
            }

            int over = ui.Wheel(
                0.5f * ui.Size, "CARPET", _names, _pointer, Covering, _swatches,
                ui.Format($"push the mouse to a carpet   -   let go of {Keys.Menu}, or {Keys.Use}, to take it   -   {Keys.AltUse}: close"));
            if ((menuReleased || usePressed) && over >= 0)
            {
                Covering = over;
                _wheelUp = false;
            }
            else if (altPressed || menuPressed)
            {
                _wheelUp = false;
            }

            _buttonsSpent = input.Use || input.AltUse;
            return true;
        }

        bool use = input.Use, alt = input.AltUse;
        if (_buttonsSpent)
        {
            _buttonsSpent = input.Use || input.AltUse;
            use = alt = false;
        }

        // The square looked at, and what the buttons do to it. Held, a button goes on from square to square.
        GridPlan plan = build.Plan;
        (What what, Cell cell) = LookedAt(plan, camera);
        int there = what switch
        {
            What.Floor => plan.Floors[cell].Covering,
            What.Stairs => plan.Stairs[cell].Covering,
            _ => -1,
        };

        if (use || alt)
        {
            int lay = use ? Covering : -1;
            if (what == What.Floor)
            {
                plan.CoverFloor(cell, lay);
            }
            else if (what == What.Stairs)
            {
                plan.CoverStair(cell, lay);
            }
        }
        else if (input.Turn && there >= 0)
        {
            Covering = there;
        }

        // A mark in the middle of the screen with the covering on the tool beside it, and a line saying what is looked at.
        Vector2 middle = 0.5f * ui.Size;
        ui.Draw.Line(middle - new Vector2(7f, 0f), middle + new Vector2(7f, 0f), 1.5f, theme.Text.WithAlpha(0.8f));
        ui.Draw.Line(middle - new Vector2(0f, 7f), middle + new Vector2(0f, 7f), 1.5f, theme.Text.WithAlpha(0.8f));
        ui.Draw.Box(new UiRect(middle.X + 14f, middle.Y + 14f, 18f, 18f), _swatches[Covering], 4f, 1.5f, theme.Text.WithAlpha(0.7f));

        string looked = what switch
        {
            What.Floor => there >= 0 ? $"a floor carpeted in {_names[there]}" : "a bare floor",
            What.Stairs => there >= 0 ? $"steps carpeted in {_names[there]}" : "bare steps",
            What.NotAFloor => "a path or a roof - nothing is laid on those",
            _ => "no floor",
        };
        ReadOnlySpan<char> line = ui.Format(
            $"Flooring  -  {_names[Covering]} carpet       looking at {looked}       {Keys.Menu}: carpets     {Keys.Use}: lay     {Keys.AltUse}: take up     {Keys.Turn}: take the one looked at");
        float width = ui.Draw.Font.Measure(line, theme.SmallTextSize);
        UiRect plate = new(MathF.Round(0.5f * (ui.Size.X - width)) - 12f, ui.Size.Y - 120f, width + 24f, 26f);
        ui.Draw.Box(plate, theme.Panel, 13f);
        ui.TextIn(plate, line, theme.SmallTextSize, theme.Text);
        return false;
    }

    public void PutAway()
    {
        _wheelUp = false;
        _buttonsSpent = true;
    }

    public void DrawIcon(UiDrawList draw, UiRect within, UiColour ink)
    {
        // A roll of carpet with a length of it rolled out, in the covering that is on the tool.
        float w = within.Width, h = within.Height;
        UiColour pile = _swatches[Covering];
        draw.Box(new UiRect(within.X + 0.04f * w, within.Y + 0.66f * h, 0.92f * w, 0.20f * h), pile, 0.04f * h, 1f, ink);
        draw.Box(new UiRect(within.X + 0.46f * w, within.Y + 0.20f * h, 0.50f * w, 0.50f * h), pile, 0.25f * h, 1.5f, ink);
        draw.Box(new UiRect(within.X + 0.62f * w, within.Y + 0.36f * h, 0.18f * w, 0.18f * h), ink, 0.09f * h);
    }

    /// <summary>The square of floor or of stair the camera looks down on, if nothing stands in the way.</summary>
    private static (What What, Cell Cell) LookedAt(GridPlan plan, Camera camera)
    {
        float wall = plan.LookAt(camera.Position, camera.Forward, Reach, throughWindows: false) is { } hit ? hit.Distance : float.MaxValue;
        (What what, Cell cell, float distance) = (What.Nothing, default, wall);
        if (plan.FloorLookedAt(camera.Position, camera.Forward, Reach) is { FromBelow: false } slab && slab.Distance < distance)
        {
            (what, cell, distance) = (plan.CanCoverFloor(slab.Cell) ? What.Floor : What.NotAFloor, slab.Cell, slab.Distance);
        }

        if (plan.StairLookedAt(camera.Position, camera.Forward, Reach) is { There: true, Under: false } stair && stair.Distance < distance)
        {
            (what, cell) = (What.Stairs, stair.Cell);
        }

        return (what, cell);
    }
}
