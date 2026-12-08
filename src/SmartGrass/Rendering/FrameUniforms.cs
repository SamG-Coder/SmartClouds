using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SmartGrass.Lawn;

namespace SmartGrass.Rendering;

/// <summary>
/// The per-frame uniform block (set 0, binding 0), shared by every shader. Mirrors
/// <c>Shaders/include/frame.glsl</c> - keep both in sync, field for field. Only matrices and
/// <see cref="Vector4"/> fields are used, so the C# layout and std140 agree without padding surprises.
/// <para>
/// System.Numerics matrices transform row vectors (v * M) and are stored row by row; GLSL reads the
/// same sixteen numbers column by column and multiplies M * v. The two cancel out, so the
/// matrices are uploaded exactly as they are.
/// </para>
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FrameUniforms
{
    /// <summary>The most squares of land the lawn can be handed (include/frame.glsl, landLevels).</summary>
    public const int MostLandLevels = 16;

    /// <summary>World to the camera's clip space.</summary>
    public Matrix4x4 ViewProjection;

    /// <summary>World to the shadow map's clip space.</summary>
    public Matrix4x4 SunViewProjection;

    // ---- Camera ----

    /// <summary>xyz = position (m).</summary>
    public Vector4 CameraPosition;

    /// <summary>xyz = right, w = tan(fovY / 2) * aspect.</summary>
    public Vector4 CameraRight;

    /// <summary>xyz = up, w = tan(fovY / 2).</summary>
    public Vector4 CameraUp;

    /// <summary>xyz = forward.</summary>
    public Vector4 CameraForward;

    /// <summary>xy = size in pixels, zw = 1 / size.</summary>
    public Vector4 Resolution;

    /// <summary>x = time (s), z = angle one pixel covers (radians).</summary>
    public Vector4 Timing;

    // ---- Light ----

    /// <summary>xyz = unit vector towards the sun.</summary>
    public Vector4 SunDirection;

    /// <summary>
    /// xy = world position of the middle of the ground-light maps (m), z = 1 / length of their side (1/m),
    /// w = 1 if the lawn is drawn, 0 if only the sky is.
    /// </summary>
    public Vector4 GroundLight;

    /// <summary>x = 1 / shadow map size, y = distance at which shadows start to fade (m), z = where they are gone (m).</summary>
    public Vector4 Shadow;

    // ---- Wind ----

    /// <summary>xy = unit direction the wind blows towards, z = speed (m/s), w = gustiness.</summary>
    public Vector4 Wind;

    /// <summary>xy = how far the gusts have travelled (m).</summary>
    public Vector4 WindDrift;

    // ---- Lawn ----

    /// <summary>x = vitality, y = cover, z = patchiness, w = lawn map tile (m).</summary>
    public Vector4 Lawn;

    /// <summary>x = blade length (m), y = thatch, z = weeds, w = size of a tuft cell (m).</summary>
    public Vector4 Growth;

    /// <summary>
    /// Distances from the camera (m): x = where plants start to thin out, y = where the last are gone,
    /// z = where thatch starts to thin out, w = where the last is gone.
    /// </summary>
    public Vector4 Detail;

    // ---- Paving ----

    /// <summary>
    /// The strips of ground the lawn leaves bare, each as xy = unit vector across it, z = where its
    /// middle is along that vector (m), w = half its width (m). All zero where there is no strip.
    /// </summary>
    public PavedLines Paved;

    /// <summary>
    /// x = how many patches of ground the lawn leaves bare besides; and of the picture of worked ground
    /// (<see cref="WorkedGround"/>): y = how far from the camera it is to be believed (m), 0 if nowhere,
    /// z = 1 / the metres it repeats over, w = half a texel of it.
    /// </summary>
    public Vector4 Patching;

    /// <summary>
    /// Those patches, two entries each: first xy = its middle (m), zw = unit vector along it; then
    /// xy = half its size along that vector and across it (m).
    /// </summary>
    public PavedPatches Patches;

    // ---- The shade of solid things ----

    /// <summary>World to the clip space of the map of the shade of solid things.</summary>
    public Matrix4x4 ShadeToMap;

    /// <summary>x = 1 / that map's size in texels, y = metres a texel covers, z = how far it reaches (m), w = 0 if nothing casts shade.</summary>
    public Vector4 Shade;

    /// <summary>xy = middle of the ground that map covers (m).</summary>
    public Vector4 ShadeMiddle;

    // ---- The land the lawn grows on (include/land.glsl) ----

    /// <summary>x = 1 if the ground has a shape (land), 0 if it is level lawn; y = samples along a square's side; z = how many squares; w = the highest the ground stands (m).</summary>
    public Vector4 Land;

    /// <summary>Each square: xy = its first sample's place in the world's grid at its spacing, z = the spacing (m), w = 1 if it holds anything.</summary>
    public LandSquares LandLevels;

    /// <summary>What covers level ground (include/land.glsl, settingsCover): the lawn's settings, or the kind a swatch is made of.</summary>
    public PackedCover FlatCover;

    /// <summary>x = 1 while a swatch is drawn (straight down, without perspective), y = half the side of the square drawn (m).</summary>
    public Vector4 Bake;

    // ---- The far tiles (Rendering/FarTiles.cs, include/far_tiles.glsl) ----

    /// <summary>
    /// While a far tile's picture is drawn: x = 1, y and z = how far off the middle of the view the
    /// picture's middle is, to the right and up (as tangents of the angle: its view is off-centre),
    /// w = the share of its distance everything counts as at, for its detail (FarTiles.DetailScale).
    /// Otherwise x = 0, and y and z are how far the view is moved for an upscaler (the camera's jitter, as tangents).
    /// </summary>
    public Vector4 Capture;

    /// <summary>
    /// x = where the lawn drawn every frame ends (m), and the far tiles' pictures are shown from; y = side of the smallest far tile (m),
    /// z = how many sizes there are, w = how far the tiles reach (m), 0 if none is shown.
    /// </summary>
    public Vector4 FarTiles;
}

[InlineArray(FrameUniforms.MostLandLevels)]
internal struct LandSquares
{
    private Vector4 _first;
}

/// <summary>One <see cref="Vector4"/> for each strip the lawn can leave bare: a fixed-size array for the uniform block.</summary>
[InlineArray(PavedStrip.Most)]
internal struct PavedLines
{
    private Vector4 _first;
}

/// <summary>Two <see cref="Vector4"/>s for each patch the lawn can leave bare: a fixed-size array for the uniform block.</summary>
[InlineArray(2 * PavedPatch.Most)]
internal struct PavedPatches
{
    private Vector4 _first;
}
