#ifndef SMARTCLOUDS_RANDOM_GLSL
#define SMARTCLOUDS_RANDOM_GLSL

// Random numbers for the path tracer. A sequence is a single uint of state; every pixel gets its
// own sequence each frame, so the noise is different everywhere and averages out over frames.

// PCG hash: scrambles one integer into another.
uint pcgHash(uint value)
{
    uint state = value * 747796405u + 2891336453u;
    uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
    return (word >> 22u) ^ word;
}

// Start of the sequence for one pixel in one frame.
uint randomSeed(ivec2 pixel, uint frameNumber)
{
    return pcgHash(uint(pixel.x) + pcgHash(uint(pixel.y) + pcgHash(frameNumber)));
}

// Next value of a sequence, uniform in [0, 1).
float randomFloat(inout uint state)
{
    state = pcgHash(state);
    return float(state >> 8) * (1.0 / 16777216.0);
}

#endif
