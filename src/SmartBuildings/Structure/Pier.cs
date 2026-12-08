using System.Numerics;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>
/// A solid block of masonry standing on the ground: a pier, a gatepost, a chimney breast. Its four
/// sides are bonded round its corners, each beginning where the one before it ended.
/// </summary>
/// <param name="Corner">The front's left corner as seen from the front (x, z), in metres.</param>
/// <param name="Along">Direction of the front, from that corner to the right; it is made a unit vector. The pier lies behind its front.</param>
/// <param name="Width">Length of the front (m).</param>
/// <param name="Depth">Front to back (m).</param>
/// <param name="Height">Height (m).</param>
/// <param name="Material">What it is built of.</param>
public sealed record Pier(Vector2 Corner, Vector2 Along, float Width, float Depth, float Height, BuildingMaterial Material) : Part
{
    /// <summary>A number of the pier's own, by which its bricks are told from another's (see <see cref="Wall.Identity"/>); 0 to have it numbered by its place in its building.</summary>
    public int Identity { get; init; }

    /// <summary>The height its foot stands at (m): 0 on level ground; on land, the ground its building stands on.</summary>
    public float Base { get; init; }

    internal override int Piece => Identity;

    public Vector2 Along { get; } = Along.LengthSquared() > 1e-12f
        ? Vector2.Normalize(Along)
        : throw new ArgumentException("A pier needs a direction.", nameof(Along));

    public override Part Placed(in Matrix3x2 onto) =>
        new Pier(Vector2.Transform(Corner, onto), Vector2.TransformNormal(Along, onto), Width, Depth, Height, Material) { Identity = Identity, Base = Base };

    internal override void AddObstacles(List<Obstacle> obstacles)
    {
        Vector2 back = new(Along.Y, -Along.X);
        obstacles.Add(new Obstacle(Corner + Along * (0.5f * Width) + back * (0.5f * Depth), Along, 0.5f * Width, 0.5f * Depth, Base, Base + Height));
    }

    internal override void AddFaces(FaceList faces)
    {
        if (Width <= 0f || Depth <= 0f || Height <= 0f)
        {
            throw new InvalidOperationException("A pier needs a width, a depth and a height.");
        }

        Vector3 along = new(Along.X, 0f, Along.Y);
        Vector3 up = Vector3.UnitY;
        Vector3 outward = new(-along.Z, 0f, along.X);
        Vector3 back = -outward;
        Vector3 corner = new(Corner.X, Base, Corner.Y);
        Coursing coursing = Material.Coursing;

        // The four sides in the order one walks round them with the pier on the left; each is
        // given by its left corner as seen from outside, the direction it runs in, and its length.
        ReadOnlySpan<(Vector3 Origin, Vector3 Along, float Length)> sides =
        [
            (corner, along, Width),
            (corner + along * Width, back, Depth),
            (corner + along * Width + back * Depth, -along, Width),
            (corner + back * Depth, outward, Depth),
        ];

        // Each side begins its courses the other way from the side before it wherever that side is
        // an even number of steps long; which sides begin the top course with a whole unit is what
        // the top needs to know to show that course from above.
        int topCourse = (int)MathF.Floor((Height - 0.5f * coursing.UnitHeight) / coursing.CourseHeight);
        int course = 0;
        int wholeFirst = 0;
        for (int i = 0; i < sides.Length; i++)
        {
            (Vector3 origin, Vector3 direction, float length) = sides[i];
            faces.Add(Material, Laying.Courses, origin, direction, length, up, Height, new Vector2(0f, course * coursing.CourseHeight));
            if (coursing.ShiftOf(topCourse + course) == 0f)
            {
                wholeFirst |= 1 << i;
            }

            course += Coursing.CourseSwap(coursing.StepsIn(length + coursing.Joint));
        }

        faces.Add(Material, Laying.BlockTop, corner + up * Height, along, Width, back, Depth, Vector2.Zero, extra: wholeFirst);
    }
}
