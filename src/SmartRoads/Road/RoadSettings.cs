namespace SmartRoads.Road;

/// <summary>
/// The state of the road's surface, as a handful of numbers from 0 to 1 that can be blended.
/// </summary>
/// <param name="Wear">
/// How much traffic and weather the surface has had. 0 is a new seal: sharp, dark stones standing
/// proud of black bitumen. 1 is an old one: stones ground flat and pale, the gaps between them
/// filled with fines.
/// </param>
/// <param name="Bleeding">How much bitumen has come up through the stones and lies on top as black patches.</param>
/// <param name="Cracking">How much of the surface has cracked.</param>
/// <param name="Patching">How much of the road has been dug up and resealed: patches and seams of newer surface.</param>
/// <param name="LineWear">How much of the painted lines has worn away.</param>
public readonly record struct RoadSettings(float Wear, float Bleeding, float Cracking, float Patching, float LineWear)
{
    public static RoadSettings Lerp(RoadSettings a, RoadSettings b, float t) => new(
        float.Lerp(a.Wear, b.Wear, t),
        float.Lerp(a.Bleeding, b.Bleeding, t),
        float.Lerp(a.Cracking, b.Cracking, t),
        float.Lerp(a.Patching, b.Patching, t),
        float.Lerp(a.LineWear, b.LineWear, t));
}
