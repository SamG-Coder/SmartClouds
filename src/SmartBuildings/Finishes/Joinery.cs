using System.Numerics;
using SmartBuildings.Structure;

namespace SmartBuildings.Finishes;

/// <summary>How a doorway is fitted out.</summary>
/// <param name="Leaves">How many doors hang in it: one, or a pair that meet in the middle.</param>
/// <param name="Leaf">What the doors are painted with.</param>
/// <param name="Trim">What the frame and the architraves are painted with.</param>
/// <param name="Open">How far open the doors stand: 0 shut, 1 as far as they go.</param>
/// <param name="HingedAtEnd">For a single door: true to hang it on the far side of the opening instead of the near one.</param>
/// <param name="Identity">A number of the doorway's own, by which the brush marks on its timber are told from another's.</param>
/// <param name="AgainstWall">True if a wall stands beside the doorway on the side the doors open to: they then stop short of it instead of swinging past square.</param>
public readonly record struct DoorFit(
    int Leaves, Paint Leaf, Paint Trim, float Open = 0f, bool HingedAtEnd = false, int Identity = 0, bool AgainstWall = false);

/// <summary>
/// The joinery of a house, as the boards it is made of: a door in its frame with architraves
/// round it and its handle on it, a skirting along the foot of a wall. Sizes are those of the
/// door and the room in the reference photographs, and of the trade: a 40 mm door in a 30 mm
/// frame, 66 by 18 mm architraves, a 92 by 15 mm skirting.
/// </summary>
public static class Joinery
{
    public const float LeafThickness = 0.040f;
    public const float JambThickness = 0.030f;
    public const float ArchitraveWidth = 0.066f;
    public const float ArchitraveThickness = 0.018f;
    public const float SkirtingHeight = 0.092f;
    public const float SkirtingThickness = 0.015f;

    /// <summary>How far an architrave is set back from the edge of the frame it covers (m).</summary>
    private const float Quirk = 0.006f;

    /// <summary>The gap left round a door so that it can swing (m), and under it.</summary>
    private const float Clearance = 0.003f;
    private const float UnderDoor = 0.005f;

    /// <summary>How far an open door swings (radians): a little past square to the wall it is in.</summary>
    private const float FullyOpen = 1.66f;

    /// <summary>
    /// ... and how far beside a wall that stands square to its own: just short of that wall, where
    /// the handle on its far face comes to rest against the brick.
    /// </summary>
    private const float OpenAgainstWall = 1.535f;

    /// <summary>How far an architrave reaches past the opening it frames (m): what a skirting has to stop short of.</summary>
    public static float ArchitraveReach => ArchitraveWidth - JambThickness + Quirk;

