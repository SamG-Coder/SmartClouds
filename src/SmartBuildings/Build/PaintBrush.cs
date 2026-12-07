using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Finishes;
using SmartBuildings.Structure;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Ui;
using SmartEngine.Ui.Widgets;

namespace SmartBuildings.Build;

/// <summary>
/// The brush: the item that paints. With it in hand, whatever painted thing is looked at - a
/// door, the frame and architraves round it, a skirting, the lining of a wall, the top of a slab
/// or the ceiling it makes - takes the paint on
/// the brush at the main button; the other button takes the colour looked at onto the brush; the
/// menu key brings up the wheel of paints. Bare brick is not painted: it is lined first. Steps are
/// painted a square at a time: the four steps in one cell, not the whole flight.
/// </summary>
public sealed class PaintBrush(BuildMode build) : IItem
{
    /// <summary>How far away something can be painted (m).</summary>
    private const float Reach = 6f;

    private enum What
    {
        Nothing,
        BareWall,
        Door,
        Trim,
        Skirting,
        Lining,
        Floor,
        Ceiling,
        Window,
        Cornice,
        Stairs,
        UnderStairs,
        Carpet,
    }

    private readonly string[] _names = [.. Finishes.Paint.Colours.Select(paint => paint.Name)];
    private readonly UiColour[] _swatches = [.. Finishes.Paint.Colours.Select(paint => new UiColour(paint.Colour.X, paint.Colour.Y, paint.Colour.Z, 1f))];
    private bool _wheelUp;
    private Vector2 _pointer;
    private bool _menuWasHeld;
    private bool _useWasHeld;
    private bool _altWasHeld;
    private bool _buttonsSpent;

    /// <summary>The paint on the brush: its number in <see cref="Finishes.Paint.Colours"/>.</summary>
    public int Paint { get; set; } = 1;

    /// <summary>What the keys and buttons are called, for the hints on the screen.</summary>
    public HandKeys Keys { get; init; } = HandKeys.Usual;

    public string Name => "Brush";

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
            // The wheel of paints: push the mouse to one, let go.
            _pointer += input.Look;
            float far = _pointer.Length();
            if (far > Wheels.Reach)
            {
                _pointer *= Wheels.Reach / far;
            }

            int over = ui.Wheel(
                0.5f * ui.Size, "PAINT", _names, _pointer, Paint, _swatches,
                ui.Format($"push the mouse to a paint   -   let go of {Keys.Menu}, or {Keys.Use}, to take it   -   {Keys.AltUse}: close"));
            if ((menuReleased || usePressed) && over >= 0)
            {
                Paint = over;
                _wheelUp = false;
            }
            else if (altPressed || menuPressed)
            {
                _wheelUp = false;
            }

