namespace MarchingCubes.Features.Terrain;

/// <summary>Seeded 2D Perlin noise with a small fractal sum.</summary>
public static class PerlinNoise
{
    static readonly int[] Perm = BuildPerm(1337);

    public static float Fbm(float x, float z, int octaves)
    {
        float sum = 0f;
        float amp = 0.5f;
        float freq = 1f;
        float norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * Sample(x * freq, z * freq);
            norm += amp;
            amp *= 0.5f;
            freq *= 2.05f;
        }

        return sum / norm;
    }

    public static float Sample(float x, float z)
    {
        int x0 = FastFloor(x);
        int z0 = FastFloor(z);
        float xf = x - x0;
        float zf = z - z0;
        float u = Fade(xf);
        float w = Fade(zf);

        int n00 = Hash(x0, z0);
        int n10 = Hash(x0 + 1, z0);
        int n01 = Hash(x0, z0 + 1);
        int n11 = Hash(x0 + 1, z0 + 1);

        float nx0 = Lerp(Grad(n00, xf, zf), Grad(n10, xf - 1f, zf), u);
        float nx1 = Lerp(Grad(n01, xf, zf - 1f), Grad(n11, xf - 1f, zf - 1f), u);
        return Lerp(nx0, nx1, w);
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

        float y00 = Lerp(Grad(Hash(x0, y0, z0), xf, yf, zf), Grad(Hash(x0 + 1, y0, z0), xf - 1f, yf, zf), u);
        float y10 = Lerp(Grad(Hash(x0, y0 + 1, z0), xf, yf - 1f, zf), Grad(Hash(x0 + 1, y0 + 1, z0), xf - 1f, yf - 1f, zf), u);
        float y01 = Lerp(Grad(Hash(x0, y0, z0 + 1), xf, yf, zf - 1f), Grad(Hash(x0 + 1, y0, z0 + 1), xf - 1f, yf, zf - 1f), u);
        float y11 = Lerp(Grad(Hash(x0, y0 + 1, z0 + 1), xf, yf - 1f, zf - 1f), Grad(Hash(x0 + 1, y0 + 1, z0 + 1), xf - 1f, yf - 1f, zf - 1f), u);
        return Lerp(Lerp(y00, y10, v), Lerp(y01, y11, v), w);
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

    static int Hash(int x, int z) => Perm[(Perm[x & 255] + (z & 255)) & 255];

    static int Hash(int x, int y, int z) =>
        Perm[(Perm[(Perm[x & 255] + (y & 255)) & 255] + (z & 255)) & 255];

    static int FastFloor(float v) => v >= 0f ? (int)v : (int)v - 1;

    static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

    static float Lerp(float a, float b, float t) => a + (b - a) * t;

    static float Grad(int hash, float x, float z)
    {
        int h = hash & 3;
        float u = (h & 1) == 0 ? x : -x;
        float v = (h & 2) == 0 ? z : -z;
        return u + v;
    }

    static float Grad(int hash, float x, float y, float z)
    {
        int h = hash & 15;
        float u = h < 8 ? x : y;
        float v = h < 4 ? y : h == 12 || h == 14 ? x : z;
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }
}
