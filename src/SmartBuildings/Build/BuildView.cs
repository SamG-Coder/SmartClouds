using System.Numerics;
using SmartEngine.Scene;
using SmartEngine.Ui;

namespace SmartBuildings.Build;

/// <summary>
/// The world as the screen shows it, for tools that work in both: where on the ground a point of
/// the screen lies, and where on the screen a point of the world.
/// </summary>
public readonly struct BuildView
{
    private readonly Camera _camera;
    private readonly Matrix4x4 _viewProjection;
    private readonly Vector2 _size;

    /// <summary>Nearer than this to the camera's own plane (m), a point of the world has no place on the screen.</summary>
    private const float Nearest = 0.05f;

    /// <param name="size">Size of the screen (px).</param>
    public BuildView(Camera camera, Vector2 size)
    {
        _camera = camera;
        _size = size;
        _viewProjection = camera.ViewProjection(size.X / size.Y);
    }

    /// <summary>The spot of level ground at a height that a point of the screen shows. False if it shows sky, or ground too far off to build on.</summary>
    public bool TryGround(Vector2 pointer, out Vector2 spot, float height = 0f, float furthest = 150f)
    {
        float tan = MathF.Tan(_camera.FovY * 0.5f);
        float across = (pointer.X / _size.X * 2f - 1f) * tan * _size.X / _size.Y;
        float up = (1f - pointer.Y / _size.Y * 2f) * tan;
        Vector3 ray = Vector3.Normalize(_camera.Forward + _camera.Right * across + _camera.Up * up);

        spot = default;
        float drop = _camera.Position.Y - height;
        if (ray.Y >= -1e-4f || drop <= 0f)
        {
            return false;
        }

        float distance = drop / -ray.Y;
        Vector3 hit = _camera.Position + ray * distance;
        spot = new Vector2(hit.X, hit.Z);
        return distance <= furthest;
    }

    /// <summary>
    /// The spot of ground the middle of the screen looks at, or - looking further off than
    /// <paramref name="reach"/>, or at the sky - the spot under the point that far along the line of sight.
    /// </summary>
    /// <param name="ground">The ground's height at a spot (m), as it lies; null for level ground at 0.</param>
    public Vector2 AimAhead(float reach, Func<Vector2, float>? ground = null)
    {
        Vector3 ray = _camera.Forward;
        if (ground is null)
        {
            float distance = ray.Y < -1e-4f ? MathF.Min(_camera.Position.Y / -ray.Y, reach) : reach;
            Vector3 at = _camera.Position + ray * distance;
            return new Vector2(at.X, at.Z);
        }

        // Along the line of sight a little at a time, till it goes into the ground; then halved to where.
        const float Step = 0.1f;
        float before = 0f;
        for (float t = Step; t <= reach; t += Step)
        {
            Vector3 point = _camera.Position + ray * t;
            if (point.Y <= ground(new Vector2(point.X, point.Z)))
            {
                float into = t;
                for (int halving = 0; halving < 8; halving++)
                {
                    float middle = 0.5f * (before + into);
                    Vector3 at = _camera.Position + ray * middle;
                    (before, into) = at.Y <= ground(new Vector2(at.X, at.Z)) ? (before, middle) : (middle, into);
                }

                Vector3 met = _camera.Position + ray * into;
                return new Vector2(met.X, met.Z);
            }

            before = t;
        }

        Vector3 far = _camera.Position + ray * reach;
        return new Vector2(far.X, far.Z);
    }

    /// <summary>Draws the twelve edges of a box that stands square to the world.</summary>
    public void Box(UiDrawList draw, Vector3 min, Vector3 max, float thickness, UiColour colour)
    {
        for (int i = 0; i < 4; i++)
        {
            // Four edges each way: along x, along y and along z.
            float a = (i & 1) == 0 ? 0f : 1f;
            float b = (i & 2) == 0 ? 0f : 1f;
            Vector3 pick(float x, float y, float z) => new(float.Lerp(min.X, max.X, x), float.Lerp(min.Y, max.Y, y), float.Lerp(min.Z, max.Z, z));
            Line(draw, pick(0f, a, b), pick(1f, a, b), thickness, colour);
            Line(draw, pick(a, 0f, b), pick(a, 1f, b), thickness, colour);
            Line(draw, pick(a, b, 0f), pick(a, b, 1f), thickness, colour);
        }
    }

    /// <summary>Where a point of the world is on the screen (px). False if it is behind the camera.</summary>
    public bool TryProject(Vector3 world, out Vector2 screen)
    {
        Vector4 clip = Vector4.Transform(new Vector4(world, 1f), _viewProjection);
        screen = clip.W > Nearest ? ToScreen(clip) : default;
        return clip.W > Nearest;
    }

    /// <summary>Draws a straight line between two points of the world, as much of it as is in front of the camera.</summary>
    public void Line(UiDrawList draw, Vector3 from, Vector3 to, float thickness, UiColour colour)
    {
        Vector4 a = Vector4.Transform(new Vector4(from, 1f), _viewProjection);
        Vector4 b = Vector4.Transform(new Vector4(to, 1f), _viewProjection);
        if (a.W <= Nearest && b.W <= Nearest)
        {
            return;
        }

        // Cut off the part behind the camera.
        if (a.W <= Nearest)
        {
            a = Vector4.Lerp(a, b, (Nearest - a.W) / (b.W - a.W));
        }
        else if (b.W <= Nearest)
        {
            b = Vector4.Lerp(b, a, (Nearest - b.W) / (a.W - b.W));
        }

        draw.Line(ToScreen(a), ToScreen(b), thickness, colour);
    }

    private Vector2 ToScreen(Vector4 clip) => new((clip.X / clip.W * 0.5f + 0.5f) * _size.X, (clip.Y / clip.W * 0.5f + 0.5f) * _size.Y);
}
