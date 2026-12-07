using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartBuildings.Structure;

/// <summary>The faces of a set of buildings, in the making: parts add theirs one after another.</summary>
internal sealed class FaceList(MaterialTable materials)
{
    /// <summary>Faces narrower or lower than this are left out (m): nothing of them could be seen.</summary>
    private const float Smallest = 1e-4f;

    private readonly List<Face> _faces = [];
    private uint _building;
    private uint _parts;
    private uint _seed;

    public int Count => _faces.Count;

    public ReadOnlySpan<Face> Faces => CollectionsMarshal.AsSpan(_faces);

    /// <summary>Call before the parts of a building add their faces.</summary>
    /// <param name="seed">Where the building's random numbers begin (<see cref="Building.Seed"/>, or its place among the buildings).</param>
    public void BeginBuilding(int seed)
    {
        _building = (uint)seed;
        _parts = 0;
    }

    /// <summary>
    /// Call before a part adds its faces: every part gets random numbers of its own - by its place
    /// in its building, or by the number it has of its own, which makes it one piece with the
    /// other parts that have the same.
    /// </summary>
    /// <param name="piece">The part's <see cref="Part.Piece"/>.</param>
    public void BeginPart(int piece)
    {
        _parts++;
        _seed = piece == 0
            ? (_building * 40503u + _parts) * 2654435761u + 0x9E3779B9u
            : (_building * 40503u + (uint)piece) * 2246822519u + 0x85EBCA6Bu;
    }

    /// <summary>Empties the list, for another building's faces.</summary>
    public void Clear() => _faces.Clear();

    /// <summary>Adds one face.</summary>
    /// <param name="laying">Which side of its units the face shows.</param>
    /// <param name="origin">Its lower left corner as seen from outside (world, m).</param>
    /// <param name="along">Unit vector to the right along it.</param>
    /// <param name="up">Unit vector up it. The face looks out along <paramref name="along"/> x <paramref name="up"/>.</param>
    /// <param name="pattern">Where the lower left corner lies in the pattern of units (m).</param>
    /// <param name="direction">+1 if the pattern runs to the right, -1 if to the left.</param>
    /// <param name="extra">What the laying needs besides (see <see cref="Face.Pattern"/>): the course's height for beds, the sides' beginnings for the top of a block.</param>
    /// <param name="cut">The corner that is cut off, for a three-cornered face (0 lower left, 1 lower right, 2 upper left, 3 upper right); -1 for none.</param>
    public void Add(
        BuildingMaterial material, Laying laying, Vector3 origin, Vector3 along, float width, Vector3 up, float height,
        Vector2 pattern, float direction = 1f, float extra = 0f, int cut = -1)
    {
        if (width < Smallest || height < Smallest)
        {
            return;
        }

        Coursing coursing = material.Coursing;
        (MaterialKind kind, uint index) = materials.Find(material);

        _faces.Add(new Face
        {
            Origin = new Vector4(origin, cut + 1),
            Along = new Vector4(along, width),
            Up = new Vector4(up, height),
            Pattern = new Vector4(pattern, direction, extra),
            Unit = new Vector4(coursing.UnitLength, coursing.UnitHeight, coursing.UnitWidth, coursing.Joint),
            Kind = (uint)kind,
            Material = index,
            Seed = _seed,
            Bond = (uint)coursing.Bond | ((uint)laying << 8),
        });
    }

    /// <summary>
    /// Adds one face that is finished, not laid: painted timber, a wall's lining, metal. Its colour
    /// and sheen go with the face, in place of the sizes a laid face has; so does the shape worked into it.
    /// </summary>
    /// <param name="flags">What the shape needs besides (<see cref="Finishes.StripEnds"/> for a strip).</param>
    /// <param name="pattern">Where the lower left corner lies in the marks of the brush or the roller (m), for faces that are one surface cut into several.</param>
    public void AddFinished(
        BuildingMaterial material, Finishes.Moulding shape, uint flags, Vector3 origin, Vector3 along, float width, Vector3 up, float height,
        Vector2 pattern = default)
    {
        if (width < Smallest || height < Smallest)
        {
            return;
        }

        (MaterialKind kind, uint index) = materials.Find(material);
        Vector4 finish = material switch
        {
            Finishes.Paint paint => new Vector4(paint.Colour, paint.Sheen),
            Finishes.Metal metal => new Vector4(metal.Colour, 1f),
            _ => throw new NotSupportedException($"{material.GetType().Name} is not a finish."),
        };

        _faces.Add(new Face
        {
            Origin = new Vector4(origin, 0f),
            Along = new Vector4(along, width),
            Up = new Vector4(up, height),
            Pattern = new Vector4(pattern, 1f, flags),
            Unit = finish,
            Kind = (uint)kind,
            Material = index,
            Seed = _seed,
            Bond = (uint)shape,
        });
    }
}
