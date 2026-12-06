#ifndef SMARTROADS_ASPHALT_AFAR_GLSL
#define SMARTROADS_ASPHALT_AFAR_GLSL

#include "road_light.glsl"
#include "road_cover.glsl"

// The road too far away to make out its chips: the average colour they have, lit the way they
// are on average, with the sheen they make together and the grain unresolved chips still show.
//
// The numbers below are not chosen but measured, so that no seam shows where this takes over
// from the chips (asphalt.glsl). To measure them again after changing a colour, a share or a
// shape there: render the same stretch of road from straight above at 1.2 m (chips) and at 30 m
// (this) under cloud, in high sun and in low sun, and compare average colours. They should
// agree within a few per cent in each.
const float FAR_CHIPS_NEW = 0.80;      // share of the surface that is chip on a new road ...
const float FAR_CHIPS_OLD = 0.45;      // ... and on an old one, the rest being what the chips sit in
const float FAR_DUST = 0.75;           // share of the dust between the chips that shows in the average
const float FAR_SUN_NEW = 0.80;        // share of the sunlight a new road's chips do not shade from one another ...
const float FAR_SUN_OLD = 0.97;        // ... and an old road's
const float FAR_SKY_NEW = 0.72;        // the same for skylight
const float FAR_SKY_OLD = 0.90;
const float FAR_POLISHED = 0.25;       // share of an old road's surface that is polished chip, and glints
const float PAINT_FROM_AFAR = 0.88;    // paint lies duller between the chips than on them: together it averages this much of its colour

// Chips a pixel or less across show as grain. How strong it is was measured on photographs (the
// contrast figures of tools/compare_road.py).
const float GRAIN_AT_CHIP = 0.195;     // how strongly the grain is laid on where a pixel is the size of a chip;
                                       // it halves each time a pixel covers twice as many
const float GRAIN_GONE = 40.0;         // pixels this many chips across show none

// view  unit vector towards the camera, in the road's frame
vec3 asphaltFromAfar(vec2 road, RoadState state, RoadCover cover, vec3 view, RoadLight light, float footprint)
{
    vec3 broken = mix(mix(BASALT, GREYSTONE, SHARE_GREY), PALESTONE, SHARE_PALE) * mix(BITUMEN_FILM, 1.0, cover.aged);
    vec3 polished = mix(mix(BASALT_POLISHED, GREYSTONE_POLISHED, SHARE_GREY), PALESTONE_POLISHED, SHARE_PALE);
    vec3 rock = mix(broken, polished, cover.aged);
    vec3 between = mix(mix(BITUMEN, MASTIC, cover.aged), DUST, cover.dust * FAR_DUST);
    vec3 albedo = mix(between, rock, mix(FAR_CHIPS_NEW, FAR_CHIPS_OLD, cover.aged)) * cover.mottle;

    // Grain about two pixels across. It is taken at whole doublings of size and blended from one
    // to the next, so that it stays where it is on the road as the camera moves.
    float chips = max(footprint / CHIP_SIZE, 1.0);
    float octave = log2(max(2.0 * footprint / CHIP_SIZE, 1.0));
    float coarser = fract(octave);
    float grainSize = CHIP_SIZE * exp2(floor(octave));
    float grain = mix(smoothNoise(road / grainSize), smoothNoise(road / (grainSize * 2.0) + 31.7), coarser)
                + 0.6 * mix(smoothNoise(road / grainSize * 2.3 + 11.1), smoothNoise(road / grainSize * 1.15 + 5.3), coarser);
    albedo *= 1.0 + grain * GRAIN_AT_CHIP / chips * (1.0 - smoothstep(GRAIN_GONE * 0.5, GRAIN_GONE, chips));

    albedo = mix(albedo, paintAlbedo() * PAINT_FROM_AFAR, cover.paint);
    albedo = mix(albedo, TAR, state.tar) * LIGHT_CORRECTION;

    float sunShare = mix(FAR_SUN_NEW, FAR_SUN_OLD, state.wear);
    float skyShare = mix(FAR_SKY_NEW, FAR_SKY_OLD, state.wear);
    vec3 colour = albedo * (light.sun * max(frame.sun.y, 0.0) * sunShare + light.sky * skyShare);

    // The sheen: a broad one from every rough surface, a tight one from polished tops and from tar.
    const vec3 level = vec3(0.0, 1.0, 0.0);
    float glinting = mix(FAR_POLISHED * cover.aged, 1.0, state.tar);
    return colour + mix(mirroredLight(level, view, SHINE_MASTIC, light, 1.0, skyShare),
                        mirroredLight(level, view, SHINE_POLISHED, light, 1.0, skyShare), glinting);
}

#endif