    /// <summary>
    /// A door in an opening: the frame lining the opening, the door - or pair of doors - hung in it,
    /// architraves round it on both faces of the wall, handles and hinges.
    /// <para>
    /// The doors open away from the front, and hang level with the wall's back; the front is the
    /// side they show their bolection mouldings to. To have them open the other way, give the
    /// opening as it is seen from the other side of the wall.
    /// </para>
    /// </summary>
    /// <param name="foot">The opening's lower left corner on the front of the wall, as seen from the front (m).</param>
    /// <param name="along">The way the front runs, from that corner to the right (x, z).</param>
    /// <param name="width">Width of the opening (m).</param>
    /// <param name="height">Its height.</param>
    /// <param name="depth">The wall's thickness: how far behind the front its back is.</param>
    public static IEnumerable<Part> Door(Vector3 foot, Vector2 along, float width, float height, float depth, DoorFit fit)
    {
        along = Vector2.Normalize(along);
        Vector3 a = new(along.X, 0f, along.Y);
        Vector3 up = Vector3.UnitY;
        Vector3 front = new(-a.Z, 0f, a.X);    // the way the wall's front looks
        Vector3 back = -front;
        Vector2 backOnGround = new(back.X, back.Z);
        Vector2 frontOnGround = -backOnGround;
        int identity = fit.Identity == 0 ? 0 : fit.Identity * 31;
        Paint trim = fit.Trim.In(MathF.Max(fit.Trim.Sheen, 0.6f));
        Paint leafPaint = fit.Leaf.In(MathF.Max(fit.Leaf.Sheen, 0.6f));

        // The frame: a jamb down each side of the opening and a head across the top.
        yield return new Board(foot + a * JambThickness, backOnGround, depth, height, JambThickness, trim) { Identity = identity + 1 };
        yield return new Board(foot + a * (width - JambThickness) + back * depth, frontOnGround, depth, height, JambThickness, trim) { Identity = identity + 2 };
        yield return new Board(
            foot + a * JambThickness + up * (height - JambThickness), along, width - 2f * JambThickness, JambThickness, depth, trim) { Identity = identity + 3 };

        // Architraves round it, on the front and on the back: the same, seen from either side.
        foreach (Part part in Architraves(foot + front * ArchitraveThickness, along, width, height, trim, identity + 4))
        {
            yield return part;
        }

        foreach (Part part in Architraves(foot + a * width + back * (depth + ArchitraveThickness), -along, width, height, trim, identity + 8))
        {
            yield return part;
        }

        // The doors. Each hangs on the back edge of its jamb and swings about it, away from the front.
        int leaves = Math.Clamp(fit.Leaves, 1, 2);
        float clear = width - 2f * JambThickness;
        float leafWidth = (clear - (leaves + 1) * Clearance) / leaves;
        float leafHeight = height - JambThickness - Clearance - UnderDoor;
        float angle = Math.Clamp(fit.Open, 0f, 1f) * (fit.AgainstWall ? OpenAgainstWall : FullyOpen);
        for (int leaf = 0; leaf < leaves; leaf++)
        {
            bool atEnd = leaves == 2 ? leaf == 1 : fit.HingedAtEnd;

            // The hinge: on the plane of the wall's back, at the edge of the door. From it the door
            // runs along the wall when shut, and turns towards the back as it opens.
            float hingeAt = atEnd ? width - JambThickness - Clearance : JambThickness + Clearance;
            Vector3 hinge = foot + a * hingeAt + back * depth + up * UnderDoor;
            Vector3 fromHinge = (atEnd ? -a : a) * MathF.Cos(angle) + back * MathF.Sin(angle);
            Vector3 leafAlong = atEnd ? -fromHinge : fromHinge;                 // the way its outside face runs, left to right
            Vector3 leafFront = new(-leafAlong.Z, 0f, leafAlong.X);             // the way that face looks
            Vector3 corner = hinge + (atEnd ? fromHinge * leafWidth : Vector3.Zero) + leafFront * LeafThickness;
            Vector2 leafOnGround = new(leafAlong.X, leafAlong.Z);
            yield return new Board(corner, leafOnGround, leafWidth, leafHeight, LeafThickness, leafPaint)
            {
                Front = Moulding.DoorOutside,
                Back = Moulding.DoorInside,
                Solid = true,
                Identity = identity + 12 + leaf,
            };

            // Its handle, the same on both faces: a plate, and a lever on a short neck. The lever
            // points back towards the hinges.
            const float PlateWidth = 0.045f, PlateHeight = 0.170f, PlateProud = 0.008f, HandleHeight = 1.00f, FromEdge = 0.058f;
            const float LeverLength = 0.125f, LeverThick = 0.018f, LeverProud = 0.050f, Neck = 0.020f;
            float plateAt = atEnd ? FromEdge - 0.5f * PlateWidth : leafWidth - FromEdge - 0.5f * PlateWidth;   // along the outside face
            float pivot = plateAt + 0.5f * PlateWidth;
            float leverAt = atEnd ? pivot - 0.5f * Neck : pivot + 0.5f * Neck - LeverLength;
            float leverUp = HandleHeight - UnderDoor + 0.035f;
            foreach (bool outside in new[] { true, false })
            {
                // A point of the door's own: so far along its outside face, so high, standing so far off the face in question.
                Vector3 On(float far, float high, float proud) =>
                    corner + leafAlong * far + up * high + (outside ? leafFront * proud : -leafFront * (LeafThickness + proud));
                Vector2 faceAlong = outside ? leafOnGround : -leafOnGround;
                float Left(float far, float length) => outside ? far : far + length;   // the left end of a piece, as that face sees it

                yield return new Board(
                    On(Left(plateAt, PlateWidth), HandleHeight - UnderDoor - 0.5f * PlateHeight + 0.02f, PlateProud), faceAlong,
                    PlateWidth, PlateHeight, PlateProud, Metal.Chrome) { Front = Moulding.Plate };
                yield return new Board(
                    On(Left(pivot - 0.5f * Neck, Neck), leverUp - 0.5f * Neck, LeverProud - LeverThick), faceAlong,
                    Neck, Neck, LeverProud - LeverThick - PlateProud, Metal.Chrome) { Front = Moulding.Bar };
                yield return new Board(
                    On(Left(leverAt, LeverLength), leverUp - 0.5f * LeverThick, LeverProud), faceAlong,
                    LeverLength, LeverThick, LeverThick, Metal.Chrome) { Front = Moulding.Bar };
            }

            // Its hinges: three knuckles on the jamb, on the side the door opens to.
            const float KnuckleWidth = 0.013f, KnuckleHeight = 0.100f, KnuckleProud = 0.009f;
            foreach (float high in new[] { 0.13f, 0.5f * leafHeight - 0.10f, leafHeight - 0.215f })
            {
                Vector3 knuckle = foot + a * (hingeAt + (atEnd ? 0.5f : -0.5f) * KnuckleWidth + 0.5f * KnuckleWidth)
                                + back * (depth + KnuckleProud) + up * (UnderDoor + high);
                yield return new Board(knuckle, -along, KnuckleWidth, KnuckleHeight, KnuckleProud, Metal.Steel) { Front = Moulding.Bar };
            }
        }
    }

