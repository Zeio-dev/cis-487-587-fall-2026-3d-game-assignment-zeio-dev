using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
#endif

/// <summary>
/// Placeholder HUD art drawn pixel-by-pixel in code (the same idea as drawing onto a Pygame Surface).
/// In the Editor each image is saved once as a PNG in Assets/_Game/UI/Art/Placeholders/ so you can see it,
/// and the HUD uses those files. To use your own art, either:
///   - drag your sprite into the matching slot on the HUD component / Image, or
///   - overwrite the PNG with your own image of the same name (keep Texture Type = Sprite).
/// </summary>
public static class HudArt
{
    public const string Folder = "Assets/_Game/UI/Art/Placeholders";

    // ------------------------------------------------------------------ the sprites
    public static Sprite HeartFull  => Pixel("Heart_Full",  HeartPattern, HeartPalette(false), -1);
    public static Sprite HeartHalf  => Pixel("Heart_Half",  HeartPattern, HeartPalette(false), 6);
    public static Sprite HeartEmpty => Pixel("Heart_Empty", HeartPattern, HeartPalette(true), -1);

    public static Sprite Circle      => Smooth("Circle", 128, 128, 0, (x, y) => Disc(x, y, 64, 64, 63, Color.white));
    public static Sprite Panel       => Smooth("Status_Panel", 64, 64, 20, PaintPanel);
    public static Sprite MeterBack   => Smooth("Meter_Segment", 48, 20, 0, PaintMeterBack);
    public static Sprite MeterFill   => Smooth("Meter_Fill", 48, 20, 0, PaintMeterFill);
    public static Sprite SkillBase   => Smooth("Skill_Base", 128, 128, 0, PaintSkillBase);
    public static Sprite SkillFrame  => Smooth("Skill_Frame", 128, 128, 0, PaintSkillFrame);
    public static Sprite SkillIcon   => Smooth("Skill_Icon", 96, 96, 0, PaintSparkleIcon);
    public static Sprite MapFrame    => Smooth("MiniMap_Frame", 256, 256, 0, PaintMapFrame);
    public static Sprite MapGlass    => Smooth("MiniMap_Glass", 256, 256, 0, PaintMapGlass);
    public static Sprite MarkerArrow => Smooth("Marker_Arrow", 64, 64, 0, PaintArrow);
    public static Sprite MenuIcon    => Smooth("Menu_Button", 64, 64, 0, PaintMenu);
    public static Sprite PortraitFrame => Smooth("Portrait_Frame", 64, 64, 14, PaintPortraitFrame);
    public static Sprite PortraitPlaceholder => Smooth("Portrait_Placeholder", 128, 128, 0, PaintPortrait);

    // ------------------------------------------------------------------ pixel-art heart
    // X = outline, R = red, W = shine, D = shadow, . = transparent  (top row first)
    static readonly string[] HeartPattern =
    {
        "..XXX...XXX..",
        ".XRRRX.XRRRX.",
        "XRWWRRXRRRRRX",
        "XRWRRRRRRRRRX",
        "XRRRRRRRRRRRX",
        "XRRRRRRRRRRDX",
        ".XRRRRRRRRDX.",
        "..XRRRRRRDX..",
        "...XRRRRDX...",
        "....XRRDX....",
        ".....XDX.....",
        "......X......",
    };

    static Dictionary<char, Color> HeartPalette(bool empty) => new Dictionary<char, Color>
    {
        ['X'] = new Color32(40, 12, 16, 255),
        ['R'] = empty ? new Color32(70, 62, 70, 255) : new Color32(226, 32, 44, 255),
        ['W'] = empty ? new Color32(95, 88, 96, 255) : new Color32(255, 214, 214, 255),
        ['D'] = empty ? new Color32(52, 46, 54, 255) : new Color32(150, 14, 28, 255),
    };

    // ------------------------------------------------------------------ painters (x, y = pixel centre, y up)
    static Color PaintPanel(float x, float y)
    {
        float d = RoundRect(x, y, 32, 32, 31, 31, 14);
        Color c = Over(Clear, Shade(new Color(0.55f, 0.62f, 0.70f), d));          // outline
        return Over(c, Shade(new Color(0.84f, 0.89f, 0.93f, 0.95f), d + 2.5f));   // body
    }

    static Color PaintMeterBack(float x, float y)
    {
        float d = RoundRect(x, y, 24, 10, 23.5f, 9.5f, 4);
        Color c = Shade(new Color(0.16f, 0.19f, 0.23f), d);
        return Over(c, Shade(new Color(0.30f, 0.35f, 0.41f), d + 1.5f));
    }

    static Color PaintMeterFill(float x, float y)
    {
        float d = RoundRect(x, y, 24, 10, 22f, 8f, 3);
        float t = y / 20f;                                       // light at the top, darker at the bottom
        Color body = Color.Lerp(new Color(0.70f, 0.70f, 0.70f), Color.white, t);
        if (y > 13f && y < 16f) body = Color.Lerp(body, Color.white, 0.6f);   // shine line
        return Shade(body, d);
    }

