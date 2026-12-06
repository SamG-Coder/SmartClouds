#version 460

// One triangle that covers the whole screen, generated from gl_VertexIndex (no vertex buffer).
// outUv is (0,0) at the top-left and (1,1) at the bottom-right of the screen.

layout(location = 0) out vec2 outUv;

void main()
{
    outUv = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2);
    gl_Position = vec4(outUv * 2.0 - 1.0, 0.0, 1.0);
}
