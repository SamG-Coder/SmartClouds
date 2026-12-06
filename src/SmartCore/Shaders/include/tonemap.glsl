#ifndef SMARTCORE_TONEMAP_GLSL
#define SMARTCORE_TONEMAP_GLSL

// The camera: scene radiance -> display colour. The result stays linear; the sRGB swapchain
// format encodes it.

// ACES filmic curve (Narkowicz fit): rolls bright cloud and sunlit straw off to white instead of
// clipping them.
vec3 acesFilmic(vec3 x)
{
    return clamp((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0);
}

// White balance. Direct sunlight reaches the ground slightly yellow, because the air scatters
// some of its blue away (into the sky). A camera set to daylight treats that colour as white, so
// sunlit cloud and straw come out white and whatever is lit by the sky instead comes out bluish.
// This is the colour of sunlight under a high sun; the gains keep the brightness of white unchanged.
const vec3 DAYLIGHT = vec3(0.96, 0.90, 0.84);
const vec3 WHITE_BALANCE = dot(DAYLIGHT, vec3(0.2126, 0.7152, 0.0722)) / DAYLIGHT;

vec3 tonemap(vec3 radiance, float exposure)
{
    return acesFilmic(radiance * WHITE_BALANCE * exposure);
}

// Metering. The exposure is set for a lawn in full sun. When a cloud takes the sun away the
// light falls to a third or less, and a camera - like an eye - opens up to make up for part of
// it. 'light' is the radiance of a white card lying where the camera stands, and 'follow' how
// far the exposure follows it: 0 = not at all, 1 = until the card looks the same as in full sun.
const float FULL_SUN = 5.8;     // the card under a high sun in a clear sky
const float MAX_OPENING = 4.0;  // most the exposure is ever raised

float meteredExposure(float exposure, vec3 light, float follow)
{
    float card = max(dot(light, vec3(0.2126, 0.7152, 0.0722)), 1e-3);
    return exposure * min(pow(max(FULL_SUN / card, 1.0), follow), MAX_OPENING);
}

// Veiling glare. A lens scatters a little of all the light it gathers evenly over the whole
// picture. It is why the gaps between sunlit straw are never black in a photograph: they are
// lifted by a faint veil the colour of the scene as a whole. 'veil' is that colour, already
// scaled by how strong the glare is (see Rendering/PresentPass.cs).
vec3 addGlare(vec3 displayColour, vec3 veil)
{
    return displayColour + veil * (1.0 - displayColour);
}

#endif
