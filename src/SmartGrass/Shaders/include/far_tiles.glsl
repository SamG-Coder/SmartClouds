#ifndef SMARTGRASS_FAR_TILES_GLSL
#define SMARTGRASS_FAR_TILES_GLSL

#include "frame.glsl"

// The far ground, as the lawn's own passes drew it (Rendering/FarTiles.cs): past a distance the
// ground is cut into square tiles, larger the further off, and each is drawn - every blade on it, lit
// and shaded as near - from where the camera stood, into a picture of its own. A picture is kept
// until the camera has moved so far that it no longer sees the tile from nearly the same way.
// Meanwhile it is shown warped to where the camera is now: a spot of ground is looked up in its
// tile's picture where that picture's camera saw it, so the picture stays on the ground it shows.

// Mirrors FarTiles.Sizes and FarTiles.TableSide.
const int FAR_SIZES = 8;
const int FAR_TABLE = 64;

// Mirrors FarTiles.Picture.
struct FarPicture
{
    mat4 viewProjection;  // world -> the picture's clip space
    vec4 place;           // xy = its first texel's middle in the atlas (uv), zw = from there to its last texel's middle
    ivec4 tile;           // x = its size, yz = the tile in whole tiles of that size
};

layout(set = 1, binding = 7, std430) readonly buffer FarTileList
{
    // For each size, a table of FAR_TABLE x FAR_TABLE cells, a tile at cell (x, z) mod FAR_TABLE:
    // 1 + the number of its picture in farPictures, or 0 if there is none.
    int farTable[FAR_SIZES * FAR_TABLE * FAR_TABLE];
    FarPicture farPictures[];
};

layout(set = 1, binding = 8) uniform sampler2D farAtlas;

// The far ground where a view ray meets it, as the far tiles' pictures show it, or false if none holds it.
// 'seen': where the ray is half-way down through the plants standing there - the point the picture is
// looked up at (projected into it, as its camera saw it), so that when the camera has moved or turned
// since, the plants stay on the ground they stand on, as nearly as can be.
bool farGroundAt(vec3 seen, out vec3 colour)
{
    colour = vec3(0.0);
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

        vec4 clip = picture.viewProjection * vec4(seen, 1.0);
        if (clip.w <= 0.0)
        {
            continue;
        }

        vec2 uv = clamp(clip.xy / clip.w * 0.5 + 0.5, 0.0, 1.0);
        // Exactly the light the lawn's own shaders worked out for it, as they drew the picture.
        colour = textureLod(farAtlas, picture.place.xy + uv * picture.place.zw, 0.0).rgb;
        return true;
    }

    return false;
}

#endif