            _buttonsSpent = input.Use || input.AltUse;
            return true;
        }

        bool use = input.Use, alt = altPressed;
        if (_buttonsSpent)
        {
            _buttonsSpent = input.Use || input.AltUse;
            use = alt = false;
        }

        // What is looked at, and what the buttons do to it. Holding the main button and looking
        // along paints one thing after another.
        GridPlan plan = build.Plan;
        (What what, WallHit hit) = LookedAt(plan, camera);
        if (build.DoorLookedAt(camera, Reach) is { } door)
        {
            // A door is painted where it stands: open as well as shut.
            (what, hit) = (What.Door, new WallHit(new WallFace(door.Cell, door.Side, false), 0f, 0f, 0f, Door: true));
        }
        else if (plan.FloorLookedAt(camera.Position, camera.Forward, Reach) is { } slab && (what == What.Nothing || slab.Distance < hit.Distance))
        {
            // A slab, if it is met before any wall: its top, or - from below - the ceiling it is. (Its cell stands in for a wall's face.)
            (what, hit) = (slab.FromBelow ? What.Ceiling : What.Floor, new WallHit(new WallFace(slab.Cell, CellSide.South, false), 0f, 0f, slab.Distance, Door: false));
        }

        if (plan.StairLookedAt(camera.Position, camera.Forward, Reach) is { There: true } stair && (what == What.Nothing || stair.Distance < hit.Distance))
        {
            // A flight of stairs, if it is met first: on its steps, or under and beside them. (Its cell stands in for a wall's face.)
            (what, hit) = (stair.Under ? What.UnderStairs : What.Stairs, new WallHit(new WallFace(stair.Cell, CellSide.South, false), 0f, 0f, stair.Distance, Door: false));
        }

        // What is carpeted is not painted: the carpet is in the way.
        if ((what == What.Floor && plan.Floors[hit.Face.Cell].Covering >= 0) || (what == What.Stairs && plan.Stairs[hit.Face.Cell].Covering >= 0))
        {
            what = What.Carpet;
        }

        if (use)
        {
            Apply(plan, what, hit, Paint);
        }
        else if (alt && PaintOf(plan, what, hit) is >= 0 and var taken)
        {
            Paint = taken;
        }

        // A mark in the middle of the screen with the paint on the brush beside it, and a line saying what is looked at.
        Vector2 middle = 0.5f * ui.Size;
        ui.Draw.Line(middle - new Vector2(7f, 0f), middle + new Vector2(7f, 0f), 1.5f, theme.Text.WithAlpha(0.8f));
        ui.Draw.Line(middle - new Vector2(0f, 7f), middle + new Vector2(0f, 7f), 1.5f, theme.Text.WithAlpha(0.8f));
        ui.Draw.Box(new UiRect(middle.X + 14f, middle.Y + 14f, 18f, 18f), _swatches[Paint], 9f, 1.5f, theme.Text.WithAlpha(0.7f));

        string looked = what switch
        {
            What.Door => "a door",
            What.Trim => "a door's frame",
            What.Skirting => "a skirting",
            What.Lining => "a wall",
            What.Floor => "a slab",
            What.Ceiling => "a ceiling",
            What.Window => "a window",
            What.Cornice => "a cornice",
            What.Stairs => "stairs",
            What.UnderStairs => "the underside of stairs",
            What.Carpet => "carpet - laid and taken up with the flooring tool, not painted",
            What.BareWall => "bare brick - line it first (Finishes on the build wheel)",
            _ => "nothing to paint",
        };
        ReadOnlySpan<char> line = ui.Format(
            $"Brush  -  {_names[Paint]}       looking at {looked}       {Keys.Menu}: paints     {Keys.Use}: paint     {Keys.AltUse}: take the colour looked at");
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
        // A handle from the lower left, a ferrule, and the bristles in the paint that is on it.
        Vector2 foot = new(within.X + 0.10f * within.Width, within.Y + 0.92f * within.Height);
        Vector2 neck = new(within.X + 0.52f * within.Width, within.Y + 0.46f * within.Height);
        Vector2 tip = new(within.X + 0.86f * within.Width, within.Y + 0.10f * within.Height);
        draw.Line(foot, neck, 0.11f * within.Width, ink);
        draw.Line(neck, Vector2.Lerp(neck, tip, 0.35f), 0.26f * within.Width, ink);
        draw.Line(Vector2.Lerp(neck, tip, 0.38f), tip, 0.24f * within.Width, _swatches[Paint]);
    }

    /// <summary>What of the plan the camera looks at that can be painted, and where the look meets the wall it is on.</summary>
    private static (What What, WallHit Hit) LookedAt(GridPlan plan, Camera camera)
    {
        if (plan.LookAt(camera.Position, camera.Forward, Reach, throughWindows: false) is not { } hit)
        {
            return (What.Nothing, default);
        }

        if (hit.Door)
        {
            return (What.Door, hit);
        }

        if (hit.Window)
        {
            return (What.Window, hit);
        }

        // Round a doorway that has a door in it, the frame and its architraves.
        (Cell cell, CellSide side) = (hit.Face.Cell, hit.Face.Side);
        if (plan.Doors.ContainsKey((cell, side)) && plan.TryGetWall(cell, side, out WallPiece wall))
        {
            Coursing coursing = Brickwork.Kinds[wall.Brick].Brickwork.Coursing;
            float head = GridPlan.OpeningHeights(WallOpening.Door, coursing, wall.Height).Head;
            float beside = 0.5f * coursing.UnitWidth + Joinery.ArchitraveReach;
            if ((hit.Up <= head + Joinery.ArchitraveReach && (hit.Along < beside || hit.Along > GridPlan.CellSize - beside))
                || (hit.Up > head && hit.Up <= head + Joinery.ArchitraveReach))
            {
                return (What.Trim, hit);
            }
        }

        if (hit.Up <= Joinery.SkirtingHeight + 0.01f && plan.Skirtings.ContainsKey(hit.Face))
        {
            return (What.Skirting, hit);
        }

        if (plan.Cornices.ContainsKey(hit.Face) && plan.TryGetWall(cell, side, out WallPiece under))
        {
            Coursing courses = Brickwork.Kinds[under.Brick].Brickwork.Coursing;
            if (hit.Up >= courses.Top(courses.CoursesIn(under.Height)) - MouldingRun.CorniceReach - 0.01f)
            {
                return (What.Cornice, hit);
            }
        }

        return (plan.Linings.ContainsKey(hit.Face) ? What.Lining : What.BareWall, hit);
    }

    /// <summary>The paint something has, or -1.</summary>
    private static int PaintOf(GridPlan plan, What what, WallHit hit) => what switch
    {
        What.Door => plan.Doors[(hit.Face.Cell, hit.Face.Side)].Paint,
        What.Trim => plan.Doors[(hit.Face.Cell, hit.Face.Side)].Trim,
        What.Skirting => plan.Skirtings[hit.Face],
        What.Lining => plan.Linings[hit.Face],
        What.Floor => plan.Floors[hit.Face.Cell].TopPaint,
        What.Ceiling => plan.Floors[hit.Face.Cell].UnderPaint,
        What.Window => plan.WindowPaint(hit.Face.Cell, hit.Face.Side),
        What.Cornice => plan.Cornices[hit.Face],
        What.Stairs => plan.Stairs[hit.Face.Cell].TopPaint,
        What.UnderStairs => plan.Stairs[hit.Face.Cell].UnderPaint,
        _ => -1,
    };

    private static void Apply(GridPlan plan, What what, WallHit hit, int paint)
    {
        switch (what)
        {
            case What.Door:
                plan.PaintDoor(hit.Face.Cell, hit.Face.Side, door: paint);
                break;
            case What.Trim:
                plan.PaintDoor(hit.Face.Cell, hit.Face.Side, trim: paint);
                break;
            case What.Skirting:
                plan.SetSkirting(hit.Face, paint);
                break;
            case What.Lining:
                plan.SetLining(hit.Face, paint);
                break;
            case What.Floor or What.Ceiling:
                plan.PaintFloor(hit.Face.Cell, underside: what == What.Ceiling, paint);
                break;
            case What.Window:
                plan.PaintWindow(hit.Face.Cell, hit.Face.Side, paint);
                break;
            case What.Cornice:
                plan.SetCornice(hit.Face, paint);
                break;
            case What.Stairs or What.UnderStairs:
                plan.PaintStair(hit.Face.Cell, underside: what == What.UnderStairs, paint);
                break;
        }
    }
}
