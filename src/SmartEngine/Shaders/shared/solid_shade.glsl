#ifndef SHARED_SOLID_SHADE_GLSL
#define SHARED_SOLID_SHADE_GLSL

// The shade of solid things (SmartEngine, Graphics/Vulkan/SolidShadows.cs): whether the sun
// reaches a point past the walls, slabs and whatever else is solid. Shared by every module that
// is lit by the sun. The including shader declares the map and has the numbers that go with it:
//
//     layout(set = ..., binding = ...) uniform sampler2DShadow solidShadeMap;
//
// and passes them here.

const float SHADE_LIFT = 1.2;      // a point is lifted off its surface by this many texels of the map before it is looked up,
                                   // and by more the more the surface slants from the sun: a surface must not shade itself
const float SHADE_FADE = 0.85;     // shade starts to fade out this share of the way to where the map ends
const float SHADE_SPREAD = 0.25;   // how much further apart the lookups are for each unit the surface slants from the sun

// Share of the sun's light that solid things let through to a point: 1 in the open, 0 in their shade.
// map       depth of everything solid as the sun sees it
// toMap     world -> the map's clip space
// settings  x = 1 / the map's size in texels, y = metres a texel covers, z = how far from 'middle' the map reaches (m),
//           w = 0 if nothing casts any shade at all
// middle    middle of the ground the map covers (x, z)
// position  the point (world, m), normal its surface's
// facing    how squarely the surface faces the sun: the cosine of the angle between its normal and the sun
float sunPastSolids(sampler2DShadow map, mat4 toMap, vec4 settings, vec2 middle, vec3 position, vec3 normal, float facing)
{
    if (settings.w <= 0.0 || facing <= 0.0)
    {
        return 1.0;
    }

    float slant = sqrt(max(1.0 - facing * facing, 0.0)) / max(facing, 0.15);
    vec4 clip = toMap * vec4(position + normal * (settings.y * SHADE_LIFT * (1.0 + slant)), 1.0);
    vec3 at = vec3(clip.xy * 0.5 + 0.5, min(clip.z, 1.0));

    // Nine filtered lookups a texel apart: an edge about three texels soft, which hides the map's grid.
    // Where the sun only grazes the surface a texel of the map is drawn out long across it, and the
    // steps of the grid with it: there the lookups are spread further apart, by as much.
    float spread = settings.x * (1.0 + SHADE_SPREAD * min(slant, 4.0));
    float lit = 0.0;
    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            lit += texture(map, at + vec3(vec2(x, y) * spread, 0.0));
        }
    }

    float fade = smoothstep(SHADE_FADE * settings.z, settings.z, distance(position.xz, middle));
    return mix(lit / 9.0, 1.0, fade);
}

#endif
