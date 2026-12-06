#ifndef SMARTROADS_NOISE_GENERATION_GLSL
#define SMARTROADS_NOISE_GENERATION_GLSL

// Tiling 2D noise functions used only by road_noise.comp (never per pixel at run time).
// Every function takes a 'frequency': the number of cells per texture repeat. Lattice coordinates
// are wrapped at that frequency, which is what makes the result tile seamlessly.

// Integer hash: lattice point -> pseudo-random vector in [-1, 1].
vec2 hash22(vec2 p)
{
    const uvec2 K = uvec2(1597334673u, 3812015801u);
    uvec2 q = uvec2(ivec2(p)) * K;
    q = (q.x ^ q.y) * K;
    return -1.0 + 2.0 * vec2(q) * (1.0 / float(0xffffffffu));
}

// Perlin (gradient) noise, roughly in [-1, 1].
float gradientNoise(vec2 x, float frequency)
{
    vec2 cell = floor(x);
    vec2 w = fract(x);
    vec2 u = w * w * w * (w * (w * 6.0 - 15.0) + 10.0); // quintic fade

    float n00 = dot(hash22(mod(cell + vec2(0.0, 0.0), frequency)), w - vec2(0.0, 0.0));
    float n10 = dot(hash22(mod(cell + vec2(1.0, 0.0), frequency)), w - vec2(1.0, 0.0));
    float n01 = dot(hash22(mod(cell + vec2(0.0, 1.0), frequency)), w - vec2(0.0, 1.0));
    float n11 = dot(hash22(mod(cell + vec2(1.0, 1.0), frequency)), w - vec2(1.0, 1.0));

    return mix(mix(n00, n10, u.x), mix(n01, n11, u.x), u.y) * 1.6;
}

// Several octaves of Perlin noise remapped so that 0.5 is the mean, in [0, 1].
float perlinFbm(vec2 uv, float frequency, int octaves)
{
    float amplitude = 1.0;
    float total = 0.0;
    float sum = 0.0;
    for (int i = 0; i < octaves; i++)
    {
        sum += amplitude * gradientNoise(uv * frequency + float(i) * 17.3, frequency);
        total += amplitude;
        frequency *= 2.0;
        amplitude *= 0.55;
    }

    return clamp(0.5 + 0.5 * sum / total * 1.8, 0.0, 1.0);
}

// Inverted Worley (cellular) noise: 1 at a cell's feature point, falling towards 0 between cells.
float worleyNoise(vec2 x, float frequency)
{
    vec2 cell = floor(x);
    vec2 w = fract(x);

    float nearest = 1e4;
    for (int dy = -1; dy <= 1; dy++)
    for (int dx = -1; dx <= 1; dx++)
    {
        vec2 neighbour = vec2(dx, dy);
        vec2 featurePoint = hash22(mod(cell + neighbour, frequency)) * 0.5 + 0.5 + neighbour;
        vec2 d = w - featurePoint;
        nearest = min(nearest, dot(d, d));
    }

    return clamp(1.0 - sqrt(nearest), 0.0, 1.0);
}

#endif
