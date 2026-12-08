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
/// build wheel: hold the menu key, push the mouse towards a choice, let go. The wheel has the
/// pieces a building is made of on it, and three things that open a wheel of their own: openings
/// (a doorway, a door, a window), finishes (a wall's lining, a skirting) and the kinds of brick.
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

    /// <summary>How near a door has to be to be opened or shut (m).</summary>
    private const float ArmsLength = 3.2f;

    /// <summary>The colour of what cannot be done: a piece that cannot go where it is aimed, and the reason.</summary>
    private static readonly UiColour Refused = UiColour.Rgb(232, 84, 70);

    /// <summary>One thing on a wheel: a piece to take in hand, a kind of brick, or more to choose from.</summary>
    private sealed record Entry(string Name, BuildPiece? Piece = null, Menu? More = null, int Brick = -1);

    /// <summary>A wheel of things to choose from.</summary>
    private sealed class Menu(string title, Entry[] entries)
    {
        public string Title { get; } = title;

        public Entry[] Entries { get; } = entries;

        public string[] Names { get; } = [.. entries.Select(entry => entry.Name)];

        public UiColour[] Swatches { get; } = new UiColour[entries.Length];
    }

    private readonly Building[] _standing;
    private readonly Dictionary<Chunk, Building> _built = [];   // what the plan comes to, chunk by chunk
    private readonly Menu _top;
    private readonly List<Menu> _wheels = [];   // the wheels that are up: the build wheel, and whatever it has opened, the last on top
    private readonly UiColour[] _brickColours;
    private BuildPiece _piece;
    private int _brick;
    private bool _turned;
    private int _builtVersion = -1;
    private bool _wasWorking;        // a button was held last frame ...
    private BuildSpot _workedAt;     // ... and this is where it last put a piece down or took one up
    private bool _buttonsSpent;      // the buttons were used for something else (a wheel): they build again once they have been let go
    private Vector2 _pointer;        // where the wheel's pointer is, from its middle (px)
    private bool _menuWasHeld;
    private bool _useWasHeld;
    private bool _altWasHeld;
    private (BuildPiece? Piece, BuildSpot Spot, int Brick, int Plan, float Ground) _ghostOf;
    private (BuildPiece? Piece, BuildSpot Spot, int Plan, bool Removing) _refusedOf;   // what the refusal below was worked out for
    private string? _refused;
    private string? _said;                                           // the last refusal to take a piece away ...
    private (BuildPiece? Piece, BuildSpot Spot, int Plan) _saidAt;   // ... what it was said of ...
    private float _saidFor;                                          // ... and how much longer it is said (s)

    /// <summary>How long it goes on being said why a piece could not be taken away (s).</summary>
    private const float SaidSeconds = 2.5f;

    /// <param name="standing">The buildings that are there already, and stay.</param>
    /// <param name="plan">What has been built by hand so far; nothing, if none is given.</param>
    /// <param name="alsoPaved">Says of a cell whether someone else has paved it - a footpath of the street's - so that a path built up to it meets it as it would more path (<see cref="GridPlan.AlsoPaved"/>).</param>
    /// <param name="pieces">The pieces to build with, all on the one wheel; if none are given, every kind there is, as <see cref="BuildMode"/> sorts them.</param>
    public BuildMode(IEnumerable<Building> standing, GridPlan? plan = null, Func<Cell, bool>? alsoPaved = null, params BuildPiece[] pieces)
    {
        _standing = [.. standing];
        Plan = plan ?? new GridPlan();
        Plan.AlsoPaved = alsoPaved;

        _brickColours = [.. Brickwork.Kinds.Select(kind => new UiColour(kind.Brickwork.Clay.X, kind.Brickwork.Clay.Y, kind.Brickwork.Clay.Z, 1f))];
        var bricks = new Menu("BRICKWORK", [.. Brickwork.Kinds.Select((kind, number) => new Entry(kind.Name, Brick: number))]);
        _brickColours.CopyTo(bricks.Swatches, 0);
        static Entry Take(BuildPiece piece) => new(piece.Name, piece);
        Entry[] top = pieces.Length > 0
            ? [.. pieces.Select(Take), new Entry("Brickwork", More: bricks)]
            :
            [
                Take(new FloorBuild("Floor", 0.15f, path: false)),
                Take(new FloorBuild("Path", 0.02f, path: true)),
                Take(new StairBuild("Stairs")),
                Take(new RoofBuild("Roof")),
                Take(new WallBuild("Wall", 2.57f, WallOpening.None)),
                new Entry("Openings", More: new Menu("OPENINGS",
                [
                    Take(new DoorBuild("Door", 2.57f)),
                    Take(new WallBuild("Doorway", 2.57f, WallOpening.Door)),
                    Take(new WallBuild("Window", 2.57f, WallOpening.Window)),
                ])),
                new Entry("Finishes", More: new Menu("FINISHES",
                [
                    Take(new FinishBuild("Wallpaper", WallFinish.Lining, paint: 1)),
                    Take(new FinishBuild("Skirting", WallFinish.Skirting, paint: 0)),
                    Take(new FinishBuild("Cornice", WallFinish.Cornice, paint: 0)),
                ])),
                Take(new WallBuild("Low wall", 0.6f, WallOpening.None)),
                Take(new PierBuild("Pier", 0.78f)),
                new Entry("Brickwork", More: bricks),
            ];
        _top = new Menu("BUILD", top);
        _piece = Pieces(_top).First();
        Estate = new Estate(_standing);
        Rebuild();
    }

    /// <summary>Every kind of piece there is to build with: floors, stairs, walls with and without openings, a door, a garden wall, a pier, a wall's lining, a skirting.</summary>
    public static BuildPiece[] EveryPiece() => [.. Pieces(new BuildMode([])._top)];

    private static IEnumerable<BuildPiece> Pieces(Menu menu) =>
        menu.Entries.SelectMany(entry => entry.Piece is { } piece ? [piece] : entry.More is { } more ? Pieces(more) : []);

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

    /// <summary>The piece in hand.</summary>
    public BuildPiece InHand => _piece;

    /// <summary>Why what is aimed at cannot be done - a slab with nothing to rest on, a wall the roof needs - as it is said on screen; null while nothing is refused.</summary>
    public string? Refusal { get; private set; }

    /// <summary>
    /// Keeps <see cref="Estate"/> in step with the plan, whoever changed it - a brush as well as
    /// the hammer - and moves on the doors that are swinging. Call once a frame.
    /// </summary>
    public void Update(float seconds)
    {
        _saidFor = MathF.Max(_saidFor - seconds, 0f);
        Plan.SwingDoors(seconds);
        Rebuild();
    }

    /// <summary>Opens the door that is looked at from close by, or shuts it.</summary>
    /// <returns>True if there was one.</returns>
    public bool Interact(Camera camera) =>
        DoorLookedAt(camera, ArmsLength, throughOpenDoors: false) is { } door && Plan.ToggleDoor(door.Cell, door.Side);

    /// <summary>
    /// The door that is looked at: the door itself, wherever it has swung to, or its doorway.
    /// Null if the first thing the look meets within reach is not a door.
    /// </summary>
    /// <param name="throughOpenDoors">True for the doorway of a door that stands open not to count: what is beyond it is looked at.</param>
    public (Cell Cell, CellSide Side)? DoorLookedAt(Camera camera, float reach, bool throughOpenDoors = true)
    {
        Vector3 eye = camera.Position, look = camera.Forward;

        // The doors themselves, as they stand now: the nearest the look meets.
        Board? door = null;
        float doorAt = reach;
        foreach (Building building in Estate.BuildingsNear(eye, reach))
        {
            foreach (Part part in building.Parts)
            {
                if (part is Board { Solid: true } board && board.Meets(eye, look) is { } far && far < doorAt)
                {
                    (door, doorAt) = (board, far);
                }
            }
        }

        // ... unless a wall is met first; and a wall that is met may be a doorway.
        WallHit? wall = Plan.LookAt(eye, look, reach, throughOpenDoors);
        if (door is not null && (wall is not { } before || before.Door || doorAt <= before.Distance))
        {
            Vector2 hingeOrEdge = new(door.Corner.X, door.Corner.Z);
            return Plan.DoorBy(hingeOrEdge, hingeOrEdge + door.Along * door.Length, Plan.LevelAt(door.Corner));
        }

        return wall is { Door: true } hit ? (hit.Face.Cell, hit.Face.Side) : null;
    }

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

        if (_wheels.Count == 0 && menuPressed)
        {
            _wheels.Add(_top);
            _pointer = Vector2.Zero;
            menuPressed = false;
        }

        if (_wheels.Count > 0)
        {
            TurnWheel(ui, in input, menuPressed, menuReleased, usePressed, altPressed);
            Ghost = null;
            _ghostOf = default;
            _buttonsSpent = input.Use || input.AltUse;   // the click that chose is not also a piece put down
            return true;
        }

        _turned ^= input.Turn;

        // Where the piece in hand would go, looking where the camera looks - if anywhere.
        BuildPiece piece = _piece;
        var view = new BuildView(camera, ui.Size);
        var aim = new BuildAim(camera.Position, camera.Forward, view.AimAhead(Reach, Plan.Terrain), Reach, _turned);
        BuildSpot? aimed = piece.Aim(Plan, in aim);

        bool working = input.Use || input.AltUse;
        if (_buttonsSpent)
        {
            _buttonsSpent = working;
            working = false;
        }

        string? refused = null;
        if (aimed is { } spot)
        {
            // A held button works once where it is aimed, and again each time the aim comes to a
            // new place - unless the piece cannot go there, or what is there cannot be taken away.
            if (working && (!_wasWorking || spot != _workedAt))
            {
                if (input.Use && piece.Refusal(Plan, spot) is null)
                {
                    piece.Place(Plan, spot, _brick, in aim);
                }
                else if (input.AltUse && piece.CannotRemove(Plan, spot) is null)
                {
                    piece.Remove(Plan, spot);
                }

                _workedAt = spot;
            }

            Rebuild();

            // The piece itself, see-through, where it would be new; where one like it already
            // stands, only a pale outline of it; and where it cannot go, an outline in red and the reason.
            // (Asked again only when what is aimed at changes, or the plan does: what rests on what can take some working out.)
            bool there = piece.IsThere(Plan, spot);
            var refusedOf = (piece, spot, Plan.Version, there && input.AltUse);
            if (refusedOf != _refusedOf)
            {
                _refusedOf = refusedOf;
                _refused = there ? (input.AltUse ? piece.CannotRemove(Plan, spot) : null) : piece.CannotPlace(Plan, spot);
            }

            // (Whether the ground is flat enough is asked every frame: it changes as the ground is raked, the plan does not.)
            refused = _refused ?? (there ? null : piece.NotOnFlatGround(Plan, spot));

            // Why a piece stays is said for a moment after the button that asked is let go: a click is too short to read by.
            if (there && input.AltUse && refused is not null)
            {
                (_said, _saidAt, _saidFor) = (refused, (piece, spot, Plan.Version), SaidSeconds);
            }
            else if (refused is null && _saidFor > 0f && _saidAt == (piece, spot, Plan.Version))
            {
                refused = _said;
            }
            var ghostOf = (piece, spot, _brick, Plan.Version, Plan.LevelBase(spot.Cell));
            if (ghostOf != _ghostOf)
            {
                _ghostOf = ghostOf;
                IReadOnlyList<Part> parts = there || refused is not null ? [] : piece.Preview(Plan, spot, _brick, in aim);
                Ghost = parts.Count == 0 ? null : new Estate([new Building("About to be built", parts)]);
            }

            UiTheme theme = ui.Theme;
            (Vector3 min, Vector3 max) = piece.Room(Plan, spot);
            view.Box(ui.Draw, min, max, 1.5f, refused is not null ? Refused : there ? theme.Text.WithAlpha(0.5f) : theme.Accent.WithAlpha(0.8f));
        }
        else
        {
            Ghost = null;
            _ghostOf = default;
        }

        _wasWorking = working;
        Refusal = refused;
        DrawMark(ui);
        DrawInHand(ui, piece, refused);
        return false;
    }

    /// <summary>Drops whatever is half done: the wheel, a row being laid.</summary>
    public void PutAway()
    {
        _wheels.Clear();
        _wasWorking = false;
        _buttonsSpent = true;
        Ghost = null;
        _ghostOf = default;
    }

    /// <summary>
    /// The wheel that is up. Pushing the mouse points; letting the menu key go, or the main
    /// button, chooses - a piece, a kind of brick, or another wheel; the other button, or the menu
    /// key again, goes back.
    /// </summary>
    private void TurnWheel(UiContext ui, in HandInput input, bool menuPressed, bool menuReleased, bool usePressed, bool altPressed)
    {
        _pointer += input.Look;
        float far = _pointer.Length();
        if (far > Wheels.Reach)
        {
            _pointer *= Wheels.Reach / far;
        }

        Menu menu = _wheels[^1];
        bool first = _wheels.Count == 1;

        // What is in force is marked: the piece in hand, the brick in hand, or the way to it.
        int current = -1;
        for (int i = 0; i < menu.Entries.Length; i++)
        {
            Entry entry = menu.Entries[i];
            if (current < 0 && (entry.Piece == _piece || entry.Brick == _brick || (entry.More is { } within && Holds(within, _piece))))
            {
                current = i;
            }

            if (entry.More is { } more && more.Entries.Length > 0 && more.Entries[0].Brick >= 0)
            {
                menu.Swatches[i] = _brickColours[_brick];   // "Brickwork" shows the brick in hand
            }
        }

        ReadOnlySpan<char> hint = first
            ? ui.Format($"push the mouse to a choice   -   let go of {Keys.Menu}, or {Keys.Use}, to take it   -   {Keys.AltUse}: close")
            : ui.Format($"push the mouse to a choice   -   {Keys.Use} to take it   -   {Keys.AltUse}: back");
        int over = ui.Wheel(0.5f * ui.Size, menu.Title, menu.Names, _pointer, current, menu.Swatches, hint);

        if ((menuReleased || usePressed) && over >= 0)
        {
            Entry entry = menu.Entries[over];
            if (entry.More is { } more)
            {
                _wheels.Add(more);   // on to what it opens
                _pointer = Vector2.Zero;
                return;
            }

            if (entry.Piece is { } piece)
            {
                _piece = piece;
                _turned = false;
            }
            else
            {
                _brick = entry.Brick;
            }

            _wheels.Clear();
        }
        else if (altPressed || menuPressed)
        {
            // Back: to the wheel before, and from the first one to building.
            _wheels.RemoveAt(_wheels.Count - 1);
            _pointer = Vector2.Zero;
        }
    }

    /// <summary>True if a piece is on a wheel, or on one that wheel opens.</summary>
    private static bool Holds(Menu menu, BuildPiece piece)
    {
        foreach (Entry entry in menu.Entries)
        {
            if (entry.Piece == piece || (entry.More is { } more && Holds(more, piece)))
            {
                return true;
            }
        }

        return false;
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
    private void DrawInHand(UiContext ui, BuildPiece inHand, string? refused)
    {
        if (refused is not null)
        {
            // Why not, above the line.
            float wide = ui.Draw.Font.Measure(refused, ui.Theme.SmallTextSize);
            UiRect why = new(MathF.Round(0.5f * (ui.Size.X - wide)) - 12f, ui.Size.Y - 152f, wide + 24f, 26f);
            ui.Draw.Box(why, ui.Theme.Panel, 13f, 1.5f, Refused);
            ui.TextIn(why, refused, ui.Theme.SmallTextSize, Refused);
        }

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
