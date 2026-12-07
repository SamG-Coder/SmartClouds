#version 460
#extension GL_GOOGLE_include_directive : require

// Draws the blades of one kind of plant for the camera. There is no vertex buffer: every blade
// is worked out here from gl_InstanceIndex (which slot of which cell) and gl_VertexIndex (which
// corner of its ribbon). See include/layer.glsl and include/plants.glsl.

#include "include/blade_vertex.glsl"

layout(location = 0) out vec3 outPosition;
layout(location = 1) out vec3 outNormal;
layout(location = 2) out vec3 outSide;
layout(location = 3) out vec3 outRibbon;                // x = across (-1..1), y = along (0..1), z = coverage
layout(location = 4) flat out vec3 outBaseColour;
layout(location = 5) flat out vec3 outTipColour;
layout(location = 6) flat out vec4 outMaterial;         // x = tip start, y = gloss, z = glow, w = canopy height (m)
layout(location = 7) flat out vec4 outLawn;             // the lawn where it grows: vitality, cover, vigour, thatch
layout(location = 8) flat out vec4 outGround;           // xyz = the colour of the bare ground there (soils.glsl), w = the ground's height (m)

// A blade is never drawn narrower than this many pixels; see bladeVertex().
const float MIN_PIXELS = 1.2;

void main()
{
    BladeSlot slot = bladeSlot(gl_InstanceIndex);
    Blade blade = growBlade(slot);
    if (blade.present <= 0.0)
    {
        gl_Position = NOWHERE;
        return;
    }

    float pixel = distance(blade.root, frame.cameraPosition.xyz) * frame.timing.z;
    BladeVertex vertex = isStone(layer.kind) ? stoneVertex(blade, gl_VertexIndex) : bladeVertex(blade, gl_VertexIndex, MIN_PIXELS * pixel);

    gl_Position = frame.viewProjection * vec4(vertex.position, 1.0);
    outPosition = vertex.position;
    outNormal = vertex.normal;
    outSide = vertex.side;
    outRibbon = vec3(vertex.across, vertex.along, vertex.coverage);
    outBaseColour = blade.baseColour;
    outTipColour = blade.tipColour;
    outMaterial = vec4(blade.tipStart, blade.gloss, blade.glow, blade.canopy);
    Lawn lawn = sampleLawn(blade.root.xz, slot.cover);
    outLawn = vec4(lawn.vitality, lawn.cover, lawn.vigour, lawn.thatch);
    outGround = vec4(lawn.soil, blade.ground);
}
