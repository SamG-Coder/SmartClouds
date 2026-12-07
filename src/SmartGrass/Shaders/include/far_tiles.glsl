#ifndef SMARTGRASS_FAR_TILES_GLSL
#define SMARTGRASS_FAR_TILES_GLSL

#include "frame.glsl"

// The far ground, as the lawn's own passes drew it (Rendering/FarTiles.cs): past a distance the
// ground is cut into square tiles, larger the further off, and each is drawn - every blade on it, lit
// and shaded as near - from where the camera stood, into a picture of its own; and with each pixel,
// how far off the first thing it shows is: the picture in three dimensions. A picture is kept until
// the camera has moved so far that it no longer sees the tile from nearly the same way. Meanwhile a
// view ray from where the camera is now is followed into it - to where it meets the blades the
// picture holds, standing up from their ground - so they keep their height and stand in front of
// one another as they should, and stand up against the sky on a ridge. A new picture fades in over
// what was shown there before.

// Mirrors FarTiles.Sizes and FarTiles.TableSide.
const int FAR_SIZES = 8;
const int FAR_TABLE = 64;

// Mirrors FarTiles.GpuPicture.
struct FarPicture
{
    mat4 viewProjection;  // world -> the picture's clip space
    vec4 place;           // xy = its first texel's middle in the atlas (uv), zw = from there to its last texel's middle
    ivec4 tile;           // x = its size (-1 if the place is empty), yz = the tile in whole tiles of that size
    ivec4 from;           // what it fades in from, a quarter of its tile each (x first, then z): 1 + a picture's
                          // number, or 0 for the ground shaded without one
    vec4 fade;            // x = how far it has faded in, 0 to 1
    vec4 eye;             // xyz = where it was drawn from, w = its near distance along its view (m)
    vec4 forward;         // xyz = the way it looked, w = its far distance
};

layout(set = 1, binding = 7, std430) readonly buffer FarTileList
{
    // For each size, a table of FAR_TABLE x FAR_TABLE cells, a tile at cell (x, z) mod FAR_TABLE:
    // 1 + the number of its picture in farPictures, or 0 if there is none.
    int farTable[FAR_SIZES * FAR_TABLE * FAR_TABLE];
    FarPicture farPictures[];
};

layout(set = 1, binding = 8) uniform sampler2D farAtlas;

// How far off the first thing each pixel of the pictures shows is, as a share of its picture's near
// to far distance; 1 where it shows nothing.
layout(set = 1, binding = 9) uniform sampler2D farDepth;

// The colour a picture shows at a point of it: from the texels round it that show something, so that
// at an edge - a ridge against the sky - nothing of the sky behind comes in.
vec3 farColourAt(FarPicture picture, vec2 uv)
{
    vec2 size = vec2(textureSize(farAtlas, 0));
    vec2 texel = (picture.place.xy + uv * picture.place.zw) * size - 0.5;
    ivec2 corner = ivec2(floor(texel));
    vec2 part = texel - vec2(corner);
    vec3 sum = vec3(0.0);
    float weights = 0.0;
    for (int n = 0; n < 4; n++)
    {
        ivec2 at = corner + ivec2(n & 1, n >> 1);
        float weight = ((n & 1) == 1 ? part.x : 1.0 - part.x) * ((n >> 1) == 1 ? part.y : 1.0 - part.y);
        if (texelFetch(farDepth, at, 0).r < 0.9999 && weight > 0.0)
        {
            sum += texelFetch(farAtlas, at, 0).rgb * weight;
            weights += weight;
        }
    }

    return weights > 0.0 ? sum / weights : texelFetch(farAtlas, ivec2(texel + 0.5), 0).rgb;
}

// The colour a picture shows at a point (projected into it, as its camera saw it).
vec3 farPictureAt(FarPicture picture, vec3 seen)
{
    vec4 clip = picture.viewProjection * vec4(seen, 1.0);
    return farColourAt(picture, clamp(clip.xy / max(clip.w, 1e-6) * 0.5 + 0.5, 0.0, 1.0));
}

// How far along a picture's view (m) the first thing it shows at a point of it lies; -1 if nothing.
float farDepthAt(FarPicture picture, vec2 uv)
{
    vec2 texel = (picture.place.xy + uv * picture.place.zw) * vec2(textureSize(farDepth, 0));
    float share = texelFetch(farDepth, ivec2(texel), 0).r;
    return share >= 0.9999 ? -1.0 : mix(picture.eye.w, picture.forward.w, share);
}

