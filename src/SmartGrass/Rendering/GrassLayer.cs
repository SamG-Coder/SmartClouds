using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using SmartEngine.Graphics.Vulkan;

namespace SmartGrass.Rendering;

/// <summary>How each kind of plant fades out with distance in a draw.</summary>
internal enum Fades
{
    /// <summary>As each kind is made to (<see cref="GrassLayer.FadeStart"/>, <see cref="GrassLayer.FadeEnd"/>).</summary>
    AsMade,

    /// <summary>The grass and the weeds do not fade: they are drawn as far as their tiles are listed, and end there (the far tiles go on from there); the rest as made.</summary>
    GrassToTheEnd,

    /// <summary>Nothing fades: everything is drawn at its full number (the full-detail reference).</summary>
    None,
}

/// <summary>
/// One kind of plant and how finely it is laid out: every tile of lawn is cut into
/// <see cref="CellsPerSide"/>² cells, and every cell has <see cref="Slots"/> places where a blade
/// may grow. What grows there is decided in <c>Shaders/include/plants.glsl</c>.
/// </summary>
/// <param name="Kind">One of the KIND_ values in <c>Shaders/include/layer.glsl</c>.</param>
/// <param name="CellsPerSide">Cells along one side of a tile.</param>
/// <param name="Slots">Blade slots per cell at the highest level of detail.</param>
/// <param name="Segments">Pieces each blade is cut into along its length at the highest level of detail.</param>
/// <param name="FadeStart">Distance from the camera (m) at which this kind of plant starts to thin out.</param>
/// <param name="FadeEnd">Distance at which the last of it is gone and the ground has taken over its colour.</param>
internal readonly record struct GrassLayer(
    uint Kind, uint CellsPerSide, uint Slots, uint Segments, float FadeStart, float FadeEnd, TileGroup Group = TileGroup.Lawn)
{
    /// <summary>
    /// Dead grass lying on the ground: many short strands, 4 cm cells. A strand is a millimetre or
    /// two wide, so a few metres away it is far smaller than a pixel and no longer worth drawing.
    /// </summary>
    public static readonly GrassLayer Thatch = new(
        Kind: 0, CellsPerSide: 10, Slots: 64, Segments: 3, FadeStart: 3f, FadeEnd: 6f);

    /// <summary>Grass in tufts: one tuft per 5 cm cell, each with up to 96 blades.</summary>
    public static readonly GrassLayer Tufts = new(
        Kind: 1, CellsPerSide: 8, Slots: 96, Segments: 5, GrassField.ThinningStart, GrassField.DrawDistance);

    /// <summary>Broad-leaved weeds: at most one rosette per 20 cm cell.</summary>
    public static readonly GrassLayer Weeds = new(
        Kind: 2, CellsPerSide: 2, Slots: 12, Segments: 8, GrassField.ThinningStart, GrassField.DrawDistance);

    /// <summary>Drawn in this order.</summary>
    /// <summary>Fallen leaves. (The fade mirrors LEAVES_FADE_ in include/ground.glsl, where the ground takes over their colour.)</summary>
    public static readonly GrassLayer Leaves = new(
        Kind: 3, CellsPerSide: 2, Slots: 10, Segments: 4, FadeStart: 10f, FadeEnd: 22f, TileGroup.Leaves);

    /// <summary>Chips of bark and bits of twig. (Mirrors MULCH_FADE_.)</summary>
    public static readonly GrassLayer Mulch = new(
        Kind: 4, CellsPerSide: 10, Slots: 6, Segments: 2, FadeStart: 5f, FadeEnd: 10f, TileGroup.Mulch);

    /// <summary>Creeping groundcover and its flowers. (Mirrors CREEPERS_FADE_.)</summary>
    public static readonly GrassLayer Creepers = new(
        Kind: 5, CellsPerSide: 8, Slots: 24, Segments: 3, FadeStart: 8f, FadeEnd: 18f, TileGroup.Creepers);

    /// <summary>Small stones: lumps, not ribbons - 27 vertices each, as 13 "segments". (Mirrors GRAVEL_FADE_.)</summary>
    public static readonly GrassLayer Gravel = new(
        Kind: 6, CellsPerSide: 16, Slots: 3, Segments: 13, FadeStart: 4f, FadeEnd: 9f, TileGroup.Stones);

    /// <summary>Stones of a few centimetres. (Mirrors STONES_FADE_.)</summary>
    public static readonly GrassLayer Stones = new(
        Kind: 7, CellsPerSide: 4, Slots: 6, Segments: 13, FadeStart: 10f, FadeEnd: 20f, TileGroup.Stones);

    public static readonly GrassLayer[] All = [Thatch, Tufts, Weeds, Leaves, Mulch, Creepers, Gravel, Stones];

    /// <summary>True for the kinds drawn as lumps, whose shape does not thin with distance.</summary>
    public bool IsStone => Kind is 6 or 7;

    public float CellSize => GrassField.TileSize / CellsPerSide;

    /// <summary>Every level of detail has half the blades of the one before it.</summary>
    public uint SlotsAt(int level) => Math.Max(Slots >> level, 1);

    /// <summary>Distant blades are also cut into fewer pieces, down to two.</summary>
    public uint SegmentsAt(int level)
    {
        if (IsStone)
        {
            return Segments;
        }

        // (Over the four levels the lawn is drawn with near the camera; the far tiles' levels past those have the fewest.)
        const uint levels = GrassField.NearLevels;
        uint left = (uint)Math.Max(GrassField.NearLevels - level, 0);
        return Math.Max((Segments * left + levels - 1) / levels, 2);
    }

    /// <summary>
    /// Draws every kind of plant on the given runs of tiles (one run per level of detail) with the
    /// currently bound pipeline, whose vertex shader reads <see cref="LayerConstants"/>.
    /// </summary>
    /// <param name="minWidth">Blades are drawn at least this many metres wide.</param>
    /// <summary>The kinds' names, as the GPU timer reports them.</summary>
    private static readonly string[] Names = ["thatch", "tufts", "weeds", "leaves", "mulch", "creepers", "gravel", "stones"];

    public static unsafe void DrawAll(
        Vk vk, CommandBuffer cmd, PipelineLayout layout, ReadOnlySpan<TileRun> runs, float minWidth, GpuTimer? timer = null, string what = "",
        Fades fades = Fades.AsMade)
    {
        foreach (GrassLayer layer in All)
        {
            DrawLayer(vk, cmd, layout, runs, minWidth, layer.Fading(fades));
            timer?.Mark(cmd, what + Names[layer.Kind]);
        }
    }

    /// <summary>This kind, fading as a draw has it fade.</summary>
    public GrassLayer Fading(Fades fades) => fades switch
    {
        Fades.None => this with { FadeStart = 1e9f, FadeEnd = 2e9f },
        Fades.GrassToTheEnd when Kind is 1 or 2 => this with { FadeStart = 1e9f, FadeEnd = 2e9f },
        _ => this,
    };

    /// <summary>How many blades one draw of this kind makes on a run of tiles at a level of detail (an estimate of what it costs).</summary>
    /// <param name="span">Tiles of lawn along a side of each entry (GrassField.CollectFarTile).</param>
    public long Instances(int level, uint tiles, uint span = 1)
    {
        uint stride = StrideAt(level, span);
        uint perSide = Math.Max(CellsPerSide * span / stride, 1);
        return (long)tiles * perSide * perSide * SlotsAt(level);
    }

    /// <summary>
    /// Only one cell in stride x stride is drawn at a level (far off, where the far tiles' pictures need
    /// no more): as many as the level asks, or fewer, so that the stride divides the cells along an
    /// entry's side.
    /// </summary>
    public uint StrideAt(int level, uint span = 1)
    {
        uint stride = GrassField.StrideAt(level);
        while (stride > 1 && CellsPerSide * span % stride != 0)
        {
            stride /= 2;
        }

        return stride;
    }

    private static unsafe void DrawLayer(Vk vk, CommandBuffer cmd, PipelineLayout layout, ReadOnlySpan<TileRun> runs, float minWidth, GrassLayer layer)
    {
        {
            for (int level = 0; level < GrassField.Levels; level++)
            {
                // Levels of detail that lie wholly beyond where this kind of plant ends are skipped.
                TileRun run = runs[(int)layer.Group * GrassField.Levels + level];
                if (run.Count == 0 || GrassField.LevelStart(level) >= layer.FadeEnd)
                {
                    continue;
                }

                uint slots = layer.SlotsAt(level);
                uint segments = layer.SegmentsAt(level);
                LayerConstants constants = new()
                {
                    Kind = layer.Kind,
                    CellsPerSide = layer.CellsPerSide,
                    Slots = slots,
                    FullSlots = layer.Slots,
                    Segments = segments,
                    FirstTile = run.First,
                    CellSize = layer.CellSize,
                    MinWidth = minWidth,
                    FadeStart = layer.FadeStart,
                    FadeEnd = layer.FadeEnd,
                    Stride = layer.StrideAt(level, run.Span),
                    Span = run.Span,
                };
                vk.CmdPushConstants(cmd, layout, ShaderStageFlags.VertexBit, 0, (uint)sizeof(LayerConstants), &constants);

                // A blade is a triangle strip: two vertices per cut plus one at the tip.
                vk.CmdDraw(cmd, 2 * segments + 1, (uint)layer.Instances(level, run.Count, run.Span), 0, 0);
            }
        }
    }
}

/// <summary>
/// Push constants of the blade vertex shaders: which blades one draw call makes.
/// Mirrors <c>LayerConstants</c> in <c>Shaders/include/layer.glsl</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct LayerConstants
{
    public uint Kind;
    public uint CellsPerSide;

    /// <summary>Slots per cell drawn at this level of detail.</summary>
    public uint Slots;

    /// <summary>Slots per cell at the highest level of detail.</summary>
    public uint FullSlots;

    public uint Segments;

    /// <summary>Index of the draw's first tile in the tile list.</summary>
    public uint FirstTile;

    /// <summary>Metres.</summary>
    public float CellSize;

    /// <summary>Blades are drawn at least this many metres wide.</summary>
    public float MinWidth;

    /// <summary>Distance from the camera (m) at which this kind of plant starts to thin out.</summary>
    public float FadeStart;

    /// <summary>Distance at which the last of it is gone.</summary>
    public float FadeEnd;

    /// <summary>Only one cell in stride x stride is drawn; 1 = every cell.</summary>
    public uint Stride;

    /// <summary>Tiles of lawn along a side of each entry of the tile list: 1, or more far off (GrassField.CollectFarTile).</summary>
    public uint Span;
}
