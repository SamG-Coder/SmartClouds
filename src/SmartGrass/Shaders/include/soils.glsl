#ifndef SMARTGRASS_SOILS_GLSL
#define SMARTGRASS_SOILS_GLSL

// The kinds of bare ground, where it shows between what grows or lies on it. A kind is a number
// (Soil in SmartWorld's GroundCover.cs, and Lawn/LawnLand.cs: the same order); what it looks like
// is here. A spot's ground is one kind, or two mixed (land.glsl).

struct Soil
{
    vec3 colour;   // its average colour (linear albedo): the soil's light and dark (ground.glsl) are scaled to it
    float crumbs;  // how lumpy and crumbly its surface is: 1 crumbly earth, 0 smooth
    float cracks;  // how cracked its crust is, 0 to 1
};

const int SOIL_LOAM = 0;        // dark crumbly earth: the lawn photographs
const int SOIL_CRUST = 1;       // pale sandy clay baked into a crust: measured against the dead grass beside it (ground photographs 02, 08)
const int SOIL_SANDY = 2;       // grey sandy soil, loose and fine (ground photograph 14: its colour, at the crust's brightness)
const int SOIL_SAND = 3;        // clean pale sand (ground photographs 13, 22: their colour, at a dry sand's brightness)
const int SOIL_STONE = 4;       // rock and scree (not matched to a photograph)
const int SOIL_SNOW = 5;        // snow (not matched to a photograph)

Soil soilKind(int kind)
{
    switch (kind)
    {
        case SOIL_CRUST: return Soil(vec3(0.235, 0.200, 0.150), 0.35, 0.0);
        case SOIL_SANDY: return Soil(vec3(0.150, 0.143, 0.132), 0.55, 0.0);
        case SOIL_SAND:  return Soil(vec3(0.360, 0.317, 0.259), 0.15, 0.0);
        case SOIL_STONE: return Soil(vec3(0.200, 0.190, 0.180), 0.80, 0.0);
        case SOIL_SNOW:  return Soil(vec3(0.800, 0.830, 0.870), 0.10, 0.0);
        default:         return Soil(vec3(0.140, 0.118, 0.1055), 1.0, 0.0);   // loam: halfway between SOIL and SOIL_PALE (materials.glsl)
    }
}

Soil mixSoil(Soil a, Soil b, float share)
{
    return Soil(mix(a.colour, b.colour, share), mix(a.crumbs, b.crumbs, share), mix(a.cracks, b.cracks, share));
}

// Loam, as level lawn has under it.
Soil loam()
{
    return soilKind(SOIL_LOAM);
}

#endif
