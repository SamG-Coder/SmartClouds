#ifndef SMARTROADS_FOOTPATH_GLSL
#define SMARTROADS_FOOTPATH_GLSL

#include "concrete.glsl"

// The footpaths: concrete laid a slab at a time (shared/concrete_surface.glsl), one slab after
// another along the road.

// across  metres across the path from its edge nearer the road
// along   metres along the road
// side    -1 for one side of the road, +1 for the other
vec3 pathRadiance(float across, float along, float side, vec3 view, RoadLight light, float footprint)
{
    float width = frame.path.y;
    float slabLength = frame.path.w;
    vec2 spot = vec2(across + (side < 0.0 ? 0.0 : 57.3), along);

    // Which slab, and where on it. The grooves of both paths fall a whole number of slabs from
    // where the road starts, so that whatever is laid up to a path can carry them on.
    float slabs = along / slabLength;
    uint seed = cellSeed(ivec2(int(floor(slabs)), side < 0.0 ? 2 : 3), 71u);
    vec2 onSlab = vec2(across, fract(slabs) * slabLength);
    float fromJoint = (fract(slabs + 0.5) - 0.5) * slabLength;
    float fromEdge = min(across, width - across);

    vec3 albedo = slabAlbedo(spot, onSlab, slabLength, floor(slabs), fromJoint, fromEdge, seed, footprint);
    return hardSurfaceRadiance(albedo, vec3(0.0, 1.0, 0.0), view, SHINE_CONCRETE, light);
}

#endif
