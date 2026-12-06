#ifndef SMARTCLOUDS_NOISE_GENERATION_GLSL
#define SMARTCLOUDS_NOISE_GENERATION_GLSL

// Tiling noise functions used only by the noise_*.comp generators (never per pixel at run time).
// Every function takes a 'frequency': the number of cells per texture repeat. Lattice coordinates
// are wrapped at that frequency, which is what makes the result tile seamlessly.

// Integer hash: lattice point -> pseudo-random vector in [-1, 1].
vec3 hash33(vec3 p)
{
    const uvec3 K = uvec3(1597334673u, 3812015801u, 2798796415u);
    uvec3 q = uvec3(ivec3(p)) * K;
    q = (q.x ^ q.y ^ q.z) * K;
    return -1.0 + 2.0 * vec3(q) * (1.0 / float(0xffffffffu));
}

// Perlin (gradient) noise, roughly in [-1, 1].
float gradientNoise(vec3 x, float frequency)
{
    vec3 cell = floor(x);
    vec3 w = fract(x);
    vec3 u = w * w * w * (w * (w * 6.0 - 15.0) + 10.0); // quintic fade

    float n000 = dot(hash33(mod(cell + vec3(0.0, 0.0, 0.0), frequency)), w - vec3(0.0, 0.0, 0.0));
    float n100 = dot(hash33(mod(cell + vec3(1.0, 0.0, 0.0), frequency)), w - vec3(1.0, 0.0, 0.0));
    float n010 = dot(hash33(mod(cell + vec3(0.0, 1.0, 0.0), frequency)), w - vec3(0.0, 1.0, 0.0));
    float n110 = dot(hash33(mod(cell + vec3(1.0, 1.0, 0.0), frequency)), w - vec3(1.0, 1.0, 0.0));
    float n001 = dot(hash33(mod(cell + vec3(0.0, 0.0, 1.0), frequency)), w - vec3(0.0, 0.0, 1.0));
    float n101 = dot(hash33(mod(cell + vec3(1.0, 0.0, 1.0), frequency)), w - vec3(1.0, 0.0, 1.0));
    float n011 = dot(hash33(mod(cell + vec3(0.0, 1.0, 1.0), frequency)), w - vec3(0.0, 1.0, 1.0));
    float n111 = dot(hash33(mod(cell + vec3(1.0, 1.0, 1.0), frequency)), w - vec3(1.0, 1.0, 1.0));

    return mix(mix(mix(n000, n100, u.x), mix(n010, n110, u.x), u.y),
               mix(mix(n001, n101, u.x), mix(n011, n111, u.x), u.y), u.z);
}

// Inverted Worley (cellular) noise: 1 at a cell's feature point, falling towards 0 between cells.
// Looks like packed round blobs, which is what gives clouds their cauliflower lumps.
float worleyNoise(vec3 x, float frequency)
{
    vec3 cell = floor(x);
    vec3 w = fract(x);

    float nearest = 1e4;
    for (int dz = -1; dz <= 1; dz++)
    for (int dy = -1; dy <= 1; dy++)
    for (int dx = -1; dx <= 1; dx++)
    {
        vec3 neighbour = vec3(dx, dy, dz);
        vec3 featurePoint = hash33(mod(cell + neighbour, frequency)) * 0.5 + 0.5 + neighbour;
        vec3 d = w - featurePoint;
        nearest = min(nearest, dot(d, d));
    }

    return 1.0 - nearest;
}

// Several octaves of Perlin noise, roughly in [-1, 1].
float perlinFbm(vec3 p, float frequency, int octaves)
{
    const float gain = 0.5547; // 2^-0.85
    float amplitude = 1.0;
    float sum = 0.0;
    for (int i = 0; i < octaves; i++)
    {
        sum += amplitude * gradientNoise(p * frequency, frequency);
        frequency *= 2.0;
        amplitude *= gain;
    }
    return sum;
}

// Three octaves of Worley noise in [0, 1].
float worleyFbm(vec3 p, float frequency)
{
    return clamp(worleyNoise(p * frequency, frequency) * 0.625
               + worleyNoise(p * frequency * 2.0, frequency * 2.0) * 0.25
               + worleyNoise(p * frequency * 4.0, frequency * 4.0) * 0.125, 0.0, 1.0);
}

#endif
