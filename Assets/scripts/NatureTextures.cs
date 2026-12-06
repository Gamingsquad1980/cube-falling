using UnityEngine;
using UnityEngine.Rendering;

// Generates the textures and materials used by trees, rocks and plants at startup:
// tileable bark and rock textures with matching normal maps (surface bumps),
// and a leaf atlas with broad leaves, pine needles and hanging moss (alpha cut-out).
public static class NatureTextures
{
    // Atlas quadrants for leaf cards
    public const int LeafGreen = 0, LeafSwamp = 1, LeafNeedles = 2, LeafMoss = 3;

    // ---------------------------------------------------------------- Tileable noise

    private static float Hash(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393) ^ (uint)(y * 668265263) ^ (uint)(z * 2147483647) ^ (uint)(seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    private static int Wrap(int v, int period)
    {
        int r = v % period;
        return r < 0 ? r + period : r;
    }

    private static float Fade(float t) => t * t * (3f - 2f * t);

    // Value noise that repeats every (px, py) units, so textures tile seamlessly
    private static float TileNoise(float x, float y, int px, int py, int seed)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = Fade(x - x0), fy = Fade(y - y0);
        int xa = Wrap(x0, px), xb = Wrap(x0 + 1, px), ya = Wrap(y0, py), yb = Wrap(y0 + 1, py);
        float a = Hash(xa, ya, 0, seed), b = Hash(xb, ya, 0, seed);
        float c = Hash(xa, yb, 0, seed), d = Hash(xb, yb, 0, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    // Fractal noise over u, v in [0, 1), tileable
    private static float TileFbm(float u, float v, int px, int py, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * TileNoise(u * px, v * py, px, py, seed + o * 31);
            norm += amp;
            amp *= 0.5f;
            px *= 2;
            py *= 2;
        }
        return sum / norm;
    }

    // 3D value noise, used to sculpt rocks
    public static float Noise3(Vector3 p, int seed)
    {
        int x0 = Mathf.FloorToInt(p.x), y0 = Mathf.FloorToInt(p.y), z0 = Mathf.FloorToInt(p.z);
        float fx = Fade(p.x - x0), fy = Fade(p.y - y0), fz = Fade(p.z - z0);
        float Lerp2(int z)
        {
            float a = Hash(x0, y0, z, seed), b = Hash(x0 + 1, y0, z, seed);
            float c = Hash(x0, y0 + 1, z, seed), d = Hash(x0 + 1, y0 + 1, z, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }
        return Mathf.Lerp(Lerp2(z0), Lerp2(z0 + 1), fz);
    }

    public static float Fbm3(Vector3 p, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * Noise3(p, seed + o * 17);
            norm += amp;
            amp *= 0.5f;
            p *= 2.03f;
        }
        return sum / norm;
    }

    // ---------------------------------------------------------------- Texture helpers

    private static Texture2D NewTexture(int w, int h, bool linear, string name, TextureWrapMode wrap = TextureWrapMode.Repeat)
    {
        return new Texture2D(w, h, TextureFormat.RGBA32, true, linear)
        {
            name = name,
            wrapMode = wrap,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4
        };
    }

    // Builds a tangent-space normal map from a tileable height field
    private static Texture2D NormalFromHeight(float[] height, int w, int h, float strength, string name)
    {
        Color32[] pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = height[y * w + Wrap(x + 1, w)] - height[y * w + Wrap(x - 1, w)];
                float dy = height[Wrap(y + 1, h) * w + x] - height[Wrap(y - 1, h) * w + x];
                Vector3 n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                pixels[y * w + x] = new Color32(
                    (byte)((n.x * 0.5f + 0.5f) * 255f),
                    (byte)((n.y * 0.5f + 0.5f) * 255f),
                    (byte)((n.z * 0.5f + 0.5f) * 255f),
                    255);
            }
        }
        Texture2D tex = NewTexture(w, h, true, name);
        tex.SetPixels32(pixels);
        tex.Apply(true);
        return tex;
    }

    // ---------------------------------------------------------------- Bark

    public static void Bark(int seed, Color dark, Color light, Color moss, out Texture2D albedo, out Texture2D normal)
    {
        const int w = 256, h = 512;
        float[] height = new float[w * h];
        Color32[] pixels = new Color32[w * h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h;
                // Long vertical fibres, broad bark plates and deep furrows between them
                float fibres = TileFbm(u, v, 32, 4, 4, seed);
                float plates = TileFbm(u, v, 6, 3, 5, seed + 7);
                float furrowNoise = TileFbm(u, v, 9, 2, 3, seed + 13);
                float furrow = Mathf.Pow(1f - Mathf.Abs(furrowNoise * 2f - 1f), 7f);
                float hgt = Mathf.Clamp01(fibres * 0.35f + plates * 0.75f - furrow * 0.7f);
                height[y * w + x] = hgt;

                float mossAmount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.75f, TileFbm(u, v, 3, 3, 4, seed + 21)));
                Color c = Color.Lerp(dark, light, Mathf.Pow(hgt, 1.2f));
                c = Color.Lerp(c, moss, mossAmount * 0.55f * hgt);
                pixels[y * w + x] = c;
            }
        }

        albedo = NewTexture(w, h, false, "BarkAlbedo");
        albedo.SetPixels32(pixels);
        albedo.Apply(true);
        normal = NormalFromHeight(height, w, h, 9f, "BarkNormal");
    }

    // ---------------------------------------------------------------- Rock

    public static void Rock(int seed, out Texture2D albedo, out Texture2D normal)
    {
        const int size = 512;
        float[] height = new float[size * size];
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float body = TileFbm(u, v, 5, 5, 6, seed);
                float cracks = Mathf.Pow(1f - Mathf.Abs(TileFbm(u, v, 7, 7, 4, seed + 5) * 2f - 1f), 10f);
                float grain = TileFbm(u, v, 64, 64, 2, seed + 9);
                float hgt = Mathf.Clamp01(body * 0.9f + grain * 0.15f - cracks * 0.5f);
                height[y * size + x] = hgt;

                float mineral = TileFbm(u, v, 3, 3, 3, seed + 15);
                Color c = Color.Lerp(new Color(0.24f, 0.23f, 0.21f), new Color(0.60f, 0.58f, 0.54f), hgt);
                c = Color.Lerp(c, c * new Color(1.08f, 1.0f, 0.9f), mineral); // warm/cool variation
                float lichen = Mathf.InverseLerp(0.62f, 0.7f, TileFbm(u, v, 10, 10, 3, seed + 41));
                c = Color.Lerp(c, new Color(0.55f, 0.56f, 0.38f), Mathf.Clamp01(lichen) * 0.6f);
                c *= Mathf.Lerp(0.55f, 1f, 1f - cracks);
                pixels[y * size + x] = c;
            }
        }

        albedo = NewTexture(size, size, false, "RockAlbedo");
        albedo.SetPixels32(pixels);
        albedo.Apply(true);
        normal = NormalFromHeight(height, size, size, 6f, "RockNormal");
    }

    // ---------------------------------------------------------------- Leaf atlas

    // 2x2 atlas: green leaf spray, dark swamp leaf spray, pine needle twig, hanging moss
    public static Texture2D LeafAtlas()
    {
        const int size = 1024, q = size / 2;
        Color32[] px = new Color32[size * size];
        Color32 background = new Color32(45, 70, 30, 0); // leaf-coloured but invisible, avoids dark fringes
        for (int i = 0; i < px.Length; i++) px[i] = background;

        System.Random rng = new System.Random(1234);
        PaintLeafSpray(px, size, new RectInt(0, 0, q, q), rng,
            new Color(0.13f, 0.27f, 0.06f), new Color(0.38f, 0.55f, 0.14f));
        PaintLeafSpray(px, size, new RectInt(q, 0, q, q), rng,
            new Color(0.10f, 0.17f, 0.05f), new Color(0.30f, 0.38f, 0.13f));
        PaintNeedles(px, size, new RectInt(0, q, q, q), rng);
        PaintMoss(px, size, new RectInt(q, q, q, q), rng);

        Texture2D tex = NewTexture(size, size, false, "LeafAtlas", TextureWrapMode.Clamp);
        tex.SetPixels32(px);
        tex.Apply(true);
        tex.mipMapBias = -0.7f; // keep cut-out leaves from thinning out with distance
        return tex;
    }

    public static Rect AtlasRect(int quadrant)
    {
        float x = quadrant % 2 == 0 ? 0f : 0.5f;
        float y = quadrant < 2 ? 0f : 0.5f;
        const float inset = 0.006f;
        return new Rect(x + inset, y + inset, 0.5f - inset * 2f, 0.5f - inset * 2f);
    }

    private static float RandF(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    private static void PaintLine(Color32[] px, int size, RectInt region, Vector2 a, Vector2 b, float r0, float r1, Color color)
    {
        int minX = Mathf.Max(region.xMin + 1, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - r0 - 1));
        int maxX = Mathf.Min(region.xMax - 2, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + r0 + 1));
        int minY = Mathf.Max(region.yMin + 1, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - r0 - 1));
        int maxY = Mathf.Min(region.yMax - 2, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + r0 + 1));
        Vector2 ab = b - a;
        float lenSq = Mathf.Max(ab.sqrMagnitude, 0.0001f);
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                Vector2 p = new Vector2(x, y);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                float r = Mathf.Lerp(r0, r1, t);
                if (Vector2.Distance(p, a + ab * t) <= r)
                {
                    float shade = Mathf.Lerp(0.8f, 1.1f, t);
                    px[y * size + x] = new Color(color.r * shade, color.g * shade, color.b * shade, 1f);
                }
            }
        }
    }

    private static void PaintLeaf(Color32[] px, int size, RectInt region, Vector2 basePos, float angle, float length, float width, Color color)
    {
        Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        Vector2 perp = new Vector2(-dir.y, dir.x);
        Vector2 tip = basePos + dir * length;
        int minX = Mathf.Max(region.xMin + 1, Mathf.FloorToInt(Mathf.Min(basePos.x, tip.x) - width));
        int maxX = Mathf.Min(region.xMax - 2, Mathf.CeilToInt(Mathf.Max(basePos.x, tip.x) + width));
        int minY = Mathf.Max(region.yMin + 1, Mathf.FloorToInt(Mathf.Min(basePos.y, tip.y) - width));
        int maxY = Mathf.Min(region.yMax - 2, Mathf.CeilToInt(Mathf.Max(basePos.y, tip.y) + width));

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                Vector2 d = new Vector2(x, y) - basePos;
                float a = Vector2.Dot(d, dir) / length;
                if (a < 0f || a > 1f) continue;
                float b = Vector2.Dot(d, perp);
                float half = width * 0.5f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(a, 0.85f)), 0.75f);
                if (Mathf.Abs(b) > half) continue;

                float across = Mathf.Abs(b) / Mathf.Max(half, 0.001f);
                // midrib, side veins, slightly darker edges and a lighter sunlit side
                float shade = 1f;
                if (Mathf.Abs(b) < 1.1f) shade *= 0.78f;
                float vein = Mathf.Abs(Mathf.Sin((a * 9f - across * 2.2f) * Mathf.PI));
                shade *= Mathf.Lerp(0.92f, 1.04f, vein);
                shade *= Mathf.Lerp(1.05f, 0.82f, across * across);
                shade *= b > 0f ? 1.06f : 0.94f;
                px[y * size + x] = new Color(color.r * shade, color.g * shade, color.b * shade, 1f);
            }
        }
    }

    private static void PaintLeafSpray(Color32[] px, int size, RectInt region, System.Random rng, Color darkLeaf, Color lightLeaf)
    {
        Color twig = new Color(0.25f, 0.19f, 0.13f);
        float q = region.width;
        Vector2 origin = new Vector2(region.x + q * 0.5f, region.y + q * 0.04f);
        Vector2 stemTop = new Vector2(region.x + q * RandF(rng, 0.45f, 0.55f), region.y + q * 0.82f);
        PaintLine(px, size, region, origin, stemTop, 4f, 1.5f, twig);

        // side twigs
        Vector2[] twigEnds = new Vector2[6];
        Vector2[] twigStarts = new Vector2[6];
        for (int i = 0; i < twigEnds.Length; i++)
        {
            float t = Mathf.Lerp(0.2f, 0.85f, i / (twigEnds.Length - 1f));
            Vector2 start = Vector2.Lerp(origin, stemTop, t);
            float side = i % 2 == 0 ? -1f : 1f;
            Vector2 end = start + new Vector2(side * q * RandF(rng, 0.22f, 0.36f), q * RandF(rng, 0.06f, 0.16f));
            PaintLine(px, size, region, start, end, 2.5f, 1f, twig);
            twigStarts[i] = start;
            twigEnds[i] = end;
        }

        // leaves along every twig, back to front so leaves overlap naturally
        for (int i = 0; i < 90; i++)
        {
            int twigIndex = rng.Next(twigEnds.Length + 1);
            Vector2 a = twigIndex < twigEnds.Length ? twigStarts[twigIndex] : origin;
            Vector2 b = twigIndex < twigEnds.Length ? twigEnds[twigIndex] : stemTop;
            float t = RandF(rng, 0.25f, 1f);
            Vector2 attach = Vector2.Lerp(a, b, t);
            Vector2 twigDir = (b - a).normalized;
            float baseAngle = Mathf.Atan2(twigDir.y, twigDir.x);
            float angle = baseAngle + RandF(rng, 0.5f, 1.2f) * (rng.Next(2) == 0 ? -1f : 1f) + RandF(rng, -0.2f, 0.4f);
            float length = q * RandF(rng, 0.11f, 0.17f);
            Color c = Color.Lerp(darkLeaf, lightLeaf, (float)rng.NextDouble());
            c = Color.Lerp(c, new Color(0.55f, 0.55f, 0.2f), (float)rng.NextDouble() * 0.12f);
            PaintLeaf(px, size, region, attach, angle, length, length * RandF(rng, 0.42f, 0.55f), c);
        }
    }

    private static void PaintNeedles(Color32[] px, int size, RectInt region, System.Random rng)
    {
        float q = region.width;
        Vector2 bottom = new Vector2(region.x + q * 0.5f, region.y + q * 0.02f);
        Vector2 top = new Vector2(region.x + q * 0.5f, region.y + q * 0.97f);
        Color twig = new Color(0.30f, 0.20f, 0.13f);

        // Needles along the twig on both sides, angled forward, getting shorter toward the tip
        for (int i = 0; i < 520; i++)
        {
            float t = RandF(rng, 0.03f, 0.98f);
            Vector2 attach = Vector2.Lerp(bottom, top, t) + new Vector2(RandF(rng, -2f, 2f), 0f);
            float side = rng.Next(2) == 0 ? -1f : 1f;
            float angle = Mathf.PI * 0.5f - side * RandF(rng, 0.55f, 1.15f);
            float length = q * RandF(rng, 0.16f, 0.24f) * Mathf.Lerp(1f, 0.55f, t);
            Vector2 end = attach + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * length;
            Color c = Color.Lerp(new Color(0.06f, 0.16f, 0.07f), new Color(0.19f, 0.36f, 0.16f), (float)rng.NextDouble());
            PaintLine(px, size, region, attach, end, 1.6f, 0.8f, c);
        }
        PaintLine(px, size, region, bottom, top, 4.5f, 2f, twig);
    }

    private static void PaintMoss(Color32[] px, int size, RectInt region, System.Random rng)
    {
        float q = region.width;
        for (int s = 0; s < 140; s++)
        {
            float x = region.x + q * RandF(rng, 0.08f, 0.92f);
            float y = region.y + q * 0.98f;
            float length = q * RandF(rng, 0.35f, 0.95f) * (1f - Mathf.Abs(x - region.x - q * 0.5f) / q);
            float phase = RandF(rng, 0f, 10f);
            float sway = RandF(rng, 3f, 9f);
            Color c = Color.Lerp(new Color(0.30f, 0.34f, 0.24f), new Color(0.56f, 0.60f, 0.46f), (float)rng.NextDouble());
            Vector2 prev = new Vector2(x, y);
            const int steps = 14;
            for (int k = 1; k <= steps; k++)
            {
                float t = k / (float)steps;
                Vector2 next = new Vector2(x + Mathf.Sin(phase + t * 6f) * sway * t, y - length * t);
                PaintLine(px, size, region, prev, next, Mathf.Lerp(2.2f, 0.9f, t), Mathf.Lerp(2.2f, 0.9f, t), c);
                prev = next;
            }
        }
    }

    // ---------------------------------------------------------------- Materials

    private static Shader LitShader()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        return shader != null ? shader : Shader.Find("Standard");
    }

    public static Material Surface(string name, Texture2D albedo, Texture2D normal, float normalStrength, float smoothness, Color tint)
    {
        Material m = new Material(LitShader()) { name = name, enableInstancing = true };
        m.SetTexture("_BaseMap", albedo);
        m.SetTexture("_MainTex", albedo);
        m.SetColor("_BaseColor", tint);
        m.SetColor("_Color", tint);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Glossiness", smoothness);
        if (normal != null)
        {
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", normalStrength);
            m.EnableKeyword("_NORMALMAP");
        }
        return m;
    }

    public static Material Foliage(Texture2D atlas)
    {
        Material m = new Material(LitShader()) { name = "Foliage", enableInstancing = true };
        m.SetTexture("_BaseMap", atlas);
        m.SetTexture("_MainTex", atlas);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.22f);
        m.SetFloat("_Glossiness", 0.22f);
        // Cut-out leaves, visible from both sides
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", 0.4f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Cull", (float)CullMode.Off);
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.renderQueue = (int)RenderQueue.AlphaTest;
        return m;
    }

    // Simple gradient palette material for reeds and lily pads
    public static Material Palette(Color[,] columns)
    {
        int count = columns.GetLength(0);
        const int height = 64;
        Texture2D tex = new Texture2D(count, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "PlantPalette"
        };
        for (int x = 0; x < count; x++)
        {
            for (int y = 0; y < height; y++)
            {
                tex.SetPixel(x, y, Color.Lerp(columns[x, 0], columns[x, 1], Mathf.SmoothStep(0f, 1f, y / (height - 1f))));
            }
        }
        tex.Apply();

        Material m = new Material(LitShader()) { name = "Plants", enableInstancing = true };
        m.SetTexture("_BaseMap", tex);
        m.SetTexture("_MainTex", tex);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.1f);
        m.SetFloat("_Cull", (float)CullMode.Off);
        return m;
    }
}
