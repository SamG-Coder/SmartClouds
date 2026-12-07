#version 460
#extension GL_GOOGLE_include_directive : require

// What a roof tile is to look at. The mesh (tile.vert) gives the tile its shape; here every pixel
// of it is given its concrete - the sand in it, what the weather has done to it - and lit: by the
// sun as the tile's own curve faces it and as the tiles round it stand in its way, and by the
// sky as far as the point lies open to it.

#include "include/building_light.glsl"
#include "include/faces.glsl"
#include "include/building_noise.glsl"
#include "include/tile_shape.glsl"
#include "shared/mirrored_light.glsl"

layout(location = 0) in vec3 inWorld;
layout(location = 1) in vec2 inOn;
layout(location = 2) in float inEdge;
layout(location = 3) flat in int inFace;

layout(location = 0) out vec4 outColour;

const float HAZE_DISTANCE = 6000.0;               // as for every face of a building (wall.frag)

const vec3 TILE_CLAY = vec3(0.345, 0.172, 0.098); // the tiles' colour: a terracotta, set from the photograph
const vec3 TILE_PALE = vec3(0.440, 0.300, 0.200); // what the weather has made of the crowns of the rolls: paler, sandy
const float TILE_VARIES = 0.26;                   // one tile to the next, by up to this much
const float CROWN_PALE = 0.42;                    // how far the crown of a roll has gone that way
const vec3 TILE_BLOOM = vec3(0.50, 0.41, 0.32);   // the pale bloom old concrete tiles take on, in soft patches
const float BLOOMED = 0.26;                       // how much of a patch of it covers what is under it
const float PAN_DARK = 0.30;                      // how much darker the pans are, where the dirt lies and the water runs
const float EDGE_DARK = 0.25;                     // ... and a tile's lower edge, which the rain does not wash
const float TILE_SANDY = 0.30;                    // how strongly the sand in the concrete shows, close to
const float TILE_SAND = 0.0018;                   // size of its grains (m)
const float TILE_BLOTCH = 0.30;                   // lighter and darker over a metre or so
const float TILE_MOTTLE = 0.34;                   // ... and over a hand's breadth
const float TILE_HOLLOW = 0.40;                   // how much of the light from all round the bottom of a pan loses
const float UNDER_BUTT = 0.55;                    // ... and the strip the course above hangs over
const vec3 CAP_BEDDING = vec3(0.24, 0.17, 0.13);  // the mortar the capping tiles are bedded in, coloured to go with them

// A moulding - a skirting, a cornice: paint on timber or plaster, its curve the mesh's own.
void moulding(Face face)
{
    vec3 across = face.along.xyz, run = face.up.xyz, out_ = cross(across, run);
    float viewDistance = distance(frame.camera.xyz, inWorld);
    float footprint = viewDistance * frame.camera.w;

    // The way the surface looks: round its outline, or - on an end - back along its run.
    vec2 looks = face.bond == SHAPE_SKIRTING ? skirtingLooks(inOn.x) : corniceLooks(inOn.x, face.along.w);
    vec3 normal = inEdge > 0.5 ? (inEdge > 1.5 ? run : -run) : normalize(across * looks.x + out_ * looks.y);

    // The paint: even, with the faint marks of the brush along the run.
    vec2 spot = vec2(inOn.y, inOn.x * face.along.w * 1.6) + float(face.seed & 1023u) * 0.37;
    vec3 albedo = face.unit.rgb * (1.0 + (variationAt(spot * vec2(0.08, 1.0), 0.004, 3, 6.1, footprint) - 0.5) * 0.05);

    // A cornice's hollow lies a little less open to the light than a flat wall; so does the foot of a skirting.
    float open = face.bond == SHAPE_CORNICE ? 1.0 - 0.14 * sin(3.14159265 * inOn.x) : 1.0 - 0.25 * smoothstep(0.06, 0.0, inOn.x);

    WallLight light = wallLightAt(inWorld, normal);
    vec3 allRound = lightFromAllRound(normal, light);
    vec3 toCamera = (frame.camera.xyz - inWorld) / viewDistance;
    vec3 mirrored = mirroredBy(normal, toCamera, frame.sun.xyz, mix(8.0, 90.0, face.unit.w), vec3(0.0), allRound);
    vec3 colour = (albedo * max(dot(normal, frame.sun.xyz), 0.0) * light.sun + albedo * open * allRound) * LIGHT_CORRECTION + mirrored;

    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;
    outColour = vec4(mix(sky, colour, exp(-viewDistance / HAZE_DISTANCE)), frame.cover.x);
}

