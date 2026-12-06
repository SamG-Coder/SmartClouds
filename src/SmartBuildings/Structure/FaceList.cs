using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartBuildings.Structure;

/// <summary>The faces of a set of buildings, in the making: parts add theirs one after another.</summary>
internal sealed class FaceList(MaterialTable materials)
{
    /// <summary>Faces narrower or lower than this are left out (m): nothing of them could be seen.</summary>
    private const float Smallest = 1e-4f;

    private readonly List<Face> _faces = [];
    private uint _parts;
    private uint _seed;

    public int Count => _faces.Count;

    public ReadOnlySpan<Face> Faces => CollectionsMarshal.AsSpan(_faces);

    /// <summary>Call before a part adds its faces: every part gets random numbers of its own, unless it is one piece with others.</summary>
    /// <param name="building">Which building the part belongs to.</param>
    /// <param name="piece">The part's <see cref="Part.Piece"/>.</param>
    public void BeginPart(int building, int piece)
    {
        _parts++;
        _seed = piece == 0
            ? _parts * 2654435761u + 0x9E3779B9u
            : ((uint)building * 40503u + (uint)piece) * 2246822519u + 0x85EBCA6Bu;
    }

    /// <summary>Adds one face.</summary>
    /// <param name="laying">Which side of its units the face shows.</param>
    /// <param name="origin">Its lower left corner as seen from outside (world, m).</param>
    /// <param name="along">Unit vector to the right along it.</param>
    /// <param name="up">Unit vector up it. The face looks out along <paramref name="along"/> x <paramref name="up"/>.</param>
    /// <param name="pattern">Where the lower left corner lies in the pattern of units (m).</param>
    /// <param name="direction">+1 if the pattern runs to the right, -1 if to the left.</param>
    /// <param name="extra">What the laying needs besides (see <see cref="Face.Pattern"/>): the course's height for beds, the sides' beginnings for the top of a block.</param>
    public void Add(
        BuildingMaterial material, Laying laying, Vector3 origin, Vector3 along, float width, Vector3 up, float height,
        Vector2 pattern, float direction = 1f, float extra = 0f)
    {
        if (width < Smallest || height < Smallest)
        {
            return;
        }

        Coursing coursing = material.Coursing;
        (MaterialKind kind, uint index) = materials.Find(material);

        _faces.Add(new Face
        {
            Origin = new Vector4(origin, 0f),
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
}
