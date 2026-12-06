#ifndef SMARTCLOUDS_CLOUD_RESOURCES_GLSL
#define SMARTCLOUDS_CLOUD_RESOURCES_GLSL

// Set 1: the textures every cloud shader reads. Include this before the other cloud includes.
// The binding order must match Rendering/Resources/CloudResources.cs.
layout(set = 1, binding = 0) uniform sampler3D shapeNoise;   // see noise_shape.comp
layout(set = 1, binding = 1) uniform sampler3D detailNoise;  // see noise_detail.comp
layout(set = 1, binding = 2) uniform sampler2D planarNoise;  // see noise_planar.comp
layout(set = 1, binding = 3) uniform sampler2D weatherMap;   // see weather.comp
layout(set = 1, binding = 4) uniform sampler2D skyView;      // see skyview.frag

#endif
