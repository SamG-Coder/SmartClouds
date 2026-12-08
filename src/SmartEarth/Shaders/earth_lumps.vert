#version 460
#extension GL_GOOGLE_include_directive : require

// The clods of topsoil and the stones of the gravelly earth, each a lump of its own standing on
// the ground: real shapes with real edges, as the blades of the lawn beside them are. There is
// no vertex buffer and no list of lumps: gl_InstanceIndex says which cell of the lumps' grid in
// which block of ground (include/earth_blocks.glsl), the grain of that cell says where the lump
// lies and how big it is (include/earth_grains.glsl - the same grain whose dark the ground's
// own shader puts under it), and gl_VertexIndex which corner of the lump.

#include "include/earth_map.glsl"
#include "include/earth_blocks.glsl"
#include "include/earth_soil.glsl"

layout(push_constant) uniform LumpPass
{
    vec4 pass;   // x = cells of the lumps' grid along the side of a block, y = 0 for the lumps, 1 for the big ones,
                 // z = where the blocks of this size begin in the list, w = 1 for lumps of 32 faces, 0 for 8
} lumpPass;

layout(location = 0) out vec3 outWorld;        // world position (m)
layout(location = 1) out vec3 outNormal;
layout(location = 2) out float outUp;          // 0 where the lump meets the ground, 1 at its top
layout(location = 3) flat out vec4 outLump;    // x = its random number, y = 1 for a stone, 0 for a clod, z = how loose the earth lies, w = 1 for a big one
layout(location = 4) flat out ivec2 outCell;   // the cell of its grain

// A position that produces no pixels: every vertex of a lump that is not there goes here.
const vec4 NOWHERE = vec4(0.0, 0.0, 2.0, 1.0);

// A corner of a ball with flat faces: the eight faces of an octahedron, or each of them cut in four.
vec3 ballCorner(int vertex, bool fine)
{
    int face = vertex / 3, corner = vertex % 3;
    int part = fine ? face % 4 : -1;
    face = fine ? face / 4 : face;
    vec3 a = vec3((face & 1) != 0 ? 1.0 : -1.0, 0.0, 0.0);
    vec3 b = vec3(0.0, (face & 2) != 0 ? 1.0 : -1.0, 0.0);
    vec3 c = vec3(0.0, 0.0, (face & 4) != 0 ? 1.0 : -1.0);
    if (part < 0)
    {
        return corner == 0 ? a : corner == 1 ? b : c;
    }

    vec3 ab = normalize(a + b), bc = normalize(b + c), ca = normalize(c + a);
    if (part == 0) return corner == 0 ? a : corner == 1 ? ab : ca;
    if (part == 1) return corner == 0 ? ab : corner == 1 ? b : bc;
    if (part == 2) return corner == 0 ? ca : corner == 1 ? bc : c;
    return corner == 0 ? ab : corner == 1 ? bc : ca;
}

void main()
{
    gl_Position = NOWHERE;
    outWorld = vec3(0.0);
    outNormal = vec3(0.0, 1.0, 0.0);
    outUp = 0.0;
    outLump = vec4(0.0);
    outCell = ivec2(0);

    int across = int(lumpPass.pass.x);
    bool big = lumpPass.pass.y > 0.5;
    Block block = blocks[int(lumpPass.pass.z) + gl_InstanceIndex / (across * across)];
    int within = gl_InstanceIndex % (across * across);
    float size = block.size / float(across);   // the side of a cell of the lumps' grid
    ivec2 cell = ivec2(round(block.origin / size)) + ivec2(within % across, within / across);

    // Most cells hold no lump whatever the ground is like: those are left before anything is looked up.
    GrainLayer anywhere = big ? bigLumps(1.0, 0.0) : lumps(1.0, 0.0);
    if (grainChance(cell, anywhere) >= (big ? MOST_BIG_LUMPS : MOST_LUMPS))
    {
        return;
    }

    // Where the grain of this cell lies - which does not depend on what the ground is like - and what the ground is like there.
    vec2 xz = grainIn(cell, anywhere).site * size;
    float reach = big ? BIG_LUMPS_TO : LUMPS_TO;
    float shown = 1.0 - smoothstep(0.75 * reach, reach, length(vec3(xz - frame.camera.xz, eyeAboveGround())));
    if (shown <= 0.0)
    {
        return;
    }

    Ground ground = smoothGroundAt(xz);
    shown *= 1.0 - smoothstep(0.0, 0.5, ground.cover);   // nothing where lawn is left to stand in
    if (shown <= 0.0)
    {
        return;
    }

    float gravelly = step(0.5, gravelAt(xz, ground.gravel));
    Grain grain = grainIn(cell, big ? bigLumps(ground.loose, gravelly) : lumps(ground.loose, gravelly));
    if (grain.ball <= 0.0)
    {
        return;
    }

    // The lump: the ball its grain is the cap of, whole, every corner pulled out or pushed in a
    // little - a clod more than a stone, which water has worn round.
    vec3 corner = ballCorner(gl_VertexIndex, lumpPass.pass.w > 0.5);
    float wobble = smoothNoise(vec2(corner.x * 1.9 + corner.y * 2.7, corner.z * 1.9 - corner.y * 1.3) + grain.seed * 31.0, 111u);
    float pulled = 1.0 + mix(0.62, 0.30, gravelly) * (wobble - 0.5);
    vec3 axes = vec3(grain.radii.x, grain.ball, grain.radii.y) * vec3(1.0 / sqrt(GRAIN_SUNK), 1.0, 1.0 / sqrt(GRAIN_SUNK)) * (size * shown);
    vec3 local = corner * axes * pulled;

    // It lies on the ground as the ground lies: on the side of a heap it leans with the slope.
    vec2 lie = groundSlopeAt(xz) + landSlope(xz);
    vec3 up = normalize(vec3(-lie.x, 1.0, -lie.y));
    vec3 alongIt = normalize(vec3(grain.along.x, dot(grain.along, lie), grain.along.y));
    vec3 acrossIt = cross(up, alongIt);
    vec3 foot = vec3(xz.x, landHeight(xz) + ground.height, xz.y) + up * (grain.lift * size * shown);
    vec3 world = foot - up * (grain.ball * GRAIN_FOOT * size * shown) + alongIt * local.x + up * local.y + acrossIt * local.z;
    vec3 outward = corner / axes;   // (how a ball squashed to these sizes faces at this corner)

    gl_Position = frame.viewProjection * vec4(world, 1.0);
    outWorld = world;
    outNormal = normalize(alongIt * outward.x + up * outward.y + acrossIt * outward.z);
    outUp = saturate(dot(world - foot, up) / max(grain.ball * (1.0 - GRAIN_FOOT) * size * shown, 1e-6));
    outLump = vec4(grain.seed, gravelly, ground.loose, big ? 1.0 : 0.0);
    outCell = cell;
}
