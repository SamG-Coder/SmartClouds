#version 460

// The inside of one shape of the user interface (see ui.vert): a box with rounded corners and
// perhaps a border, or a letter out of the font's atlas of distance fields. Edges are a pixel
// soft, whatever the size of the shape.

struct UiQuad
{
    vec4 place;
    vec4 atlas;
    vec4 colour;
    vec4 border;
    vec4 shape;
    vec4 clip;
};

layout(set = 0, binding = 0, std430) readonly buffer UiQuads
{
    UiQuad quads[];
};

// The font: 0.5 on the outline of a glyph, more inside, less outside.
layout(set = 0, binding = 1) uniform sampler2D fontAtlas;

layout(location = 0) in vec2 inWithin;
layout(location = 1) in vec2 inAtlas;
layout(location = 2) flat in int inQuad;

layout(location = 0) out vec4 outColour;

void main()
{
    UiQuad quad = quads[inQuad];

    // Nothing outside what the shape may be drawn within.
    vec2 pixel = gl_FragCoord.xy;
    vec2 inside = min(pixel - quad.clip.xy, quad.clip.zw - pixel);
    float clipped = clamp(min(inside.x, inside.y) + 0.5, 0.0, 1.0);

    vec4 colour = quad.colour;
    float cover;
    if (quad.shape.z > 0.5)
    {
        // A letter: as much of the pixel as lies inside the outline.
        float field = textureLod(fontAtlas, inAtlas, 0.0).r;
        float soft = max(0.7 * fwidth(field), 1e-4);
        cover = smoothstep(0.5 - soft, 0.5 + soft, field);
    }
    else
    {
        // A box: how far outside its rounded outline the pixel is.
        float radius = quad.shape.x;
        vec2 beyond = abs(inWithin) - (quad.place.zw - radius);
        float outside = length(max(beyond, 0.0)) + min(max(beyond.x, beyond.y), 0.0) - radius;
        cover = clamp(0.5 - outside, 0.0, 1.0);

        // Its border, on the inside of the outline.
        float width = quad.shape.y;
        if (width > 0.0)
        {
            colour = mix(colour, quad.border, clamp(outside + width + 0.5, 0.0, 1.0));
        }
    }

    outColour = vec4(colour.rgb, colour.a * cover * clipped);
}
