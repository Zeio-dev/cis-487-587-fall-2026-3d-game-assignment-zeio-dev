using UnityEngine;

/// <summary>
/// Default icons for the three ultimate abilities, drawn in code (white, so the button tints them):
/// 0 = storm cloud with a lightning bolt, 1 = flame with a bolt through it, 2 = ice mirror with a snowflake.
/// Replace them with your own PNG via the skill button's Custom Icon.
/// </summary>
public static class AbilityIcons
{
    const int Size = 128;
    static readonly Sprite[] cache = new Sprite[3];

    public static Sprite For(int slot)
    {
        if (slot < 0 || slot > 2) return null;
        if (cache[slot]) return cache[slot];
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "Ability Icon " + slot, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int hits = 0;     // 4x4 supersampling for smooth edges
                for (int sy = 0; sy < 4; sy++)
                    for (int sx = 0; sx < 4; sx++)
                        if (Inside(slot, (x + (sx + 0.5f) / 4f) / Size, (y + (sy + 0.5f) / 4f) / Size)) hits++;
                px[y * Size + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 16));
            }
        tex.SetPixels32(px);
        tex.Apply();
        cache[slot] = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
        cache[slot].name = tex.name;
        return cache[slot];
    }

    static readonly Vector2[] Bolt =
    {
        new Vector2(0.56f, 0.60f), new Vector2(0.34f, 0.30f), new Vector2(0.48f, 0.30f), new Vector2(0.40f, 0.04f),
        new Vector2(0.70f, 0.40f), new Vector2(0.54f, 0.40f), new Vector2(0.64f, 0.60f),
    };

    static readonly Vector2[] SmallBolt =
    {
        new Vector2(0.53f, 0.66f), new Vector2(0.40f, 0.40f), new Vector2(0.50f, 0.40f), new Vector2(0.44f, 0.16f),
        new Vector2(0.63f, 0.47f), new Vector2(0.53f, 0.47f), new Vector2(0.60f, 0.66f),
    };

    static bool Inside(int slot, float u, float v)
    {
        var p = new Vector2(u, v);
        switch (slot)
        {
            case 0:   // storm cloud + bolt
                bool cloud = Circle(p, 0.34f, 0.70f, 0.15f) || Circle(p, 0.52f, 0.78f, 0.19f) || Circle(p, 0.70f, 0.69f, 0.14f)
                             || (u > 0.24f && u < 0.80f && v > 0.58f && v < 0.72f);
                bool gap = v < 0.62f && v > 0.56f && u > 0.2f && u < 0.85f;   // a thin gap between cloud and bolt
                return (cloud && !gap && v > 0.6f) || Poly(p, Bolt);
            case 1:   // flame with a bolt cut through it
            {
                bool flame = Circle(p, 0.5f, 0.36f, 0.27f);
                if (!flame && v > 0.36f && v < 0.95f)
                {
                    float k = (0.95f - v) / 0.59f;
                    float half = 0.27f * Mathf.Pow(k, 0.85f);
                    float cx = 0.5f + 0.07f * Mathf.Sin((v - 0.36f) * 7f);
                    flame = Mathf.Abs(u - cx) < half;
                }
                return flame && !Poly(p, SmallBolt);
            }
            default:  // ice mirror ring + snowflake
            {
                float ex = (u - 0.5f) / 0.33f, ey = (v - 0.5f) / 0.45f;
                float e = ex * ex + ey * ey;
                bool ring = e <= 1f && e >= 0.78f;
                bool flake = false;
                var c = new Vector2(0.5f, 0.5f);
                for (int i = 0; i < 6; i++)
                {
                    float a = (90f + i * 60f) * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var end = c + dir * 0.24f;
                    flake |= Seg(p, c, end, 0.025f);
                    var mid = c + dir * 0.15f;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float b = a + s * 45f * Mathf.Deg2Rad;
                        flake |= Seg(p, mid, mid + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * 0.08f, 0.02f);
                    }
                }
                return ring || flake;
            }
        }
    }

    static bool Circle(Vector2 p, float x, float y, float r) => (p - new Vector2(x, y)).sqrMagnitude <= r * r;

    static bool Seg(Vector2 p, Vector2 a, Vector2 b, float w)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return (p - (a + ab * t)).sqrMagnitude <= w * w;
    }

    static bool Poly(Vector2 p, Vector2[] pts)
    {
        bool inside = false;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            if ((pts[i].y > p.y) != (pts[j].y > p.y) &&
                p.x < (pts[j].x - pts[i].x) * (p.y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x)
                inside = !inside;
        return inside;
    }
}
