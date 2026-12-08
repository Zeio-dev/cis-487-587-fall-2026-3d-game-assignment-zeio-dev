using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Turns the boss arena into a radiant royal hall.
/// - The red hexagram sigil is removed from the floor and replaced with a gold royal emblem: gold rings, a sunburst,
///   a crown in the centre, jewels and a royal carpet from the entrance.
/// - The floor becomes polished white marble, the walls pale stone with gold trim, the brazier fires burn white.
/// - While the player is inside, the hall fills with soft luminous white light: bright ambient light, a white haze,
///   soft overhead lights and drifting motes (no bloom or self-glowing surfaces). Dark enemies stand out sharply against it.
/// Added automatically by Boss Arena Lock (or Add Component > Level > Arena Radiance).
/// </summary>
[AddComponentMenu("Level/Arena Radiance")]
public class ArenaRadiance : MonoBehaviour
{
    [Tooltip("The arena floor. Empty = the object named below.")]
    public Transform arenaFloor;
    public string arenaFloorName = "Room_05_BossArena_Floor";
    public string arenaWallsName = "Room_05_BossArena_Walls";
    public string entranceName = "Gate_BossEntrance";
    [Min(0.05f)] public float fadeSeconds = 1.5f;

    [Header("Light")]
    public Color lightColor = new Color(0.93f, 0.95f, 1f);
    [Tooltip("Brightness of the soft ambient light filling the hall.")]
    [Range(0f, 3f)] public float ambient = 1.25f;
    [Tooltip("Soft lights hanging over the hall.")]
    [Range(0f, 8f)] public float overheadLight = 3f;
    [Tooltip("The white haze in the air (0 = none).")]
    [Range(0f, 0.08f)] public float haze = 0.022f;
    public Color hazeColor = new Color(0.88f, 0.91f, 0.98f);
    [Tooltip("Colour the brazier lights inside the arena turn.")]
    public Color brazierColor = new Color(0.85f, 0.92f, 1f);
    [Min(0f)] public float brazierBoost = 1.4f;
    [Range(0f, 1f)] public float breathe = 0.12f;

    [Header("Room")]
    public Color marble = new Color(0.9f, 0.91f, 0.94f);
    public Color marbleInner = new Color(0.97f, 0.96f, 0.93f);
    public Color stone = new Color(0.8f, 0.83f, 0.9f);
    public Color gold = new Color(1f, 0.78f, 0.32f);
    public Color jewel = new Color(0.72f, 0.04f, 0.12f);
    public Color carpet = new Color(0.12f, 0.15f, 0.48f);
    public bool motes = true;

    public bool PlayerInside { get; private set; }

    // the floor model's own measurements (Blender units), used to lay the emblem flush on its layers
    const float ModelRadius = 17.3f, ModelBottom = -0.2f, ModelTop = 0.09f;

    Transform player;
    Vector3 centre;
    float radius, top, bottom, d = -1f, scaleXZ = 1f, scaleY = 1f, floorBase;
    SphericalHarmonicsL2 baseProbe, brightProbe;
    bool baseFog; Color baseFogColor; FogMode baseFogMode; float baseFogDensity;
    readonly List<Light> braziers = new List<Light>();
    readonly List<(Color c, float i, float r)> brazierBase = new List<(Color, float, float)>();
    readonly List<Light> overhead = new List<Light>();
    readonly List<float> overheadMax = new List<float>();
    readonly List<Material> glowing = new List<Material>();
    readonly List<Color> glowBase = new List<Color>();
    ParticleSystem moteSystem;
    Transform emblem;
    bool ready;