    static Color PaintSkillBase(float x, float y)
    {
        float r = Dist(x, y, 64, 64);
        float shade = Mathf.Lerp(0.66f, 0.50f, r / 60f) + (y - 64f) / 128f * 0.12f;
        return Shade(new Color(shade, shade, shade + 0.02f), r - 58f);
    }

    static Color PaintSkillFrame(float x, float y)
    {
        float r = Dist(x, y, 64, 64);
        Color c = Shade(new Color(1f, 0.85f, 0.35f, 0.45f), r - 63.5f);                   // soft gold glow
        c = Over(c, Shade(new Color(0.42f, 0.36f, 0.18f), Ring(r, 49f, 61f)));           // dark edge
        Color cream = Color.Lerp(new Color(1f, 0.98f, 0.86f), new Color(0.88f, 0.78f, 0.42f), (r - 51f) / 9f);
        c = Over(c, Shade(cream, Ring(r, 51f, 59.5f)));                                   // cream ring
        return c;
    }

    static Color PaintSparkleIcon(float x, float y)
    {
        // 4-point star (astroid shape), super-sampled for smooth edges
        return Super(x, y, (sx, sy) =>
        {
            float ax = Mathf.Abs(sx - 48f) / 40f, ay = Mathf.Abs(sy - 48f) / 40f;
            return Mathf.Sqrt(ax) + Mathf.Sqrt(ay) <= 1f;
        }, Color.white);
    }

    static Color PaintMapFrame(float x, float y)
    {
        float r = Dist(x, y, 128, 128);
        Color c = Shade(new Color(0.08f, 0.10f, 0.13f), Ring(r, 109f, 127.5f));          // outer dark
        c = Over(c, Shade(new Color(0.20f, 0.24f, 0.31f), Ring(r, 111f, 125f)));         // rim
        c = Over(c, Shade(new Color(0.48f, 0.56f, 0.66f), Ring(r, 111f, 113.5f)));       // inner light edge
        return c;
    }

    static Color PaintMapGlass(float x, float y)
    {
        float r = Dist(x, y, 128, 128);
        if (r > 113f) return Clear;
        float edge = Mathf.InverseLerp(80f, 112f, r);
        Color c = new Color(0f, 0f, 0f, edge * edge * 0.45f);                             // vignette
        float hl = Dist(x, y, 100, 165);                                                  // top-left shine
        float shine = Mathf.Clamp01(1f - hl / 70f) * 0.12f;
        return Over(c, new Color(1f, 1f, 1f, shine));
    }

    static Color PaintArrow(float x, float y)
    {
        // Arrowhead pointing up, white with a dark outline (tinted by the Image colour)
        Vector2[] poly = { new Vector2(32, 60), new Vector2(56, 8), new Vector2(32, 22), new Vector2(8, 8) };
        Color outline = Super(x, y, (sx, sy) => NearPoly(sx, sy, poly, 3.5f), new Color(0.08f, 0.08f, 0.1f));
        Color fill = Super(x, y, (sx, sy) => InPoly(sx, sy, poly), Color.white);
        return Over(outline, fill);
    }

    static Color PaintMenu(float x, float y)
    {
        float d = RoundRect(x, y, 32, 32, 31, 31, 9);
        Color c = Shade(new Color(0.55f, 0.65f, 0.75f), d);
        c = Over(c, Shade(new Color(0.13f, 0.18f, 0.25f), d + 3f));
        foreach (float ly in new[] { 20f, 32f, 44f })
        {
            c = Over(c, Shade(Color.white, Dist(x, y, 19, ly) - 3.2f));                    // dot
            c = Over(c, Shade(Color.white, RoundRect(x, y, 37, ly, 12, 2.6f, 2.6f)));       // line
        }
        return c;
    }

    static Color PaintPortraitFrame(float x, float y)
    {
        float d = RoundRect(x, y, 32, 32, 31, 31, 4);
        Color c = Shade(new Color(0.10f, 0.08f, 0.06f), d);
        c = Over(c, Shade(new Color(0.90f, 0.70f, 0.28f), d + 3f));
        c.a *= Mathf.Clamp01(0.5f + (d + 6f));                                             // hollow middle
        return c;
    }

    static Color PaintPortrait(float x, float y)
    {
        Color bg = Color.Lerp(new Color(0.20f, 0.24f, 0.34f), new Color(0.40f, 0.52f, 0.68f), y / 128f);
        Color sil = new Color(0.10f, 0.13f, 0.20f);
        Color c = Over(bg, Shade(sil, Dist(x, y, 64, 74) - 26f));                          // head
        return Over(c, Shade(sil, RoundRect(x, y, 64, 8, 44, 30, 26)));                     // shoulders
    }

