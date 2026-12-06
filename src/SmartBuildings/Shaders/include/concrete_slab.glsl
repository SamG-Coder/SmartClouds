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

const float GROOVE_CLEAR = 0.05;   // a groove nearer than this to the edge of the concrete is no groove: the slabs end there (m)

// How far a point is from the nearest groove between slabs, one way (m): a great distance if the
// nearest line the slabs are divided by is the edge of the concrete itself.
// p     the point in the pattern's coordinates, onFace the same point measured from the face's corner
// slab  size of a slab that way, extent the face's
float toGroove(float p, float onFace, float slab, float extent)
{
    float groove = floor(p / slab + 0.5) * slab;
    float grooveOnFace = groove - (p - onFace);
    return grooveOnFace > GROOVE_CLEAR && grooveOnFace < extent - GROOVE_CLEAR ? abs(p - groove) : 1e3;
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
        vec2 number = floor(p / slab);
        vec2 onSlab = p - number * slab;
        float fromJoint = min(toGroove(p.x, onFace.x, slab.x, extent.x), toGroove(p.y, onFace.y, slab.y, extent.y));
        vec2 toEdge = min(onFace, extent - onFace);
        float fromEdge = face.pattern.w > 0.5 ? min(toEdge.x, toEdge.y) : 1e3;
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
