using System.Numerics;

namespace SmartEngine.Scene;

/// <summary>
/// What a camera can see: the six planes of its view volume, facing inwards. Used to leave out
/// what is certainly out of view before any of it is sent to the GPU.
/// </summary>
public readonly struct Frustum
{
    private readonly Plane _left, _right, _bottom, _top, _near, _far;

    /// <param name="viewProjection">World to clip space, with depth from 0 to 1 (see <see cref="Camera.ViewProjection"/>).</param>
    public Frustum(in Matrix4x4 viewProjection)
    {
        // With row vectors, clip = v * M, so each clip coordinate is a dot product with a column
        // of M, and "inside" is -w <= x, y <= w and 0 <= z <= w.
        Matrix4x4 m = viewProjection;
        Vector4 x = new(m.M11, m.M21, m.M31, m.M41);
        Vector4 y = new(m.M12, m.M22, m.M32, m.M42);
        Vector4 z = new(m.M13, m.M23, m.M33, m.M43);
        Vector4 w = new(m.M14, m.M24, m.M34, m.M44);

        _left = Normalized(w + x);
        _right = Normalized(w - x);
        _bottom = Normalized(w + y);
        _top = Normalized(w - y);
        _near = Normalized(z);
        _far = Normalized(w - z);
    }

    /// <summary>False only if the box is entirely outside one of the planes (a few boxes just outside a corner pass).</summary>
    public bool Sees(Vector3 min, Vector3 max) =>
        Inside(_left, min, max) && Inside(_right, min, max) && Inside(_bottom, min, max)
        && Inside(_top, min, max) && Inside(_near, min, max) && Inside(_far, min, max);

    /// <summary>False only if the sphere is entirely outside one of the planes.</summary>
    public bool Sees(Vector3 centre, float radius) =>
        Distance(_left, centre) > -radius && Distance(_right, centre) > -radius && Distance(_bottom, centre) > -radius
        && Distance(_top, centre) > -radius && Distance(_near, centre) > -radius && Distance(_far, centre) > -radius;

    private static Plane Normalized(Vector4 plane) => Plane.Normalize(new Plane(plane));

    private static float Distance(Plane plane, Vector3 point) => Vector3.Dot(plane.Normal, point) + plane.D;

    private static bool Inside(Plane plane, Vector3 min, Vector3 max)
    {
        // The corner of the box furthest along the plane's normal.
        Vector3 corner = new(
            plane.Normal.X >= 0f ? max.X : min.X,
            plane.Normal.Y >= 0f ? max.Y : min.Y,
            plane.Normal.Z >= 0f ? max.Z : min.Z);
        return Distance(plane, corner) >= 0f;
    }
}
