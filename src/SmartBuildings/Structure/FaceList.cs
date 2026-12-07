using System.Numerics;
using System.Runtime.InteropServices;

namespace SmartBuildings.Structure;

/// <summary>The faces of a set of buildings, in the making: parts add theirs one after another.</summary>
internal sealed class FaceList(MaterialTable materials)
{
    /// <summary>Faces narrower or lower than this are left out (m): nothing of them could be seen.</summary>
    private const float Smallest = 1e-4f;

    /// <summary>What is added to <see cref="Face.Origin"/>'s fourth number for a face out in the open air (OPEN_AIR in faces.glsl).</summary>
    private const int OpenAir = 8;

    private readonly List<Face> _faces = [];
    private readonly List<Face> _glass = [];
    private readonly List<Face> _pieces = [];
    private uint _building;
    private uint _parts;
    private uint _seed;

    public int Count => _faces.Count + _glass.Count + _pieces.Count;

    /// <summary>How many of them are glass (<see cref="AddGlass"/>).</summary>
    public int GlassCount => _glass.Count;

    /// <summary>How many of them are shaped pieces (<see cref="AddPiece"/>).</summary>
    public int PieceCount => _pieces.Count;

    /// <summary>Everything added: the flat faces that hide what is behind them, then the glass, then the shaped pieces.</summary>
    public Face[] ToArray() => [.. _faces, .. _glass, .. _pieces];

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
    public void Clear()
    {
        _faces.Clear();
        _glass.Clear();
        _pieces.Clear();
    }

    /// <summary>
    /// Adds a run of moulding - a skirting, a cornice: a shaped piece like a roof tile, one outline
    /// drawn out along a wall (<c>Shaders/include/tile_shape.glsl</c>).
    /// </summary>
    /// <param name="shape">Which outline: 2 a skirting, 3 a cornice.</param>
    /// <param name="origin">Where the run begins, on the wall: at the floor for a skirting, at the ceiling for a cornice (world, m).</param>
    /// <param name="across">The way its outline is measured along the wall - up, or down - a unit vector; <paramref name="reach"/> is how far it reaches that way.</param>
    /// <param name="run">The way it runs, a unit vector, such that <paramref name="across"/> x <paramref name="run"/> looks out from the wall; <paramref name="length"/> is how long.</param>
    /// <param name="stands">How far it stands out from the wall (m).</param>
    public void AddMoulding(Finishes.Paint paint, uint shape, Vector3 origin, Vector3 across, float reach, Vector3 run, float length, float stands)
    {
        if (length < Smallest || reach < Smallest)
        {
            return;
        }

        (MaterialKind kind, uint index) = materials.Find(paint);
        _pieces.Add(new Face
        {
            Origin = new Vector4(origin, 0f),
            Along = new Vector4(across, reach),
            Up = new Vector4(run, length),
            Pattern = new Vector4(0f, 0f, stands, 0f),
            Unit = new Vector4(paint.Colour, paint.Sheen),
            Kind = (uint)kind,
            Material = index,
            Seed = _seed,
            Bond = shape,
        });
    }

    /// <summary>Adds one face of glass: flat like any face, but seen through, and drawn after everything else.</summary>
    /// <param name="dust">Where its lower left corner lies in the dust on the glass (m): two faces of one pane have different dust.</param>
    public void AddGlass(Finishes.Glass glass, Vector3 origin, Vector3 along, float width, Vector3 up, float height, Vector2 dust)
    {
        if (width < Smallest || height < Smallest)
        {
            return;
        }

        (MaterialKind kind, uint index) = materials.Find(glass);
        _glass.Add(new Face
        {
            Origin = new Vector4(origin, 0f),
            Along = new Vector4(along, width),
            Up = new Vector4(up, height),
            Pattern = new Vector4(dust, 1f, 0f),
            Unit = new Vector4(glass.Dust, 0f, 0f, 0f),
            Kind = (uint)kind,
            Material = index,
            Seed = _seed,
            Bond = 0u,
        });
    }

