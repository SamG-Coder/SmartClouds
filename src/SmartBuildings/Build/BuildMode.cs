using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Structure;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Ui;
using SmartEngine.Ui.Widgets;

namespace SmartBuildings.Build;

/// <summary>
/// Building in the first person: look at where a piece should go and it appears there, half
/// seen through, on the grid; one button puts it down, another takes it up, and holding either
/// while looking along lays or lifts a whole row. What piece, and of what brick, is chosen on the
/// build wheel: hold the menu key, push the mouse towards a choice, let go.
/// <para>
/// What is built is a <see cref="GridPlan"/>; <see cref="Estate"/> is the building that plan comes
/// to, together with whatever was standing already, made again whenever the plan changes, and
/// <see cref="Ghost"/> is the piece about to be placed, for drawing see-through. Build mode knows
/// how to aim, how to offer its pieces and when to put one down, and nothing about what any piece
/// is (<see cref="BuildPiece"/>). It is driven as an item in the hand is (<see cref="Hammer"/>).
/// </para>
/// </summary>
public sealed class BuildMode
{
    /// <summary>How far away a piece can be put down (m).</summary>
    private const float Reach = 9f;

    /// <summary>Which wheel is up.</summary>
    private enum Wheel
    {
        None,
        Pieces,
        Bricks,
    }

    private readonly Building[] _standing;
    private readonly Dictionary<Chunk, Building> _built = [];   // what the plan comes to, chunk by chunk
    private readonly BuildPiece[] _pieces;
    private readonly string[] _pieceNames;     // the pieces, and last "Brickwork": what the build wheel offers
    private readonly string[] _brickNames;
    private readonly UiColour[] _brickColours;
    private readonly UiColour[] _pieceColours;  // nothing for a piece; for "Brickwork", the brick in hand
    private int _piece;
    private int _brick;
    private bool _turned;
    private int _builtVersion = -1;
    private bool _wasWorking;        // a button was held last frame ...
    private BuildSpot _workedAt;     // ... and this is where it last put a piece down or took one up
    private bool _buttonsSpent;      // the buttons were used for something else (a wheel): they build again once they have been let go
    private Wheel _wheel;
    private Vector2 _pointer;        // where the wheel's pointer is, from its middle (px)
    private bool _menuWasHeld;
    private bool _useWasHeld;
    private bool _altWasHeld;
    private (int Piece, BuildSpot Spot, int Brick, int Plan) _ghostOf = (-1, default, -1, -1);

    /// <param name="standing">The buildings that are there already, and stay.</param>
    /// <param name="plan">What has been built by hand so far; nothing, if none is given.</param>
    /// <param name="alsoPaved">Says of a cell whether someone else has paved it - a footpath of the street's - so that a path built up to it meets it as it would more path (<see cref="GridPlan.ToBuilding"/>).</param>
    /// <param name="pieces">The pieces to build with; every kind there is, if none are given.</param>
    public BuildMode(IEnumerable<Building> standing, GridPlan? plan = null, Func<Cell, bool>? alsoPaved = null, params BuildPiece[] pieces)
    {
        _standing = [.. standing];
        Plan = plan ?? new GridPlan();
        Plan.AlsoPaved = alsoPaved;
        _pieces = pieces.Length > 0 ? pieces : EveryPiece();
        _pieceNames = [.. _pieces.Select(piece => piece.Name), "Brickwork"];
        _brickNames = [.. Brickwork.Kinds.Select(kind => kind.Name)];
        _brickColours = [.. Brickwork.Kinds.Select(kind => new UiColour(kind.Brickwork.Clay.X, kind.Brickwork.Clay.Y, kind.Brickwork.Clay.Z, 1f))];
        _pieceColours = new UiColour[_pieceNames.Length];
        Estate = new Estate(_standing);
        Rebuild();
    }

    /// <summary>The pieces a house is built of: floors, walls with and without openings, a garden wall, a pier.</summary>
    public static BuildPiece[] EveryPiece() =>
    [
        new FloorBuild("Floor", 0.15f, path: false),
        new FloorBuild("Path", 0.02f, path: true),
        new WallBuild("Wall", 2.57f, WallOpening.None),
        new WallBuild("Door", 2.57f, WallOpening.Door),
        new WallBuild("Window", 2.57f, WallOpening.Window),
        new WallBuild("Low wall", 0.6f, WallOpening.None),
        new PierBuild("Pier", 0.78f),
    ];