// Where a view ray (from 'eye', 'direction' of length 1) meets what a picture holds, near 't' (m
// along it): true, with 't' and the point of the picture there; false if the picture holds nothing
// there. Seen from where the picture was drawn, the ray runs through one pixel of it, and meets what
// that pixel shows as far off as it is; seen from a little to one side, it crosses a few pixels, and
// a few steps find where.
// 'onGround': the ray meets the ground there, so it meets something; a point that would fall off the
// picture is kept to its edge.
bool farMeet(FarPicture picture, vec3 eye, vec3 direction, bool onGround, inout float t, out vec2 uv)
{
    uv = vec2(0.5);
    float facing = dot(direction, picture.forward.xyz);
    if (facing <= 0.05)
    {
        return false;
    }

    float behind = dot(eye - picture.eye.xyz, picture.forward.xyz);
    for (int step = 0; step < 4; step++)
    {
        vec4 clip = picture.viewProjection * vec4(eye + direction * t, 1.0);
        if (clip.w <= 0.0)
        {
            return false;
        }

        uv = clip.xy / clip.w * 0.5 + 0.5;
        if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0))))
        {
            if (!onGround)
            {
                return false;
            }

            uv = clamp(uv, 0.0, 1.0);
        }

        float depth = farDepthAt(picture, uv);
        if (depth < 0.0)
        {
            return false;
        }

        t = (depth - behind) / facing;
    }

    return true;
}

// A picture's tile: its corner and side (m).
vec3 farTileOf(FarPicture picture)
{
    float side = frame.farTiles.y * exp2(float(picture.tile.x));
    return vec3(vec2(picture.tile.yz) * side, side);
}

// The far ground where a view ray meets it - or the far plants it passes through, just over a ridge -
// as the far tiles' pictures show it: how much of its colour they give (1 all of it, 0 none; between,
// while a picture fades in over the ground shaded without one, and where the tiles end), and that
// colour; and 't' moved to where the ray meets the plants (m along the ray from 'eye').
// 't': where the ray meets the ground (onGround), or where it passes nearest over it.
float farGroundAt(vec3 eye, vec3 direction, bool onGround, inout float t, out vec3 colour)
{
    colour = vec3(0.0);
    vec3 seen = eye + direction * t;
    int sizes = min(int(frame.farTiles.z), FAR_SIZES);
    for (int size = 0; size < sizes; size++)
    {
        float side = frame.farTiles.y * exp2(float(size));
        ivec2 tile = ivec2(floor(seen.xz / side));
        int entry = farTable[(size * FAR_TABLE + (tile.y & (FAR_TABLE - 1))) * FAR_TABLE + (tile.x & (FAR_TABLE - 1))];
        if (entry <= 0)
        {
            continue;
        }

        FarPicture picture = farPictures[entry - 1];
        if (picture.tile.x != size || picture.tile.y != tile.x || picture.tile.z != tile.y)
        {
            continue;
        }

        // Exactly the light the lawn's own shaders worked out for it, as they drew the picture.
        float met = t;
        vec2 uv;
        if (!farMeet(picture, eye, direction, onGround, met, uv))
        {
            return 0.0;
        }

        t = met;
        seen = eye + direction * t;
        colour = farColourAt(picture, uv);
        float shown = 1.0;

        // Fading in over what was there: the picture before it of that quarter of the tile, if it holds
        // the point, or else the ground shaded without one.
        float fade = picture.fade.x;
        if (fade < 1.0)
        {
            vec2 inside = (seen.xz - vec2(tile) * side) / side;
            int from = picture.from[(inside.x >= 0.5 ? 1 : 0) + (inside.y >= 0.5 ? 2 : 0)];
            bool held = false;
            if (from > 0)
            {
                FarPicture before = farPictures[from - 1];
                vec3 square = farTileOf(before);
                if (before.tile.x >= 0 && all(greaterThanEqual(seen.xz, square.xy)) && all(lessThan(seen.xz, square.xy + square.z)))
                {
                    colour = mix(farPictureAt(before, seen), colour, fade);
                    held = true;
                }
            }

            shown = held ? 1.0 : fade;
        }

        // Towards where the tiles end, into the ground shaded without them.
        return shown * (1.0 - smoothstep(0.8 * frame.farTiles.w, frame.farTiles.w, t));
    }

    return 0.0;
}

#endif
