using System.Numerics;
using SmartEngine.Scene;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>What one building came to: its faces and the box they fit in, the ground it paves, the boxes it is as a solid thing.</summary>
/// <param name="Of">The building.</param>
/// <param name="Seed">Where its random numbers began: with the building and the estate's materials, what its faces follow from.</param>
/// <param name="Faces">Its flat faces that hide what is behind them, after them its glass, and after that its shaped pieces.</param>
/// <param name="Glass">How many of those are glass: drawn last of all, over what is behind them.</param>
/// <param name="Pieces">How many, at the end, are shaped pieces (roof tiles): they are drawn by themselves.</param>
internal sealed record Lot(Building Of, int Seed, Face[] Faces, int Glass, int Pieces, GroundRectangle[] Paving, Obstacle[] Obstacles, Vector3 Min, Vector3 Max)
{
    /// <summary>Faces, glass and pieces together: what it takes up in the list.</summary>
    public int FaceCount => Faces.Length;

    /// <summary>The flat faces that are not glass: what casts shade, and hides what is behind it.</summary>
    public int FlatCount => Faces.Length - Glass - Pieces;
}

/// <summary>
/// All the buildings there are: what <see cref="BuildingRenderer"/> draws. Making one turns every
/// building into its faces, once; after that nothing about it changes, so one estate can be drawn
/// for as long as it is wanted at no cost but the drawing.
/// <para>
/// An estate that differs from another only in some of its buildings is made from that one
/// (<c>reuse</c>): what the buildings they share came to is taken over as it is - not copied, the
/// two estates have it in common - and only the others are worked out. Building by hand makes a
/// new estate at every piece put down, and of a whole town only the buildings that piece touches
/// are made again.
/// </para>
/// </summary>
public sealed class Estate
{
    private readonly Lot[] _all;       // what each building came to, in the order of the buildings
    private readonly Lot[] _lots;      // ... those of them that have any faces
    private readonly Dictionary<Building, Lot> _made = new(ReferenceEqualityComparer.Instance);
    private GroundRectangle[]? _paving;
    private Obstacle[]? _obstacles;

    /// <summary>No buildings at all.</summary>
    public static Estate Empty { get; } = new([]);

    public IReadOnlyList<Building> Buildings { get; }

    /// <summary>
    /// The ground the buildings' slabs cover: whoever grows a lawn has to leave it bare. (All of
    /// it, put together when first asked for: <see cref="PavingNear"/> is the one to ask every frame.)
    /// </summary>
    public IReadOnlyList<GroundRectangle> Paving => _paving ??= [.. _all.SelectMany(lot => lot.Paving)];

    /// <summary>
    /// The buildings as solid things: what anyone moving about runs into, or stands on. (All of
    /// them, put together when first asked for: <see cref="ObstaclesOf"/> gives one building's.)
    /// </summary>
    public IReadOnlyList<Obstacle> Obstacles => _obstacles ??= [.. _all.SelectMany(lot => lot.Obstacles)];

    /// <summary>How many flat faces the buildings come to.</summary>
    public int FaceCount { get; }

    /// <summary>One for each building that has any faces.</summary>
    internal ReadOnlySpan<Lot> Lots => _lots;

    internal MaterialTable Materials { get; }

    /// <param name="reuse">An estate made before, to take over what it made of the buildings this one has too; or null.</param>
    public Estate(IEnumerable<Building> buildings, Estate? reuse = null)
    {
        Buildings = [.. buildings];
        Materials = reuse?.Materials ?? new MaterialTable();
        _all = new Lot[Buildings.Count];

        FaceList? faces = null;
        var paving = new List<GroundRectangle>();
        var obstacles = new List<Obstacle>();
        int withFaces = 0;
        for (int index = 0; index < Buildings.Count; index++)
        {
            Building building = Buildings[index];
            int seed = building.Seed ?? index;
            if (reuse is null || !reuse._made.TryGetValue(building, out Lot? lot) || lot.Seed != seed)
            {
                // Not made before, or not with these numbers: its parts are turned into faces.
                faces ??= new FaceList(Materials);
                faces.Clear();
                paving.Clear();
                obstacles.Clear();
                faces.BeginBuilding(seed);
                foreach (Part part in building.Parts)
                {
                    faces.BeginPart(part.Piece);
                    part.AddFaces(faces);
                    part.AddPaving(paving);
                    part.AddObstacles(obstacles);
                }

                lot = Enclose(building, seed, faces.ToArray(), faces.GlassCount, faces.PieceCount, [.. paving], [.. obstacles]);
            }

            _all[index] = lot;
            _made[building] = lot;
            FaceCount += lot.FaceCount;
            withFaces += lot.FaceCount > 0 ? 1 : 0;
        }

        _lots = withFaces == _all.Length ? _all : [.. _all.Where(lot => lot.FaceCount > 0)];
    }

    /// <summary>The buildings any part of which comes within reach of a point.</summary>
    public IEnumerable<Building> BuildingsNear(Vector3 point, float reach)
    {
        foreach (Lot lot in _lots)
        {
            if (Vector3.DistanceSquared(Vector3.Clamp(point, lot.Min, lot.Max), point) <= reach * reach)
            {
                yield return lot.Of;
            }
        }
    }

    /// <summary>One building's share of <see cref="Obstacles"/>; nothing for a building the estate does not have.</summary>
    public ReadOnlySpan<Obstacle> ObstaclesOf(Building building) =>
        _made.TryGetValue(building, out Lot? lot) ? lot.Obstacles : default;

    /// <summary>
    /// Collects the paved ground of the buildings that come within reach of a spot: what a lawn
    /// near that spot has to know of, without looking through a whole town's.
    /// </summary>
    /// <param name="into">Emptied, then filled.</param>
    public void PavingNear(Vector2 spot, float reach, List<GroundRectangle> into)
    {
        into.Clear();
        foreach (Lot lot in _all)
        {
            if (lot.Paving.Length == 0)
            {
                continue;
            }

            // A building with paving has faces, and so a box all of it fits in.
            Vector2 nearest = Vector2.Clamp(spot, new Vector2(lot.Min.X, lot.Min.Z), new Vector2(lot.Max.X, lot.Max.Z));
            if (lot.FaceCount == 0 || Vector2.DistanceSquared(nearest, spot) <= reach * reach)
            {
                into.AddRange(lot.Paving);
            }
        }
    }

    private static Lot Enclose(Building building, int seed, Face[] faces, int glass, int pieces, GroundRectangle[] paving, Obstacle[] obstacles)
    {
        Vector3 min = new(float.MaxValue);
        Vector3 max = new(float.MinValue);
        foreach (ref readonly Face face in faces.AsSpan())
        {
            Vector3 origin = new(face.Origin.X, face.Origin.Y, face.Origin.Z);
            Vector3 across = new Vector3(face.Along.X, face.Along.Y, face.Along.Z) * face.Along.W;
            Vector3 rise = new Vector3(face.Up.X, face.Up.Y, face.Up.Z) * face.Up.W;
            foreach (Vector3 corner in (ReadOnlySpan<Vector3>)[origin, origin + across, origin + rise, origin + across + rise])
            {
                min = Vector3.Min(min, corner);
                max = Vector3.Max(max, corner);
            }
        }

        return new Lot(building, seed, faces, glass, pieces, paving, obstacles, min, max);
    }
}