    /// <summary>What has been built by hand.</summary>
    public GridPlan Plan { get; }

    /// <summary>What the keys and buttons are called, for the hints on the screen.</summary>
    public HandKeys Keys { get; init; } = HandKeys.Usual;

    /// <summary>Everything there is: what was standing, and what the plan comes to. A new one whenever the plan has changed (see <see cref="Version"/>).</summary>
    public Estate Estate { get; private set; }

    /// <summary>Goes up whenever <see cref="Estate"/> is a new one.</summary>
    public int Version { get; private set; }

    /// <summary>
    /// The piece in hand where it is aimed, as it would be if it were put down - to be drawn half
    /// seen through - or null when there is nothing to show: a piece like it is there already, or
    /// a wheel is up, or build mode has not had a frame.
    /// </summary>
    public Estate? Ghost { get; private set; }

    /// <summary>
    /// One frame of build mode: aims, puts down or takes up what was asked, keeps <see cref="Ghost"/>
    /// in step, and draws a mark in the middle of the screen, what is in hand and - while it is up -
    /// the build wheel. Call between the interface's Begin and End.
    /// </summary>
    /// <returns>True while a wheel is up: the mouse is then steering it, not the camera.</returns>
    public bool Frame(UiContext ui, Camera camera, in HandInput input)
    {
        bool menuPressed = input.Menu && !_menuWasHeld;
        bool menuReleased = !input.Menu && _menuWasHeld;
        bool usePressed = input.Use && !_useWasHeld;
        bool altPressed = input.AltUse && !_altWasHeld;
        _menuWasHeld = input.Menu;
        _useWasHeld = input.Use;
        _altWasHeld = input.AltUse;

        if (_wheel == Wheel.None && menuPressed)
        {
            _wheel = Wheel.Pieces;
            _pointer = Vector2.Zero;
            menuPressed = false;
        }

        if (_wheel != Wheel.None)
        {
            TurnWheel(ui, in input, menuPressed, menuReleased, usePressed, altPressed);
            Ghost = null;
            _ghostOf = (-1, default, -1, -1);
            _buttonsSpent = input.Use || input.AltUse;   // the click that chose is not also a piece put down
            return true;
        }

        _turned ^= input.Turn;

        // Where the piece in hand would go, looking where the camera looks.
        BuildPiece piece = _pieces[_piece];
        var view = new BuildView(camera, ui.Size);
        BuildSpot spot = piece.Aim(Plan, view.AimAhead(Reach), _turned);

        // A held button works once where it is aimed, and again each time the aim comes to a new place.
        bool working = input.Use || input.AltUse;
        if (_buttonsSpent)
        {
            _buttonsSpent = working;
            working = false;
        }

        if (working && (!_wasWorking || spot != _workedAt))
        {
            if (input.Use)
            {
                piece.Place(Plan, spot, _brick);
            }
            else
            {
                piece.Remove(Plan, spot);
            }

            _workedAt = spot;
        }

        _wasWorking = working;
        Rebuild();

        // The piece itself, see-through, where it would be new; where one like it already
        // stands, only a pale outline of it.
        bool there = piece.IsThere(Plan, spot);
        var ghostOf = (_piece, spot, _brick, Plan.Version);
        if (ghostOf != _ghostOf)
        {
            _ghostOf = ghostOf;
            Ghost = there ? null : new Estate([new Building("About to be built", [piece.Preview(Plan, spot, _brick)])]);
        }

        UiTheme theme = ui.Theme;
        (Vector3 min, Vector3 max) = piece.Room(Plan, spot);
        view.Box(ui.Draw, min, max, 1.5f, there ? theme.Text.WithAlpha(0.5f) : theme.Accent.WithAlpha(0.8f));

        DrawMark(ui);
        DrawInHand(ui, piece);
        return false;
    }

    /// <summary>Drops whatever is half done: the wheel, a row being laid.</summary>
    public void PutAway()
    {
        _wheel = Wheel.None;
        _wasWorking = false;
        _buttonsSpent = true;
        Ghost = null;
        _ghostOf = (-1, default, -1, -1);
    }

