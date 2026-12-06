#ifndef SMARTCLOUDS_CLOUD_PROFILE_GLSL
#define SMARTCLOUDS_CLOUD_PROFILE_GLSL

#include "frame.glsl"

// The vertical extent of the main cloud layer: which altitudes a column of sky can hold cloud at,
// given what the weather map says about it. Shared by the density function and by
// cloud_boxes.comp, which has to bound the same clouds with boxes.

// Columns with less coverage than this hold no cloud at all.
const float CLOUD_MIN_COVERAGE = 0.01;

// Fraction of the layer's height that the thinnest (type 0) clouds occupy.
const float SHEET_THICKNESS = 0.11;

// 0 at the bottom of the cloud layer, 1 at the top.
float cloudHeightFraction(float altitude)
{
    return (altitude - frame.cloudLayer.x) / (frame.cloudLayer.y - frame.cloudLayer.x);
}

// How far up the layer a cloud type reaches, as a height fraction (0 = thin flat sheet, 1 = tall cumulus).
float cloudTopFraction(float type)
{
    return mix(SHEET_THICKNESS, 1.0, type * type);
}

// Vertical profile for a cloud type: 0 outside [0, cloudTopFraction(type)], up to 1 inside.
// Thin sheet types are lens-shaped (rounded above and below, so their lumps look round from
// underneath); tall types have a flat base and reach further up.
float cloudHeightProfile(float heightFraction, float type)
{
    float top = cloudTopFraction(type);
    float baseRise = mix(0.45, 0.10, type) * top;
    return smoothstep(0.0, baseRise, heightFraction) * (1.0 - smoothstep(top * 0.45, top, heightFraction));
}

#endif
