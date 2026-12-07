#ifndef SMARTBUILDINGS_CONCRETE_SLAB_GLSL
#define SMARTBUILDINGS_CONCRETE_SLAB_GLSL

#include "faces.glsl"
#include "coursing.glsl"
#include "building_noise.glsl"
#include "surface.glsl"
#include "shared/concrete_surface.glsl"

// Concrete laid in slabs: floors, paths, drives. The concrete itself, and what a slab of it
// looks like, is the street's footpath's (shared/concrete_surface.glsl); here a face is divided
// into its slabs and each point handed to that.

const float GROOVE_CLEAR = 0.05;   // a groove nearer than this to the edge of a face lies along that edge (m)
const float ONE_PIECE = 999.0;     // "slabs" longer than this are no slabs: the concrete is in one piece, with no grooves (m)

// What lies beyond each edge of a slab's top (face.pattern.w; Structure/Slab.cs, SlabEdges).
// Of the low four bits one is set for each edge the ground comes up to: the concrete is tooled
// smooth there, and dirty. Of the next four, one for each edge past which more of the same
// concrete goes on: a groove runs along it, as between any two slabs.
const uint EDGE_LEFT = 1u;    // where the face begins, along it
const uint EDGE_RIGHT = 2u;   // where it ends
const uint EDGE_FRONT = 4u;   // where it begins, up it
const uint EDGE_BACK = 8u;    // where it ends

// How far a point is from the nearest groove between slabs, one way (m): a great distance if
// there is none - the concrete is in one piece, or the nearest line the slabs are divided by is
// an edge where the concrete ends.
// p       the point in the pattern's coordinates, onFace the same point measured from the face's corner
// slab    size of a slab that way, extent the face's
// joined  whether more of the same concrete goes on past where the face begins (x) and ends (y)
float toGroove(float p, float onFace, float slab, float extent, bvec2 joined)
{
    if (slab > ONE_PIECE)
    {
        return 1e3;
    }

    float groove = floor(p / slab + 0.5) * slab;
    float grooveOnFace = groove - (p - onFace);
    bool there = grooveOnFace <= GROOVE_CLEAR ? joined.x : (grooveOnFace < extent - GROOVE_CLEAR || joined.y);
    return there ? abs(p - groove) : 1e3;
}

// What one point of a concrete face sends back.
// p       the point in the pattern's coordinates (m)
// onFace  the same point measured from the face's lower left corner (m)
// pixel   how far one pixel reaches along the pattern and up it (m)
// sun     unit vector towards the sun in the pattern's frame
Surface concreteAt(Face face, vec2 p, vec2 onFace, vec2 pixel, vec3 sun)
{
    float footprint = max(pixel.x, pixel.y);
    vec2 spot = p + float(face.seed & 1023u) * 0.37;   // no two pours are the same piece of concrete

    vec3 albedo;
    if (((face.bond >> 8u) & 0xffu) == LAYING_BEDS)
    {
        // The top: slabs side by side, a groove between each and the next.
        vec2 slab = face.unit.xy;
        vec2 extent = vec2(face.along.w, face.up.w);
        vec2 number = floor(p / slab) * step(slab, vec2(ONE_PIECE));   // concrete in one piece is all one slab
        vec2 onSlab = p - number * slab;

        uint ground = uint(face.pattern.w + 0.5);
        uint joined = ground >> 4u;
        float fromJoint = min(
            toGroove(p.x, onFace.x, slab.x, extent.x, bvec2((joined & EDGE_LEFT) != 0u, (joined & EDGE_RIGHT) != 0u)),
            toGroove(p.y, onFace.y, slab.y, extent.y, bvec2((joined & EDGE_FRONT) != 0u, (joined & EDGE_BACK) != 0u)));
        vec2 fromStart = vec2((ground & EDGE_LEFT) != 0u ? onFace.x : 1e3, (ground & EDGE_FRONT) != 0u ? onFace.y : 1e3);
        vec2 fromEnd = vec2((ground & EDGE_RIGHT) != 0u ? extent.x - onFace.x : 1e3, (ground & EDGE_BACK) != 0u ? extent.y - onFace.y : 1e3);
        float fromEdge = min(min(fromStart.x, fromStart.y), min(fromEnd.x, fromEnd.y));
        albedo = slabAlbedo(spot, onSlab, min(slab.y, extent.y), number.x * 3.0 + number.y, fromJoint, fromEdge,
                            cellSeed(ivec2(number), face.seed), footprint);
    }
    else
    {
        // An edge, as the formwork left it.
        albedo = concreteAlbedo(spot, footprint);
    }

    return Surface(albedo * max(sun.z, 0.0), albedo);
}

#endif
