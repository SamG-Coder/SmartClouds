#ifndef SMARTEARTH_EARTH_LAND_GLSL
#define SMARTEARTH_EARTH_LAND_GLSL

#include "earth_frame.glsl"

// The land the worked ground lies on (EarthRenderer, IEarthLand): the height of the ground as it was,
// before anything was dug or heaped there. What is kept of the earth (earth_map.glsl) is how far its
// surface is above or below that; on level ground it is 0 everywhere. The land is kept in squares
// round the camera, each twice as coarse as the one before, in one picture side by side - the same
// picture, read the same way, as the lawn draws the land from (SmartGrass include/land.glsl,
// landAt): so where worked ground meets the lawn, the two meet exactly.

layout(set = 1, binding = 6) uniform sampler2D landHeights;   // x = the ground's height (m), y = how deep water stands on it

bool onLand()
{
    return frame.land.x > 0.5;
}

// Samples kept clear of a square's edge, and over how many more it gives way to the next coarser
// square. Mirrors SmartGrass land.glsl, LAND_EDGE and LAND_BLEND.
const float EARTH_LAND_EDGE = 2.0;
const float EARTH_LAND_BLEND = 14.0;

// The finest square that holds a spot with room to spare, the spot in its samples, and how much of
// the answer is that square's rather than the next one's. Mirrors SmartGrass land.glsl, findLand.
void findLandOf(vec2 xz, out int level, out vec2 grid, out float keep)
{
    int levels = int(frame.land.z);
    float side = frame.land.y;
    float finest = frame.landLevels[0].z;
    vec2 away = abs(xz - frame.camera.xz);
    float far = max(away.x, away.y);
    level = int(clamp(floor(log2(max(far, 1e-3) / (finest * (0.5 * side - EARTH_LAND_EDGE - EARTH_LAND_BLEND)))), 0.0, float(levels - 1)));
    for (; level < levels; level++)
    {
        vec4 window = frame.landLevels[level];
        if (window.w < 0.5)
        {
            continue;
        }

        grid = xz / window.z;
        vec2 inSquare = grid - window.xy;
        float inside = min(min(inSquare.x, inSquare.y), min(side - 1.0 - inSquare.x, side - 1.0 - inSquare.y));
        if (inside >= EARTH_LAND_EDGE || level == levels - 1)
        {
            keep = level == levels - 1 ? 1.0 : smoothstep(EARTH_LAND_EDGE, EARTH_LAND_EDGE + EARTH_LAND_BLEND, inside);
            grid = clamp(grid, window.xy, window.xy + side - 1.001);
            return;
        }
    }

    level = levels - 1;
    grid = vec2(0.0);
    keep = 1.0;
}

ivec2 landTexelOf(int level, ivec2 grid)
{
    int side = int(frame.land.y);
    return ivec2(level * side + (grid.x & (side - 1)), grid.y & (side - 1));
}

// The ground's height between the four samples round a spot of one square.
float landOnLevelOf(int level, vec2 grid)
{
    vec2 below = floor(grid);
    vec2 f = grid - below;
    ivec2 i = ivec2(below);
    float a = texelFetch(landHeights, landTexelOf(level, i), 0).x;
    float b = texelFetch(landHeights, landTexelOf(level, i + ivec2(1, 0)), 0).x;
    float c = texelFetch(landHeights, landTexelOf(level, i + ivec2(0, 1)), 0).x;
    float d = texelFetch(landHeights, landTexelOf(level, i + ivec2(1, 1)), 0).x;
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

// The height of the ground as it was at a spot (m): 0 on level ground.
float landHeight(vec2 xz)
{
    if (!onLand())
    {
        return 0.0;
    }

    int level;
    vec2 grid;
    float keep;
    findLandOf(xz, level, grid, keep);
    float here = landOnLevelOf(level, grid);
    if (keep < 1.0)
    {
        vec4 window = frame.landLevels[level + 1];
        vec2 coarser = clamp(grid * 0.5, window.xy, window.xy + frame.land.y - 1.001);
        here = mix(landOnLevelOf(level + 1, coarser), here, keep);
    }

    return here;
}

// How steeply the land rises at a spot: metres up per metre along x and along z, across one of the
// finest samples each way (as the worked ground's own slope is, earth_map.glsl groundSlopeAt).
vec2 landSlope(vec2 xz)
{
    if (!onLand())
    {
        return vec2(0.0);
    }

    const float ACROSS = 0.05;
    return vec2(landHeight(xz + vec2(ACROSS, 0.0)) - landHeight(xz - vec2(ACROSS, 0.0)),
                landHeight(xz + vec2(0.0, ACROSS)) - landHeight(xz - vec2(0.0, ACROSS))) / (2.0 * ACROSS);
}

// How high the camera is over the ground under it: the measure of distance the blocks are cut by
// (Rendering/EarthBlocks.cs uses the same).
float eyeAboveGround()
{
    return frame.camera.y - frame.land.w;
}

#endif
