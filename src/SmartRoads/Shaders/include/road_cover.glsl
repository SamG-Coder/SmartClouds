#ifndef SMARTROADS_ROAD_COVER_GLSL
#define SMARTROADS_ROAD_COVER_GLSL

#include "surface.glsl"
#include "markings.glsl"
#include "road_materials.glsl"

// What time has left on the road at one spot: how far its colours have aged, the dust, the dirt
// and the paint. Worked out once for a pixel and used by everything that colours it.
struct RoadCover
{
    float aged;    // how far the spot has gone from new to old in colour, 0 to 1
    float dust;    // how much dust lies there, 0 to 1
    float mottle;  // how much lighter or darker than usual dirt makes it: about 1
    float paint;   // how much paint lies there: 0 off a line or where it has flaked away, 1 on sound paint
};

RoadCover roadCoverAt(vec2 road, RoadState state, float footprint)
{
    RoadCover cover;
    cover.aged = agedBy(state.wear);
    cover.dust = cover.aged > 0.0 ? dustAt(road, footprint) * cover.aged : 0.0;   // a new road holds none
    cover.mottle = mottleAt(road, footprint);
    cover.paint = lineAt(road) > 0.0 ? paintLeftAt(road, footprint) : 0.0;         // most of the road is not on a line
    return cover;
}

#endif
