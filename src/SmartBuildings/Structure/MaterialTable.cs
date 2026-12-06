using SmartBuildings.Brick;
using SmartBuildings.Slabs;

namespace SmartBuildings.Structure;

/// <summary>
/// The materials a set of buildings uses, each kind in a table of its own. A face refers to its
/// material by kind and by number in that kind's table; the tables are handed to the shaders
/// every frame.
/// </summary>
internal sealed class MaterialTable
{
    /// <summary>The most different kinds of brickwork one set of buildings can use (BRICKWORKS in building_frame.glsl).</summary>
    public const int MostBrickworks = 4;

    private readonly List<Brickwork> _brickworks = [];

    public IReadOnlyList<Brickwork> Brickworks => _brickworks;

    /// <summary>The kind of a material and its number in that kind's table; it is added to the table if it is new.</summary>
    public (MaterialKind Kind, uint Index) Find(BuildingMaterial material)
    {
        switch (material)
        {
            case Brickwork brickwork:
                int index = _brickworks.IndexOf(brickwork);
                if (index < 0)
                {
                    if (_brickworks.Count == MostBrickworks)
                    {
                        throw new InvalidOperationException($"No more than {MostBrickworks} kinds of brickwork can be drawn at once.");
                    }

                    index = _brickworks.Count;
                    _brickworks.Add(brickwork);
                }

                return (MaterialKind.Brick, (uint)index);

            case Concrete:
                return (MaterialKind.Concrete, 0u);   // one concrete: nothing about it differs yet

            default:
                throw new NotSupportedException($"There is nothing to draw {material.GetType().Name} with yet.");
        }
    }
}