    /// <summary>
    /// The build wheel: the pieces, and "Brickwork", which opens a second wheel of the kinds of
    /// brick. Pushing the mouse points; letting the menu key go, or the main button, chooses; the
    /// other button, or the menu key again, goes back.
    /// </summary>
    private void TurnWheel(UiContext ui, in HandInput input, bool menuPressed, bool menuReleased, bool usePressed, bool altPressed)
    {
        _pointer += input.Look;
        float far = _pointer.Length();
        if (far > Wheels.Reach)
        {
            _pointer *= Wheels.Reach / far;
        }

        Vector2 centre = 0.5f * ui.Size;
        bool pieces = _wheel == Wheel.Pieces;
        _pieceColours[^1] = _brickColours[_brick];
        int over = pieces
            ? ui.Wheel(
                centre, "BUILD", _pieceNames, _pointer, _piece, _pieceColours,
                ui.Format($"push the mouse to a piece   -   let go of {Keys.Menu}, or {Keys.Use}, to take it   -   {Keys.AltUse}: close"))
            : ui.Wheel(
                centre, "BRICKWORK", _brickNames, _pointer, _brick, _brickColours,
                ui.Format($"push the mouse to a brick   -   {Keys.Use} to take it   -   {Keys.AltUse}: back"));

        if ((menuReleased || usePressed) && over >= 0)
        {
            if (!pieces)
            {
                _brick = over;
                _wheel = Wheel.None;
            }
            else if (over < _pieces.Length)
            {
                _piece = over;
                _turned = false;
                _wheel = Wheel.None;
            }
            else
            {
                _wheel = Wheel.Bricks;   // "Brickwork": on to the kinds of brick
                _pointer = Vector2.Zero;
            }
        }
        else if (altPressed || menuPressed)
        {
            // Back: from the bricks to the pieces, from the pieces to building.
            _wheel = pieces ? Wheel.None : Wheel.Pieces;
            _pointer = Vector2.Zero;
        }
    }

    /// <summary>A small cross in the middle of the screen: where the camera looks.</summary>
    private static void DrawMark(UiContext ui)
    {
        Vector2 middle = 0.5f * ui.Size;
        UiColour colour = ui.Theme.Text.WithAlpha(0.8f);
        ui.Draw.Line(middle - new Vector2(7f, 0f), middle + new Vector2(7f, 0f), 1.5f, colour);
        ui.Draw.Line(middle - new Vector2(0f, 7f), middle + new Vector2(0f, 7f), 1.5f, colour);
    }

    /// <summary>A line above the hand's slots: the piece in hand, its brick, and what the buttons do.</summary>
    private void DrawInHand(UiContext ui, BuildPiece inHand)
    {
        UiTheme theme = ui.Theme;
        string brick = inHand.OfBrick ? Brickwork.Kinds[_brick].Name : "";
        ReadOnlySpan<char> line = ui.Format(
            $"{inHand.Name}{(inHand.OfBrick ? "  -  " : "")}{brick}{(inHand.OfBrick ? " brick" : "")}       {Keys.Menu}: build wheel     {Keys.Use}: place, hold for a row     {Keys.AltUse}: remove{(inHand.Turns ? "     " : "")}{(inHand.Turns ? Keys.Turn : "")}{(inHand.Turns ? ": turn" : "")}");
        float width = ui.Draw.Font.Measure(line, theme.SmallTextSize);
        UiRect plate = new(MathF.Round(0.5f * (ui.Size.X - width)) - 12f, ui.Size.Y - 120f, width + 24f, 26f);
        ui.Draw.Box(plate, theme.Panel, 13f);
        ui.TextIn(plate, line, theme.SmallTextSize, theme.Text);
    }

    /// <summary>
    /// Makes the estate again if the plan has changed since it was made: of everything built,
    /// only the chunks of the plan the change touched are worked out afresh - what the others
    /// came to is taken over from the estate there was.
    /// </summary>
    private void Rebuild()
    {
        if (Plan.Version == _builtVersion)
        {
            return;
        }

        _builtVersion = Plan.Version;
        foreach (Chunk chunk in Plan.TakeChanged())
        {
            if (Plan.ToBuilding(chunk) is { } building)
            {
                _built[chunk] = building;
            }
            else
            {
                _built.Remove(chunk);
            }
        }

        Estate = new Estate([.. _standing, .. _built.Values], reuse: Estate);
        Version++;
    }
}
