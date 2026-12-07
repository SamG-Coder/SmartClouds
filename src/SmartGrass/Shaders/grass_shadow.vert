#version 460
#extension GL_GOOGLE_include_directive : require

// Draws the same blades as grass.vert, as seen from the sun, into the shadow map (depth only).

#include "include/blade_vertex.glsl"

void main()
{
    Blade blade = growBlade(bladeSlot(gl_InstanceIndex));
    if (blade.present <= 0.0)
    {
        gl_Position = NOWHERE;
        return;
    }

    // Widened to a texel of the map, so that thin blades do not slip between its samples.
    BladeVertex vertex = isStone(layer.kind) ? stoneVertex(blade, gl_VertexIndex) : bladeVertex(blade, gl_VertexIndex, layer.minWidth);
    gl_Position = frame.sunViewProjection * vec4(vertex.position, 1.0);
}
