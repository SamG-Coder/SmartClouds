#ifndef SHARED_MIRRORED_LIGHT_GLSL
#define SHARED_MIRRORED_LIGHT_GLSL

// What a hard surface mirrors towards the camera, on top of the light it scatters: the sun as a
// highlight, and the sky. Shared by every module that draws stone, concrete or brick, so that
// the same material shines alike wherever it lies - a path laid by hand next to the street's.

const float REFLECTANCE = 0.04;         // share of light mirrored at head-on incidence: much the same for rock, bitumen, concrete and fired clay
const float SKY_MIRRORED_ROUGH = 0.75;  // a rough surface mirrors the sky too, in all directions at once: this much of what a smooth one does
const float SHINE_ROUGH = 8.0;          // a highlight this broad or broader counts as rough ...
const float SHINE_SMOOTH = 200.0;       // ... and one this tight as smooth
const float GRAZING_LIMIT = 0.25;       // highlights do not grow without bound as the view flattens: this stands in for the roughness that hides them

// normal, view, towardsSun  unit vectors, all in one frame: the surface's normal, towards the camera, towards the sun
// shine                     how tight a highlight the surface makes (Blinn-Phong exponent)
// sunLight                  the sun's beam, as much of it as reaches the point
// skyLight                  the light from everywhere else, as much of it as the point sees
vec3 mirroredBy(vec3 normal, vec3 view, vec3 towardsSun, float shine, vec3 sunLight, vec3 skyLight)
{
    // The tiny offset keeps the halfway vector defined when the camera looks straight down the sun's ray.
    vec3 halfway = normalize(towardsSun + view + vec3(0.0, 1e-4, 0.0));
    float towardsCamera = max(dot(normal, view), 0.0);
    float highlight = (shine + 2.0) / 8.0 * pow(max(dot(normal, halfway), 0.0), shine);
    float mirrored = REFLECTANCE + (1.0 - REFLECTANCE) * pow(1.0 - towardsCamera, 5.0);
    float smoothness = smoothstep(SHINE_ROUGH, SHINE_SMOOTH, shine);
    return sunLight * REFLECTANCE * highlight / max(towardsCamera, GRAZING_LIMIT)
         + skyLight * mirrored * mix(SKY_MIRRORED_ROUGH, 1.0, smoothness);
}

#endif