    private void Start()
    {
        if (!arenaFloor) { var g = GameObject.Find(arenaFloorName); if (g) arenaFloor = g.transform; }
        if (!arenaFloor) { enabled = false; return; }

        Renderer fr = arenaFloor.GetComponent<Renderer>();
        Bounds b = fr ? fr.bounds
                 : arenaFloor.TryGetComponent(out Collider c) ? c.bounds : new Bounds(arenaFloor.position, Vector3.one * 34f);
        centre = b.center;
        radius = Mathf.Max(b.extents.x, b.extents.z);
        bottom = b.min.y - 2f;
        top = b.max.y + 12f;
        scaleXZ = radius / ModelRadius;
        scaleY = b.size.y > 0.001f ? b.size.y / (ModelTop - ModelBottom) : 1f;
        floorBase = b.min.y;
        centre.y = b.max.y;

        RestyleFloor(fr);
        RestyleWalls();
        BuildEmblem();
        FindBraziers();
        BuildOverheadLights();
        if (motes) BuildMotes();

        baseProbe = RenderSettings.ambientProbe;
        brightProbe = new SphericalHarmonicsL2();
        brightProbe.AddAmbientLight(lightColor * ambient);
        baseFog = RenderSettings.fog; baseFogColor = RenderSettings.fogColor;
        baseFogMode = RenderSettings.fogMode; baseFogDensity = RenderSettings.fogDensity;

        ready = true;
        Apply(0f);
    }

    /// <summary>World height of a layer of the floor model (z in Blender units).</summary>
    float Level(float modelZ) => floorBase + (modelZ - ModelBottom) * scaleY;

    // ===================================================================== materials
    void RestyleFloor(Renderer fr)
    {
        if (!fr) return;
        var mats = fr.materials;                       // own copies: the arena only
        for (int i = 0; i < mats.Length; i++)
        {
            var m = mats[i];
            if (!m) continue;
            if (m.name.Contains("Rune")) mats[i] = Hidden();                       // the sigil: gone
            else if (m.name.Contains("Inner")) Restyle(m, marbleInner, 0f, 0.82f, 0f);
            else Restyle(m, marble, 0f, 0.75f, 0f);
        }
        fr.materials = mats;
    }

    void RestyleWalls()
    {
        var w = GameObject.Find(arenaWallsName);
        if (!w) return;
        foreach (var r in w.GetComponentsInChildren<Renderer>())
        {
            var mats = r.materials;
            foreach (var m in mats)
            {
                if (!m) continue;
                string n = m.name;
                if (n.Contains("Flame")) Restyle(m, Color.white, 2.5f, 0.5f, 0f, Color.Lerp(brazierColor, Color.white, 0.5f));
                else if (n.Contains("Trim") || n.Contains("Gold")) Restyle(m, gold, 0f, 0.8f, 0.9f);
                else if (n.Contains("Pillar")) Restyle(m, marbleInner, 0f, 0.7f, 0f);
                else if (n.Contains("Wall")) Restyle(m, stone, 0f, 0.45f, 0f);
            }
            r.materials = mats;
        }
    }

