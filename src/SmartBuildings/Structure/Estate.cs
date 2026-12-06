using System.Numerics;
using SmartEngine.Scene;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>The faces of one building within an <see cref="Estate"/>'s list, and the box they fit in.</summary>
internal readonly record struct Lot(int FirstFace, int FaceCount, Vector3 Min, Vector3 Max);

/// <summary>
/// All the buildings there are: what <see cref="BuildingRenderer"/> draws. Making one turns every
/// building into its faces, once; after that nothing about it changes, so one estate can be drawn
/// for as long as it is wanted at no cost but the drawing.
/// </summary>
public sealed class Estate
{
    private readonly Face[] _faces;
    private readonly Lot[] _lots;

    /// <summary>No buildings at all.</summary>
    public static Estate Empty { get; } = new([]);

    public IReadOnlyList<Building> Buildings { get; }

    /// <summary>The ground the buildings' slabs cover: whoever grows a lawn has to leave it bare.</summary>
    public IReadOnlyList<GroundRectangle> Paving { get; }

    /// <summary>The buildings as solid things: what anyone moving about runs into, or stands on.</summary>
    public IReadOnlyList<Obstacle> Obstacles { get; }

    /// <summary>How many flat faces the buildings come to.</summary>
    public int FaceCount => _faces.Length;

    internal ReadOnlySpan<Face> Faces => _faces;

    /// <summary>One for each building that has any faces.</summary>
    internal ReadOnlySpan<Lot> Lots => _lots;

    internal MaterialTable Materials { get; } = new();

    public Estate(IEnumerable<Building> buildings)
    {
        Buildings = [.. buildings];

        var faces = new FaceList(Materials);
        var lots = new List<Lot>(Buildings.Count);
        var paving = new List<GroundRectangle>();
        var obstacles = new List<Obstacle>();
        for (int index = 0; index < Buildings.Count; index++)
        {
            Building building = Buildings[index];
            int first = faces.Count;
            foreach (Part part in building.Parts)
            {
                faces.BeginPart(index, part.Piece);
                part.AddFaces(faces);
                part.AddPaving(paving);
                part.AddObstacles(obstacles);
            }

            if (faces.Count > first)
            {
                lots.Add(Enclose(faces.Faces[first..], first));
            }
        }

        Paving = paving;
        Obstacles = obstacles;
        _faces = faces.Faces.ToArray();
        _lots = [.. lots];
    }

    private static Lot Enclose(ReadOnlySpan<Face> faces, int first)
    {
        Vector3 min = new(float.MaxValue);
        Vector3 max = new(float.MinValue);
        foreach (ref readonly Face face in faces)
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

        return new Lot(first, faces.Length, min, max);
    }
}
