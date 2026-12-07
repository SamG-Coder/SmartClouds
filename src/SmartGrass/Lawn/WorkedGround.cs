namespace SmartGrass.Lawn;

/// <summary>
/// Where the ground has been worked - dug into, heaped up, raked bare - so that the lawn can give
/// way there: its blades thin out and go, and its own ground is left to whoever draws the earth.
/// The lawn is handed a picture of it (the constructor of <see cref="LawnRenderer"/>) and, each
/// frame, these few numbers about the picture.
/// <para>
/// The picture has a texel for every point of a grid on the ground: R = how far the surface there
/// is above the level lawn (m), G = how much lawn is left, from 1 (untouched) to 0 (bare earth),
/// B = how loose the earth lies, 0 to 1. It wraps: the point at (x, z) metres is at
/// (x, z) / <see cref="Side"/> plus half a texel, and the picture holds the ground round the camera.
/// </para>
/// </summary>
/// <param name="Reach">How far from the camera the picture is to be believed (m); 0 if no ground near has been worked.</param>
/// <param name="Side">Metres of ground the picture covers before it repeats.</param>
/// <param name="Texels">Texels along its side.</param>
public readonly record struct WorkedGround(float Reach, float Side, int Texels);
