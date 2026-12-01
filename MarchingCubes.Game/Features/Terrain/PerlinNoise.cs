namespace MarchingCubes.Features.Terrain;

/// <summary>Seeded 3D Perlin noise with a small fractal sum.</summary>
public static class PerlinNoise
{
    static readonly int[] Perm = BuildPerm(1337);

    public static float Fbm(float x, float y, float z, int octaves)
    {
        float sum = 0f;
        float amp = 0.5f;
        float freq = 1f;
        float norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * Sample(x * freq, y * freq, z * freq);
            norm += amp;
            amp *= 0.5f;
            freq *= 2.05f;
        }

        return sum / norm;
    }

    public static float Sample(float x, float y, float z)
    {
        int x0 = FastFloor(x);
        int y0 = FastFloor(y);
        int z0 = FastFloor(z);
        float xf = x - x0;
        float yf = y - y0;
        float zf = z - z0;
        float u = Fade(xf);
        float v = Fade(yf);
        float w = Fade(zf);

        int aa = Hash(x0, y0);
        int ab = Hash(x0, y0 + 1);
        int ba = Hash(x0 + 1, y0);
        int bb = Hash(x0 + 1, y0 + 1);

        float x1 = Lerp(Grad(Hash(aa, z0), xf, yf, zf), Grad(Hash(ba, z0), xf - 1f, yf, zf), u);
        float x2 = Lerp(Grad(Hash(ab, z0), xf, yf - 1f, zf), Grad(Hash(bb, z0), xf - 1f, yf - 1f, zf), u);
        float y1 = Lerp(x1, x2, v);

        float x3 = Lerp(Grad(Hash(aa, z0 + 1), xf, yf, zf - 1f), Grad(Hash(ba, z0 + 1), xf - 1f, yf, zf - 1f), u);
        float x4 = Lerp(Grad(Hash(ab, z0 + 1), xf, yf - 1f, zf - 1f), Grad(Hash(bb, z0 + 1), xf - 1f, yf - 1f, zf - 1f), u);
        float y2 = Lerp(x3, x4, v);
        return Lerp(y1, y2, w);
    }

    static int[] BuildPerm(int seed)
    {
        var source = new int[256];
        for (int i = 0; i < 256; i++)
            source[i] = i;

        uint state = (uint)seed;
        for (int i = 255; i > 0; i--)
        {
            state = state * 1664525u + 1013904223u;
            int j = (int)(state % (uint)(i + 1));
            (source[i], source[j]) = (source[j], source[i]);
        }

        var perm = new int[512];
        for (int i = 0; i < 512; i++)
            perm[i] = source[i & 255];
        return perm;
    }

    static int Hash(int x, int y) => Perm[(Perm[x & 255] + (y & 255)) & 255];

    static int FastFloor(float v) => v >= 0f ? (int)v : (int)v - 1;

    static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

    static float Lerp(float a, float b, float t) => a + (b - a) * t;

    static float Grad(int hash, float x, float y, float z)
    {
        int h = hash & 15;
        float u = h < 8 ? x : y;
        float v = h < 4 ? y : h is 12 or 14 ? x : z;
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }
}
