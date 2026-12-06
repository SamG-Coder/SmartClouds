#ifndef SMARTCLOUDS_TONEMAP_GLSL
#define SMARTCLOUDS_TONEMAP_GLSL

// Scene radiance -> display colour. The result stays linear: the sRGB swapchain format encodes it.

// ACES filmic curve (Narkowicz fit): rolls bright clouds off to white instead of clipping them.
vec3 acesFilmic(vec3 x)
{
    return clamp((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0);
}

// White balance. Direct sunlight reaches the ground slightly yellow, because the air scatters
// some of its blue away (into the sky). A camera set to daylight treats that colour as white, so
// sunlit cloud comes out white and whatever is lit by the sky instead comes out blue-grey.
// This is the colour of sunlight under a high sun; the gains keep the brightness of white unchanged.
const vec3 DAYLIGHT = vec3(0.96, 0.90, 0.84);
const vec3 WHITE_BALANCE = dot(DAYLIGHT, vec3(0.2126, 0.7152, 0.0722)) / DAYLIGHT;

vec3 tonemap(vec3 radiance, float exposure)
{
    return acesFilmic(radiance * WHITE_BALANCE * exposure);
}

#endif
