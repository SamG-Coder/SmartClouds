#version 460
#extension GL_GOOGLE_include_directive : require

// Draws the same blades as grass.vert, as seen from the sun, into the shadow map (depth only).

#include "include/blade_vertex.glsl"

// Close to, every blade casts a shadow at least as wide as a texel of the lawn's shadow map - about
// this wide (m) - and the many thin blades of a lawn shade one another and the ground under them
// through and through. Thinned out, the blades left stand for many, and each casts as much more
// shadow as makes the lawn as dark and as dappled as when it is drawn blade for blade: wider by the
// share of the blades it stands for, to this power (measured against far tiles drawn in full,
// SMARTCORE_FAR_REFERENCE; shadows overlap, so less than in proportion). Only thinning counts: a
// kind of plant fading out at the end of its range stands for nothing more.
const float NEAR_SHADOW_WIDTH = 0.006;
const float SHADOW_SPREAD_POWER = 0.7;

void main()
{
    BladeSlot slot = bladeSlot(gl_InstanceIndex);
    Blade blade = growBlade(slot);
    if (blade.present <= 0.0)
    {
        gl_Position = NOWHERE;
        return;
    }

    // Widened to a texel of the map, so that thin blades do not slip between its samples.
    // (How thinned out it is, from how much wider its blades are drawn: layer.glsl.)
    float thinned = pow(slot.widened, -1.0 / WIDEN_POWER);
    float minWidth = max(layer.minWidth, NEAR_SHADOW_WIDTH * pow(thinned, -SHADOW_SPREAD_POWER));

    BladeVertex vertex = isStone(layer.kind) ? stoneVertex(blade, gl_VertexIndex) : bladeVertex(blade, gl_VertexIndex, minWidth);
    gl_Position = frame.sunViewProjection * vec4(vertex.position, 1.0);
}