    /// <summary>
    /// Adds one shaped piece: something that is not flat, drawn as a small mesh of its own where
    /// a face would be - a roof tile, a capping tile (<c>Shaders/tile.vert</c>). It is written
    /// down as a face is: where its corner lies, the two ways it runs, and how far each way.
    /// </summary>
    /// <param name="shape">Which shape: 0 a roof tile, 1 a capping tile.</param>
    /// <param name="origin">Its lower left corner as seen from outside (world, m).</param>
    /// <param name="along">Unit vector across it; <paramref name="width"/> is how far it reaches that way.</param>
    /// <param name="up">Unit vector along it - up the slope, for a tile; <paramref name="length"/> is how far.</param>
    /// <param name="place">Where its corner lies in the surface it is one of many on (m), and two numbers more that the shape wants.</param>
    /// <param name="kept">What of it is kept, for a piece that is cut: the part where x * a + y * b + c is not less than nothing, x and y measured in metres from its corner across and along it. (0, 0, 1) for all of it.</param>
    public void AddPiece(BuildingMaterial material, uint shape, Vector3 origin, Vector3 along, float width, Vector3 up, float length, Vector4 place, Vector3 kept)
    {
        (MaterialKind kind, uint index) = materials.Find(material);
        _pieces.Add(new Face
        {
            Origin = new Vector4(origin, OpenAir),
            Along = new Vector4(along, width),
            Up = new Vector4(up, length),
            Pattern = place,
            Unit = new Vector4(kept, 0f),
            Kind = (uint)kind,
            Material = index,
            Seed = _seed,
            Bond = shape,
        });
    }

    /// <summary>
    /// Adds one face of a floor covering (<see cref="Finishes.FloorCovering"/>): its top, or the edge
    /// where it stops and its thickness shows.
    /// </summary>
    /// <param name="pattern">Where the lower left corner lies on the floor (m): a covering is one surface however many faces it is cut into.</param>
    /// <param name="edge">True for an edge, false for the top.</param>
    public void AddCovering(
        Finishes.FloorCovering covering, Vector3 origin, Vector3 along, float width, Vector3 up, float height, Vector2 pattern, bool edge = false)
    {
        if (width < Smallest || height < Smallest)
        {
            return;
        }

        (MaterialKind kind, uint index) = materials.Find(covering);
        _faces.Add(new Face
        {
            Origin = new Vector4(origin, 0f),
            Along = new Vector4(along, width),
            Up = new Vector4(up, height),
            Pattern = new Vector4(pattern, 1f, edge ? 1f : 0f),
            Unit = new Vector4(covering.Swatch, covering.Thickness),
            Kind = (uint)kind,
            Material = index,
            Seed = _seed,
            Bond = 0u,
        });
    }

    /// <summary>Adds one face.</summary>
    /// <param name="laying">Which side of its units the face shows.</param>
    /// <param name="origin">Its lower left corner as seen from outside (world, m).</param>
    /// <param name="along">Unit vector to the right along it.</param>
    /// <param name="up">Unit vector up it. The face looks out along <paramref name="along"/> x <paramref name="up"/>.</param>
    /// <param name="pattern">Where the lower left corner lies in the pattern of units (m).</param>
    /// <param name="direction">+1 if the pattern runs to the right, -1 if to the left.</param>
    /// <param name="extra">What the laying needs besides (see <see cref="Face.Pattern"/>): the course's height for beds, the sides' beginnings for the top of a block.</param>
    /// <param name="cut">The corner that is cut off, for a three-cornered face (0 lower left, 1 lower right, 2 upper left, 3 upper right); -1 for none.</param>
    /// <param name="openAir">True for a face that roofs nothing though it is level and wide (see <see cref="Face.Origin"/>).</param>
    public void Add(
        BuildingMaterial material, Laying laying, Vector3 origin, Vector3 along, float width, Vector3 up, float height,
        Vector2 pattern, float direction = 1f, float extra = 0f, int cut = -1, bool openAir = false)
    {
        if (width < Smallest || height < Smallest)
        {
            return;
        }

        Coursing coursing = material.Coursing;
        (MaterialKind kind, uint index) = materials.Find(material);

        _faces.Add(new Face
        {
            Origin = new Vector4(origin, cut + 1 + (openAir ? OpenAir : 0)),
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
    /// <param name="openAir">True for a face that roofs nothing though it is level and wide (see <see cref="Face.Origin"/>).</param>
    /// <param name="cut">The corner that is cut off, for a three-cornered face; -1 for none.</param>
    public void AddFinished(
        BuildingMaterial material, Finishes.Moulding shape, uint flags, Vector3 origin, Vector3 along, float width, Vector3 up, float height,
        Vector2 pattern = default, bool openAir = false, int cut = -1)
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
            Origin = new Vector4(origin, cut + 1 + (openAir ? OpenAir : 0)),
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