    /// <summary>The architraves round one side of an opening: a leg up each side and a head across the top, mitred into them.</summary>
    /// <param name="foot">The opening's lower left corner as that side sees it, on the plane the architraves' fronts lie in.</param>
    private static IEnumerable<Part> Architraves(Vector3 foot, Vector2 along, float width, float height, Paint trim, int identity)
    {
        Vector3 a = new(along.X, 0f, along.Y);
        float inner = JambThickness - Quirk;                 // from the opening's edge in to the architrave's inner edge
        float outer = ArchitraveWidth - inner;               // ... and out to its outer edge
        float legs = height - inner;                         // the legs stop where the head begins
        yield return new Board(foot - a * outer, along, ArchitraveWidth, legs, ArchitraveThickness, trim)
        {
            Front = Moulding.Strip,
            Ends = StripEnds.Upright,
            Identity = identity,
        };
        yield return new Board(foot + a * (width - inner), along, ArchitraveWidth, legs, ArchitraveThickness, trim)
        {
            Front = Moulding.Strip,
            Ends = StripEnds.Upright | StripEnds.OuterFar,
            Identity = identity + 1,
        };
        yield return new Board(foot - a * outer + Vector3.UnitY * legs, along, width + 2f * outer, ArchitraveWidth, ArchitraveThickness, trim)
        {
            Front = Moulding.Strip,
            Ends = StripEnds.OuterFar | StripEnds.MitredAtStart | StripEnds.MitredAtEnd,
            Identity = identity + 2,
        };
    }

    /// <summary>A skirting along the foot of a wall.</summary>
    /// <param name="foot">Where it begins, on the face of the wall and on the floor, as seen from in front of the wall (m).</param>
    /// <param name="along">The way the wall's face runs from there, to the right (x, z).</param>
    public static Part Skirting(Vector3 foot, Vector2 along, float length, Paint paint, int identity = 0)
    {
        along = Vector2.Normalize(along);
        Vector3 front = new(-along.Y, 0f, along.X);
        return new Board(foot + front * SkirtingThickness, along, length, SkirtingHeight, SkirtingThickness, paint.In(MathF.Max(paint.Sheen, 0.6f)))
        {
            Front = Moulding.Skirting,
            Ends = StripEnds.OuterFar,
            Identity = identity,
        };
    }
}
