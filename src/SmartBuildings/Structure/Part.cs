using System.Numerics;
using SmartEngine.Scene;
using SmartEngine.Scene.Collision;

namespace SmartBuildings.Structure;

/// <summary>
/// One piece of a building: a wall, a pier. A part knows where it stands and what it is made of,
/// and can turn itself into the flat faces that are drawn.
/// </summary>
public abstract record Part
{
    /// <summary>The same part somewhere else: every point (x, z) of it moved by the transform, which may shift and turn but not stretch.</summary>
    public abstract Part Placed(in Matrix3x2 onto);

    /// <summary>
    /// 0 for a part that is a piece by itself. Parts of one building with the same other number are
    /// one piece of material cut into several shapes: they share their random numbers, so nothing
    /// shows where one ends and the next begins.
    /// </summary>
    internal virtual int Piece => 0;

    /// <summary>Adds every face of the part that can be seen.</summary>
    internal abstract void AddFaces(FaceList faces);

    /// <summary>Adds the part as something solid: the boxes that anyone moving about runs into, or stands on.</summary>
    internal abstract void AddObstacles(List<Obstacle> obstacles);

    /// <summary>Adds the ground the part covers so that nothing can grow there: for most parts, none.</summary>
    internal virtual void AddPaving(List<GroundRectangle> paving)
    {
    }
}