void main()
{
    Face face = faces[inFace];
    if (face.bond >= SHAPE_SKIRTING)
    {
        moulding(face);
        return;
    }

    if (inOn.x * face.unit.x + inOn.y * face.unit.y + face.unit.z < 0.0)
    {
        discard;   // the part of a cut piece that was cut away
    }

    vec3 along = face.along.xyz, up = face.up.xyz, out_ = cross(along, up);
    float viewDistance = distance(frame.camera.xyz, inWorld);
    float footprint = viewDistance * frame.camera.w;
    vec3 sunIn = vec3(dot(frame.sun.xyz, along), dot(frame.sun.xyz, up), dot(frame.sun.xyz, out_));   // towards the sun, as the piece sees it
    vec2 p = face.pattern.xy + inOn;   // the point on the roof
    vec2 spot = p + float(face.seed & 1023u) * 0.37;
    uint seed = cellSeed(ivec2(floor(face.pattern.xy * 20.0 + 0.5)), face.seed);

    vec3 albedo, lean;   // lean: the surface's normal as the piece sees it (across, along, out)
    float open = 1.0, lit = 1.0;
    if (face.bond == SHAPE_CAPPING)
    {
        float aside = inOn.x;
        float reach = 0.002;
        float slope = (cappingProfile(aside + reach) - cappingProfile(aside - reach)) / (2.0 * reach);
        lean = normalize(vec3(-slope, CAP_LAPS / face.up.w, 1.0));
        float mottle = variationAt(spot, 0.05, 3, 9.7, footprint);
        albedo = TILE_CLAY * (1.0 + (nextRandom(seed) - 0.5) * TILE_VARIES);
        albedo = mix(albedo, TILE_PALE, CROWN_PALE * 0.6 * step(abs(aside), CAP_FLAT + 0.01));
        albedo *= 1.0 + (mottle - 0.5) * TILE_MOTTLE;
        albedo *= 1.0 + speckAt(spot, TILE_SAND) * TILE_SANDY * seenAt(footprint, TILE_SAND);
        if (inEdge > 0.5)
        {
            // Its lower end, and the bedding along its edges: what looks out sideways.
            bool bedding = abs(aside) > face.along.w - 0.002;
            albedo = bedding ? CAP_BEDDING * (1.0 + (variationAt(spot, 0.02, 3, 5.1, footprint) - 0.5) * 0.3) : albedo * (1.0 - EDGE_DARK);
            lean = bedding ? normalize(vec3(sign(aside), 0.0, 0.25)) : vec3(0.0, -1.0, 0.0);
            open = 0.75;
        }
    }
    else
    {
        vec2 size = vec2(face.along.w, face.up.w);
        float across = inOn.x / size.x, alongIt = inOn.y / size.y;
        float crown = tileProfile(across) / ROLL_HEIGHT;

        // The lean of the tile there: from how its height changes across it, and its tilt along it.
        float reach = max(0.5 * footprint, 0.001) / size.x;
        float slope = (tileProfile(min(across + reach, 1.0)) - tileProfile(max(across - reach, 0.0))) / (2.0 * reach * size.x);
        lean = normalize(vec3(-slope, TILE_BUTT / size.y, 1.0));

        albedo = TILE_CLAY * (1.0 + (nextRandom(seed) - 0.5) * TILE_VARIES);
        float weather = variationAt(spot, 0.9, 4, 3.1, footprint);
        float mottle = variationAt(spot, 0.05, 3, 9.7, footprint);
        albedo = mix(albedo, TILE_PALE, CROWN_PALE * crown * crown * (0.6 + 0.8 * weather));
        albedo *= (1.0 + (weather - 0.5) * TILE_BLOTCH) * (1.0 + (mottle - 0.5) * TILE_MOTTLE);
        albedo *= 1.0 - PAN_DARK * (1.0 - crown) * (0.5 + mottle);

        // Bloom: more of it on some tiles than others, and on the crowns, where the water does not run.
        float bloom = variationAt(spot + 11.3, 0.06, 4, 17.9, footprint);
        float patchy = smoothstep(0.35, 0.80, bloom + 0.3 * (nextRandom(seed) - 0.5)) * (0.4 + 0.6 * crown);
        albedo = mix(albedo, TILE_BLOOM * (0.8 + 0.4 * mottle), BLOOMED * patchy);
        albedo *= 1.0 + speckAt(spot, TILE_SAND) * TILE_SANDY * seenAt(footprint, TILE_SAND);

        // How open the point lies: the bottom of a pan less than a crown, and least what the course above hangs over.
        open = 1.0 - TILE_HOLLOW * (1.0 - crown) - UNDER_BUTT * smoothstep(0.80, 1.0, alongIt);
        if (inEdge > 0.5)
        {
            lean = vec3(0.0, -1.0, 0.0);   // its lower edge looks down the slope
            albedo *= 1.0 - EDGE_DARK;
            open = 0.8;
        }

        // Whether a roll, or the butt of the course above, stands between the point and the sun.
        if (sunIn.z > 0.02)
        {
            float here = tilesHeight(p, size) + 0.002;
            vec2 towards = sunIn.xy / sunIn.z;
            for (int i = 1; i <= 10; i++)
            {
                float rise = 0.006 * float(i);
                lit = min(lit, 1.0 - saturate((tilesHeight(p + towards * rise, size) - (here + rise)) / 0.004));
            }
        }
    }

    vec3 normal = normalize(along * lean.x + up * lean.y + out_ * lean.z);
    WallLight light = wallLightAt(inWorld, normal);
    vec3 allRound = lightFromAllRound(normal, light);
    vec3 colour = (albedo * max(dot(normal, frame.sun.xyz), 0.0) * lit * light.sun + albedo * max(open, 0.1) * allRound) * LIGHT_CORRECTION
        + allRound * MIRRORED;

    vec3 sky = texelFetch(skyImage, ivec2(gl_FragCoord.xy), 0).rgb;
    outColour = vec4(mix(sky, colour, exp(-viewDistance / HAZE_DISTANCE)), frame.cover.x);
}
