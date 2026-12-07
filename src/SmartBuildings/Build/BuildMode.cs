using System.Numerics;
using SmartBuildings.Brick;
using SmartBuildings.Structure;
using SmartEngine.Scene;
using SmartEngine.Ui;
using SmartEngine.Ui.Widgets;

namespace SmartBuildings.Build;

/// <summary>What the builder asks for in one frame, whatever keys and buttons that came from.</summary>
/// <param name="Placing">The button that puts pieces down is held: one goes down where it is aimed, and another wherever the aim moves to.</param>
/// <param name="Removing">The button that takes pieces up is held, likewise.</param>
/// <param name="Turn">Take the other of the two places there are for the piece: the far side of the line.</param>
/// <param name="Select">Take this piece in hand: its number on the bar from 0, or -1 for no change.</param>
/// <param name="NextBrick">Change the kind of brick by so many, forwards or back.</param>
public readonly record struct BuildInput(bool Placing, bool Removing, bool Turn, int Select = -1, int NextBrick = 0);

/// <summary>
/// Building in the first person: look at where a piece should go and its outline appears there,
/// on the grid; one button puts it down, another takes it up, and holding either while looking
/// along lays or lifts a whole row. A bar along the bottom of the screen shows the pieces there
/// are and the one in hand.
/// <para>
/// What is built is a <see cref="GridPlan"/>; <see cref="Estate"/> is the building that plan comes
/// to, together with whatever was standing already, made again whenever the plan changes. Build
/// mode knows how to aim, how to show its pieces and when to put one down, and nothing about what
/// any piece is (<see cref="BuildPiece"/>).
/// </para>
/// </summary>
public sealed class BuildMode
{
    /// <summary>How far away a piece can be put down (m).</summary>
    private const float Reach = 9f;

    private readonly Building[] _standing;
    private readonly BuildPiece[] _pieces;
    private int _piece;
    private int _brick;
    private bool _turned;
    private int _builtVersion = -1;
    private bool _wasWorking;        // a button was held last frame ...
    private BuildSpot _workedAt;     // ... and this is where it last put a piece down or took one up

    /// <param name="standing">The buildings that are there already, and stay.</param>
    /// <param name="plan">What has been built by hand so far; nothing, if none is given.</param>
    /// <param name="pieces">The pieces to build with; every kind there is, if none are given.</param>
    public BuildMode(IEnumerable<Building> standing, GridPlan? plan = null, params BuildPiece[] pieces)
    {
        _standing = [.. standing];
        Plan = plan ?? new GridPlan();
        _pieces = pieces.Length > 0 ? pieces : EveryPiece();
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

    /// <summary>Everything there is: what was standing, and what the plan comes to. A new one whenever the plan has changed (see <see cref="Version"/>).</summary>
    public Estate Estate { get; private set; }

    /// <summary>Goes up whenever <see cref="Estate"/> is a new one.</summary>
    public int Version { get; private set; }

    /// <summary>
    /// One frame of build mode: aims, puts down or takes up what was asked, and draws the outline of
    /// the piece in hand, the bar and a mark in the middle of the screen. Call between the
    /// interface's Begin and End.
    /// </summary>
    public void Frame(UiContext ui, Camera camera, in BuildInput input)
    {
        if (input.Select >= 0 && input.Select < _pieces.Length && input.Select != _piece)
        {
            _piece = input.Select;
            _turned = false;
        }

        int kinds = Brickwork.Kinds.Count;
        _brick = ((_brick + input.NextBrick) % kinds + kinds) % kinds;
        _turned ^= input.Turn;

        // Where the piece in hand would go, looking where the camera looks.
        BuildPiece piece = _pieces[_piece];
        var view = new BuildView(camera, ui.Size);
        BuildSpot spot = piece.Aim(Plan, view.AimAhead(Reach), _turned);

        // A held button works once where it is aimed, and again each time the aim comes to a new place.
        bool working = input.Placing || input.Removing;
        if (working && (!_wasWorking || spot != _workedAt))
        {
            if (input.Placing)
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

        // Its outline: bright where it would be new, pale where one like it already stands.
        UiTheme theme = ui.Theme;
        (Vector3 min, Vector3 max) = piece.Room(Plan, spot);
        bool there = piece.IsThere(Plan, spot);
        view.Box(ui.Draw, min, max, there ? 1.5f : 2.5f, there ? theme.Text.WithAlpha(0.55f) : theme.Accent);

        DrawMark(ui);
        DrawBar(ui, piece);
    }

    /// <summary>A small cross in the middle of the screen: where the camera looks.</summary>
    private static void DrawMark(UiContext ui)
    {
        Vector2 middle = 0.5f * ui.Size;
        UiColour colour = ui.Theme.Text.WithAlpha(0.8f);
        ui.Draw.Line(middle - new Vector2(7f, 0f), middle + new Vector2(7f, 0f), 1.5f, colour);
        ui.Draw.Line(middle - new Vector2(0f, 7f), middle + new Vector2(0f, 7f), 1.5f, colour);
    }

    /// <summary>The bar of pieces along the bottom, the one in hand lit, and under it what the buttons do.</summary>
    private void DrawBar(UiContext ui, BuildPiece inHand)
    {
        const float Slot = 104f, SlotHeight = 50f, Gap = 6f, FromBottom = 54f;
        UiTheme theme = ui.Theme;
        float width = _pieces.Length * Slot + (_pieces.Length - 1) * Gap;
        float left = MathF.Round(0.5f * (ui.Size.X - width));
        float top = ui.Size.Y - FromBottom - SlotHeight;

        for (int i = 0; i < _pieces.Length; i++)
        {
            bool chosen = i == _piece;
            UiRect slot = new(left + i * (Slot + Gap), top, Slot, SlotHeight);
            ui.Draw.Box(slot, chosen ? theme.Accent : theme.Panel, theme.ButtonRadius, 1f, theme.PanelEdge);
            ui.TextIn(slot, _pieces[i].Name, theme.TextSize, chosen ? theme.OnAccent : theme.Text);
            ui.Draw.Text(new Vector2(slot.X + 6f, slot.Y + 3f), ui.Format($"{i + 1}"), theme.SmallTextSize, chosen ? theme.OnAccent : theme.DimText);
        }

        ReadOnlySpan<char> line = inHand.OfBrick
            ? ui.Format($"{Brickwork.Kinds[_brick].Name} brick (wheel)     left: place, hold to lay a row     right: remove     R: other side     {Plan.Count} pieces")
            : ui.Format($"left: place, hold to lay a row     right: remove     {Plan.Count} pieces");
        float lineWidth = ui.Draw.Font.Measure(line, theme.SmallTextSize);
        UiRect plate = new(MathF.Round(0.5f * (ui.Size.X - lineWidth)) - 12f, top + SlotHeight + 8f, lineWidth + 24f, 26f);
        ui.Draw.Box(plate, theme.Panel, 13f);
        ui.TextIn(plate, line, theme.SmallTextSize, theme.Text);
    }

    /// <summary>Makes the estate again if the plan has changed since it was made.</summary>
    private void Rebuild()
    {
        if (Plan.Version == _builtVersion)
        {
            return;
        }

        _builtVersion = Plan.Version;
        Building? built = Plan.ToBuilding();
        Estate = new Estate(built is null ? _standing : [.. _standing, built]);
        Version++;
    }
}