    void Restyle(Material m, Color baseColor, float glow, float smooth, float metal, Color? glowColor = null)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
        m.color = baseColor;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (glow <= 0f)
        {
            m.DisableKeyword("_EMISSION");                                  // no glow of its own
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
        }
        else if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            Color e = (glowColor ?? baseColor) * glow;
            m.SetColor("_EmissionColor", e);
            glowing.Add(m); glowBase.Add(e);
        }
    }

    static Material hidden;
    static Material Hidden()
    {
        if (hidden) return hidden;
        hidden = new Material(FxUtil.Unlit(new Color(0f, 0f, 0f, 0f), true)) { name = "Hidden (sigil removed)" };
        return hidden;
    }

    static Material Lit(string name, Color c, float smooth, float metal, float glow)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        var m = new Material(shader) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (glow > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", c * glow);
        }
        return m;
    }

    // ===================================================================== the royal emblem
    void BuildEmblem()
    {
        emblem = new GameObject("Royal Emblem").transform;
        emblem.SetParent(transform, false);
        emblem.position = new Vector3(centre.x, 0f, centre.z);

        var goldMat = Lit("Royal Gold", gold, 0.85f, 1f, 0f);
        var paleGold = Lit("Royal Gold (pale)", Color.Lerp(gold, Color.white, 0.45f), 0.8f, 0.9f, 0f);
        var jewelMat = Lit("Royal Jewel", jewel, 0.95f, 0.2f, 0f);
        var carpetMat = Lit("Royal Carpet", carpet, 0.15f, 0f, 0f);
        float s = scaleXZ;

        // the two gold rings sit exactly over where the red rings were
        float outerY = Level(0.03f), innerY = Level(0.06f), coreY = Level(0.076f), midY = Level(0.046f);
        Piece("Outer Ring", Annulus(6.62f * s, 7.08f * s, 96), outerY, goldMat);
        Piece("Outer Ring Line", Annulus(7.25f * s, 7.36f * s, 96), Level(0.016f), paleGold);
        Piece("Inner Ring", Annulus(4.22f * s, 4.68f * s, 72), innerY, goldMat);

        // twelve gold diamonds with a jewel each, between the rings
        for (int k = 0; k < 12; k++)
        {
            float a = k * 30f * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), side = new Vector2(-dir.y, dir.x);
            Vector2 c = dir * 5.65f * s;
            Piece("Diamond", Poly(c + dir * 0.75f * s, c + side * 0.32f * s, c - dir * 0.75f * s, c - side * 0.32f * s), midY, goldMat);
            Piece("Jewel", Annulus(0f, 0.14f * s, 16, c), midY + 0.004f, jewelMat);
        }

        // sunburst: long and short gold rays
        for (int k = 0; k < 24; k++)
        {
            float a = (k * 15f + 7.5f) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), side = new Vector2(-dir.y, dir.x);
            bool longRay = k % 2 == 0;
            float r0 = 1.75f * s, r1 = (longRay ? 4.05f : 3.1f) * s, w = (longRay ? 0.26f : 0.18f) * s;
            Piece("Ray", Poly(dir * r0 + side * w, dir * r1, dir * r0 - side * w), coreY, longRay ? goldMat : paleGold);
        }

        // centre medallion: gold ring, crown, jewels
        Piece("Medallion Ring", Annulus(1.45f * s, 1.62f * s, 64), coreY, goldMat);
        Vector2 fwd = EntranceDir();                                  // the crown faces whoever walks in
        Vector2 up = -fwd, right = new Vector2(up.y, -up.x);
        Vector2 P(float x, float y) => (right * x + up * y) * s;
        float cy = coreY + 0.003f;
        Piece("Crown Band", Poly(P(-0.8f, -0.55f), P(0.8f, -0.55f), P(0.8f, -0.2f), P(-0.8f, -0.2f)), cy, goldMat);
        float[] xs = { -0.8f, -0.4f, 0f, 0.4f, 0.8f };
        float[] hs = { 0.35f, 0.5f, 0.75f, 0.5f, 0.35f };
        for (int k = 0; k < 5; k++)
        {
            float x = xs[k], h = hs[k], half = k == 0 || k == 4 ? 0.14f : 0.2f;
            float x0 = Mathf.Max(-0.8f, x - half), x1 = Mathf.Min(0.8f, x + half);
            Piece("Crown Point", Poly(P(x0, -0.2f), P(x1, -0.2f), P(x, -0.2f + h)), cy, goldMat);
            Piece("Crown Pearl", Annulus(0f, 0.08f * s, 12, P(x, -0.2f + h + 0.06f)), cy, paleGold);
        }
        Piece("Crown Jewel", Annulus(0f, 0.13f * s, 16, P(0f, -0.38f)), cy + 0.003f, jewelMat);
        Piece("Crown Jewel L", Annulus(0f, 0.08f * s, 12, P(-0.48f, -0.38f)), cy + 0.003f, jewelMat);
        Piece("Crown Jewel R", Annulus(0f, 0.08f * s, 12, P(0.48f, -0.38f)), cy + 0.003f, jewelMat);

        // royal carpet from the entrance to the emblem, with gold edging
        float from = 7.45f * s, to = radius - 0.15f;
        if (to > from + 0.5f)
        {
            Vector2 cr = new Vector2(fwd.y, -fwd.x);
            float half = 1.25f * s, y = Level(0.016f);
            Piece("Royal Carpet", Poly(fwd * from - cr * half, fwd * to - cr * half, fwd * to + cr * half, fwd * from + cr * half), y, carpetMat);
            foreach (float e in new[] { -1f, 1f })
            {
                Vector2 o = cr * (half - 0.09f * s) * e;
                Piece("Carpet Edge", Poly(fwd * from + o - cr * 0.07f * s, fwd * to + o - cr * 0.07f * s,
                                          fwd * to + o + cr * 0.07f * s, fwd * from + o + cr * 0.07f * s), y + 0.003f, goldMat);
            }
        }
    }

    /// <summary>Flat direction (x, z) from the centre towards the arena entrance.</summary>
    Vector2 EntranceDir()
    {
        var g = GameObject.Find(entranceName);
        if (g)
        {
            Vector2 v = new Vector2(g.transform.position.x - centre.x, g.transform.position.z - centre.z);
            if (v.sqrMagnitude > 0.01f) return v.normalized;
        }
        return Vector2.down;
    }

    void Piece(string name, Mesh mesh, float y, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(emblem, false);
        go.transform.position = new Vector3(centre.x, y, centre.z);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    static Mesh Annulus(float rIn, float rOut, int seg, Vector2 offset = default)
    {
        var v = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 p0 = offset + dir * rIn, p1 = offset + dir * rOut;
            v.Add(new Vector3(p0.x, 0f, p0.y)); v.Add(new Vector3(p1.x, 0f, p1.y));
            if (i < seg)
            {
                int k = i * 2;
                t.Add(k); t.Add(k + 2); t.Add(k + 1);
                t.Add(k + 1); t.Add(k + 2); t.Add(k + 3);
            }
        }
        return Finish(v, t);
    }

    /// <summary>A flat convex polygon (points in x, z).</summary>
    static Mesh Poly(params Vector2[] pts)
    {
        var v = new List<Vector3>(); var t = new List<int>();
        foreach (var p in pts) v.Add(new Vector3(p.x, 0f, p.y));
        // wind so the face points up whichever order the points came in
        float area = 0f;
        for (int i = 0; i < pts.Length; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Length]; area += a.x * b.y - b.x * a.y; }
        for (int i = 1; i < pts.Length - 1; i++)
        {
            if (area > 0f) { t.Add(0); t.Add(i + 1); t.Add(i); }
            else { t.Add(0); t.Add(i); t.Add(i + 1); }
        }
        return Finish(v, t);
    }

    static Mesh Finish(List<Vector3> v, List<int> t)
    {
        var m = new Mesh { name = "Emblem Piece" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        var n = new Vector3[v.Count];
        for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
        m.normals = n;
        m.RecalculateBounds();
        return m;
    }

    // ===================================================================== lights, haze, bloom, motes
    void FindBraziers()
    {
        foreach (var l in FindObjectsByType<Light>())
        {
            if (l.type != LightType.Point) continue;
            Vector3 p = l.transform.position;
            if (new Vector2(p.x - centre.x, p.z - centre.z).magnitude > radius + 1.5f || p.y < bottom || p.y > top) continue;
            if (l.transform.IsChildOf(transform)) continue;
            if (l.GetComponentInParent<Health>()) continue;             // not the drake's eyes / aura
            braziers.Add(l);
            brazierBase.Add((l.color, l.intensity, l.range));
        }
    }

    void BuildOverheadLights()
    {
        Light Add(Vector3 at, float range, float max)
        {
            var l = FxUtil.PointLight(transform, lightColor, range, 0f);
            l.name = "Radiant Light";
            l.transform.position = at;
            overhead.Add(l); overheadMax.Add(max);
            return l;
        }
        Add(centre + Vector3.up * 9f, radius * 1.6f, overheadLight);
        for (int k = 0; k < 6; k++)
        {
            float a = (k * 60f + 30f) * Mathf.Deg2Rad;
            Add(centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * 0.6f + Vector3.up * 6f, radius * 0.8f, overheadLight * 0.5f);
        }
    }

    void BuildMotes()
    {
        var go = new GameObject("Radiant Motes");
        go.transform.SetParent(transform, false);
        go.transform.position = centre + Vector3.up * 3f;
        moteSystem = go.AddComponent<ParticleSystem>();
        moteSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = moteSystem.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.8f, 0.9f), new Color(0.9f, 0.95f, 1f, 0.7f));
        main.maxParticles = 400;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.01f;
        var em = moteSystem.emission; em.rateOverTime = 35f;
        var sh = moteSystem.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(radius * 1.7f, 6f, radius * 1.7f);
        var col = moteSystem.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var noise = moteSystem.noise; noise.enabled = true; noise.strength = 0.25f; noise.frequency = 0.3f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = MoteMaterial();
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    static Material moteMat;
    static Material MoteMaterial()
    {
        if (moteMat) return moteMat;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();
        moteMat = new Material(Shader.Find("Sprites/Default")) { name = "Radiant Mote", mainTexture = tex };
        return moteMat;
    }

    // ===================================================================== fading in and out
    private void Update()
    {
        if (!ready) return;
        if (!player) { var p = HudUtil.FindPlayer(); if (p) player = p.transform; else return; }
        Vector3 pos = player.position;
        Vector2 flat = new Vector2(pos.x - centre.x, pos.z - centre.z);
        PlayerInside = flat.magnitude < radius + 0.5f && pos.y > bottom && pos.y < top;

        float target = PlayerInside ? 1f : 0f;
        float next = Mathf.MoveTowards(Mathf.Max(d, 0f), target, Time.deltaTime / fadeSeconds);
        float b = 1f + breathe * Mathf.Sin(Time.time * 0.9f);
        if (!Mathf.Approximately(next, d) || next > 0f) Apply(next, b);

        if (moteSystem)
        {
            if (next > 0f && !moteSystem.isPlaying) moteSystem.Play();
            else if (next <= 0f && moteSystem.isPlaying) moteSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    void Apply(float amount, float b = 1f)
    {
        d = amount;
        RenderSettings.ambientProbe = baseProbe * (1f - d) + brightProbe * d;

        if (haze > 0f)
        {
            RenderSettings.fog = baseFog || d > 0f;
            if (d > 0f)
            {
                if (!baseFog) RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = Color.Lerp(baseFogColor, hazeColor, d);
                RenderSettings.fogDensity = Mathf.Lerp(baseFog ? baseFogDensity : 0f, haze, d);
            }
            else { RenderSettings.fogMode = baseFogMode; RenderSettings.fogColor = baseFogColor; RenderSettings.fogDensity = baseFogDensity; }
        }

        for (int i = 0; i < braziers.Count; i++)
        {
            var l = braziers[i]; if (!l) continue;
            var (c, inten, range) = brazierBase[i];
            l.color = Color.Lerp(c, brazierColor, d);
            l.intensity = inten * Mathf.Lerp(1f, brazierBoost, d);
            l.range = range * Mathf.Lerp(1f, 1.3f, d);
        }
        for (int i = 0; i < overhead.Count; i++) if (overhead[i]) overhead[i].intensity = overheadMax[i] * d * b;
        for (int i = 0; i < glowing.Count; i++)
            if (glowing[i]) glowing[i].SetColor("_EmissionColor", glowBase[i] * Mathf.Lerp(0.6f, b, d));
    }

    private void OnDisable() { if (ready) Apply(0f); }

    private void OnDestroy() { if (ready) Apply(0f); }
}