    // ------------------------------------------------------------------ shape maths
    static readonly Color Clear = new Color(1f, 1f, 1f, 0f);

    static float Dist(float x, float y, float cx, float cy) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));

    // signed distance from a ring between radii a and b (negative = inside the ring)
    static float Ring(float r, float a, float b) => Mathf.Max(a - r, r - b);

    // signed distance to a rounded rectangle centred on (cx, cy) with half-size (hx, hy)
    static float RoundRect(float x, float y, float cx, float cy, float hx, float hy, float rad)
    {
        float qx = Mathf.Abs(x - cx) - (hx - rad), qy = Mathf.Abs(y - cy) - (hy - rad);
        float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
        return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - rad;
    }

    static Color Disc(float x, float y, float cx, float cy, float r, Color c) => Shade(c, Dist(x, y, cx, cy) - r);

    // colour with anti-aliased coverage from a signed distance (d < 0 inside)
    static Color Shade(Color c, float d)
    {
        c.a *= Mathf.Clamp01(0.5f - d);
        return c;
    }

    // alpha-blend src over dst (like blitting one Pygame surface onto another)
    static Color Over(Color dst, Color src)
    {
        float a = src.a + dst.a * (1f - src.a);
        if (a <= 0f) return Clear;
        Color o = (src * src.a + dst * dst.a * (1f - src.a)) / a;
        o.a = a;
        return o;
    }

    static Color Super(float x, float y, Func<float, float, bool> inside, Color c)
    {
        int hits = 0;
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                if (inside(x - 0.5f + (i + 0.5f) / 4f, y - 0.5f + (j + 0.5f) / 4f)) hits++;
        c.a *= hits / 16f;
        return c;
    }

    static bool InPoly(float x, float y, Vector2[] p)
    {
        bool inside = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > y) != (p[j].y > y) && x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                inside = !inside;
        return inside;
    }

    static bool NearPoly(float x, float y, Vector2[] p, float width)
    {
        if (InPoly(x, y, p)) return true;
        var pt = new Vector2(x, y);
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
        {
            Vector2 a = p[j], b = p[i], ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(pt - a, ab) / ab.sqrMagnitude);
            if ((a + ab * t - pt).sqrMagnitude <= width * width) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ texture building
    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

    static Sprite Smooth(string name, int w, int h, int border, Func<float, float, Color> paint) =>
        Get(name, border, false, () =>
        {
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = paint(x + 0.5f, y + 0.5f);
            return MakeTexture(w, h, px, false);
        });

    // halfFromColumn >= 0: columns from there to the right use the "empty" palette (half heart)
    static Sprite Pixel(string name, string[] pattern, Dictionary<char, Color> palette, int halfFromColumn) =>
        Get(name, 0, true, () =>
        {
            int h = pattern.Length, w = pattern[0].Length;
            var emptyPal = HeartPalette(true);
            var px = new Color[w * h];
            for (int row = 0; row < h; row++)
                for (int x = 0; x < w; x++)
                {
                    char ch = pattern[row][x];
                    var pal = halfFromColumn >= 0 && x >= halfFromColumn ? emptyPal : palette;
                    if (halfFromColumn >= 0 && x == halfFromColumn && ch != '.' && ch != 'X') pal = palette; // keep the centre line red
                    px[(h - 1 - row) * w + x] = pal.TryGetValue(ch, out Color c) ? c : Clear;
                }
            return MakeTexture(w, h, px, true);
        });

    static Texture2D MakeTexture(int w, int h, Color[] px, bool point)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = point ? FilterMode.Point : FilterMode.Bilinear,
        };
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    static Sprite Get(string name, int border, bool point, Func<Texture2D> make)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) return GetAsset(name, border, point, make);
#endif
        if (cache.TryGetValue(name, out Sprite s) && s) return s;
        Texture2D tex = make();
        tex.name = name;
        s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0,
                          SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        s.name = name;
        cache[name] = s;
        return s;
    }

#if UNITY_EDITOR
    static Sprite GetAsset(string name, int border, bool point, Func<Texture2D> make)
    {
        string path = $"{Folder}/{name}.png";
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite) return sprite;

        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Folder);
            Texture2D tex = make();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
        }

        if (AssetImporter.GetAtPath(path) is TextureImporter imp)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.filterMode = point ? FilterMode.Point : FilterMode.Bilinear;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.spriteBorder = new Vector4(border, border, border, border);
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
#endif
}

/// <summary>Small helpers shared by the HUD scripts.</summary>
public static class HudUtil
{
    /// <summary>The player: the object tagged "Player", or else the one with Player Movement.</summary>
    public static GameObject FindPlayer()
    {
        GameObject p = null;
        try { p = GameObject.FindGameObjectWithTag("Player"); } catch (UnityException) { }
        if (p) return p;
        var pm = UnityEngine.Object.FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
        return pm ? pm.gameObject : null;
    }

    static Font font;
    public static Font Font => font ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
}
