#version 460

// One shape of the user interface: a box, a line or a letter, its four corners worked out from
// its entry in the frame's list (Ui/UiDrawList.cs). No vertex buffer: gl_InstanceIndex says which
// shape and gl_VertexIndex which corner.

// Mirrors Ui/UiDrawList.cs, UiQuad - keep them in sync, field for field (std430, 96 bytes).
struct UiQuad
{
    vec4 place;   // xy = middle of the shape (px), zw = half its size (px)
    vec4 atlas;   // for a letter: its picture in the font's atlas - left, top, right, bottom, 0 to 1;
                  // for a piece of a ring: its inner and outer radius (px), the angle of its middle and half the angle it spans (radians)
    vec4 colour;  // its colour (light) and how opaque it is
    vec4 border;  // the colour of its border
    vec4 shape;   // x = radius of its corners (px; for a piece of a ring, the gap it leaves beside it), y = width of its border (px),
                  // z = 1 for a letter, 2 for a piece of a ring, w = how far it is turned (radians)
    vec4 clip;    // what it may be drawn within: left, top, right, bottom (px)
};

layout(set = 0, binding = 0, std430) readonly buffer UiQuads
{
    UiQuad quads[];
};

layout(push_constant) uniform UiScreen
{
    vec2 size;   // of what is drawn on (px)
} screen;

layout(location = 0) out vec2 outWithin;      // the point, measured from the middle of the shape (px), before it was turned
layout(location = 1) out vec2 outAtlas;       // ... and in the font's atlas
layout(location = 2) flat out int outQuad;    // which shape

void main()
{
    UiQuad quad = quads[gl_InstanceIndex];
    vec2 corner = vec2(gl_VertexIndex & 1, gl_VertexIndex >> 1);

    // A pixel more all round, so that a soft edge has room.
    vec2 within = (corner * 2.0 - 1.0) * (quad.place.zw + 1.0);
    float turned = quad.shape.w;
    vec2 at = quad.place.xy + vec2(within.x * cos(turned) - within.y * sin(turned), within.x * sin(turned) + within.y * cos(turned));

    gl_Position = vec4(at / screen.size * 2.0 - 1.0, 0.0, 1.0);
    outWithin = within;
    outAtlas = mix(quad.atlas.xy, quad.atlas.zw, (within / max(quad.place.zw, 1e-3)) * 0.5 + 0.5);
    outQuad = gl_InstanceIndex;
}
