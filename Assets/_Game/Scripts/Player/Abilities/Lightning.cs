using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Lightning made in code: jagged, flickering bolts (a white-hot core inside a coloured glow) with side
/// branches and a flash of light, plus little crackling arcs that cling to something (ArcCrackle).
/// </summary>
public static class Lightning
{
    static Material mat;

    /// <summary>Vertex-coloured material, so each bolt can fade on its own.</summary>
    public static Material Mat
    {
        get
        {
            if (!mat)
            {
                var s = Shader.Find("Sprites/Default");
                if (!s) s = Shader.Find("Universal Render Pipeline/Unlit");
                mat = new Material(s) { name = "Lightning (generated)" };
            }
            return mat;
        }
    }

    /// <summary>A bolt from 'from' to 'to'.</summary>
    public static void Strike(Vector3 from, Vector3 to, Color color, float width = 0.12f, float life = 0.25f, int branches = 2, bool flash = true)
    {
        var go = new GameObject("Lightning");
        go.AddComponent<LightningBolt>().Init(from, to, color, width, life, branches, flash);
    }

    /// <summary>A bolt straight down out of the sky onto a point.</summary>
    public static void FromSky(Vector3 ground, Color color, float height = 10f, float width = 0.14f, bool flash = true)
    {
        Vector3 top = ground + new Vector3(Random.Range(-2f, 2f), height, Random.Range(-2f, 2f));
        Strike(top, ground, color, width, 0.3f, 3, flash);
    }

    public static LineRenderer NewLine(Transform parent, float width, int points)
    {
        var go = new GameObject("Arc");
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = points;
        lr.widthMultiplier = width;
        lr.sharedMaterial = Mat;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    /// <summary>Lays a line out as a zig-zag between a and b (biggest wiggle in the middle).</summary>
    public static void Jag(LineRenderer lr, Vector3 a, Vector3 b, float jitter)
    {
        int n = lr.positionCount;
        Vector3 d = b - a;
        Vector3 side = Vector3.Cross(d, Vector3.up);
        if (side.sqrMagnitude < 0.001f) side = Vector3.right;
        side.Normalize();
        Vector3 side2 = Vector3.Cross(d, side).normalized;
        for (int i = 0; i < n; i++)
        {
            float f = i / (float)(n - 1);
            float w = (i == 0 || i == n - 1) ? 0f : jitter * Mathf.Sin(f * Mathf.PI) * Random.Range(0.3f, 1f);
            lr.SetPosition(i, a + d * f + side * Random.Range(-w, w) + side2 * Random.Range(-w, w) * 0.6f);
        }
    }

    public static void SetColor(LineRenderer lr, Color c, float alpha)
    {
        c.a = alpha;
        lr.startColor = c; lr.endColor = c;
    }
}

/// <summary>One lightning strike: flickers a few times, then fades and cleans itself up.</summary>
[AddComponentMenu("")]
public class LightningBolt : MonoBehaviour
{
    readonly List<(LineRenderer glow, LineRenderer core, Vector3 a, Vector3 b, float jitter)> parts =
        new List<(LineRenderer, LineRenderer, Vector3, Vector3, float)>();
    Light flash;
    Color color;
    float life, age, nextJag;

    public void Init(Vector3 from, Vector3 to, Color c, float width, float lifetime, int branches, bool withFlash)
    {
        color = c; life = lifetime;
        float len = Vector3.Distance(from, to);
        AddPart(from, to, width, Mathf.Clamp(Mathf.CeilToInt(len * 1.6f), 6, 28), len * 0.09f);
        for (int i = 0; i < branches; i++)
        {
            Vector3 start = Vector3.Lerp(from, to, Random.Range(0.2f, 0.7f));
            Vector3 end = start + (to - from).normalized * len * Random.Range(0.15f, 0.3f) + Random.insideUnitSphere * len * 0.18f;
            AddPart(start, end, width * 0.5f, 6, Vector3.Distance(start, end) * 0.15f);
        }
        if (withFlash)
        {
            flash = FxUtil.PointLight(transform, c, Mathf.Clamp(len * 1.2f, 6f, 22f), 8f);
            flash.transform.position = to + Vector3.up * 0.8f;
        }
        Rejag();
    }

    void AddPart(Vector3 a, Vector3 b, float width, int points, float jitter)
    {
        var glow = Lightning.NewLine(transform, width * 3.2f, points);
        var core = Lightning.NewLine(transform, width, points);
        parts.Add((glow, core, a, b, jitter));
    }

    void Rejag()
    {
        foreach (var p in parts)
        {
            Lightning.Jag(p.core, p.a, p.b, p.jitter);
            for (int i = 0; i < p.core.positionCount; i++) p.glow.SetPosition(i, p.core.GetPosition(i));
        }
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= life) { Destroy(gameObject); return; }
        if (Time.time >= nextJag) { nextJag = Time.time + 0.045f; Rejag(); }
        float fade = 1f - age / life;
        float flicker = Random.value < 0.2f ? 0.35f : 1f;
        float a = fade * flicker;
        foreach (var p in parts)
        {
            Lightning.SetColor(p.glow, color, 0.45f * a);
            Lightning.SetColor(p.core, Color.Lerp(color, Color.white, 0.75f), a);
        }
        if (flash) flash.intensity = 8f * a;
    }
}

/// <summary>Small electric arcs that keep jumping around something (an orb, a shocked enemy).</summary>
[AddComponentMenu("")]
public class ArcCrackle : MonoBehaviour
{
    Color color;
    float radius, until, next;
    LineRenderer[] arcs;
    Transform follow;
    Vector3 offset;

    /// <summary>Crackles around 'target' (centred 'offset' above its pivot) for 'seconds' (0 = forever).</summary>
    public static ArcCrackle Add(Transform target, Vector3 offset, float radius, Color color, float seconds, int count = 4)
    {
        var go = new GameObject("Arc Crackle");
        var c = go.AddComponent<ArcCrackle>();
        c.follow = target; c.offset = offset; c.radius = radius; c.color = color;
        c.until = seconds > 0f ? Time.time + seconds : float.MaxValue;
        c.arcs = new LineRenderer[count];
        for (int i = 0; i < count; i++) c.arcs[i] = Lightning.NewLine(go.transform, Mathf.Clamp(radius * 0.06f, 0.025f, 0.08f), 6);
        return c;
    }

    private void LateUpdate()
    {
        if (!follow || Time.time > until) { Destroy(gameObject); return; }
        if (Time.time < next) return;
        next = Time.time + 0.05f;
        Vector3 c = follow.position + offset;
        foreach (var lr in arcs)
        {
            bool on = Random.value < 0.8f;
            lr.enabled = on;
            if (!on) continue;
            Vector3 a = c + Random.onUnitSphere * radius;
            Vector3 b = c + Random.onUnitSphere * radius;
            Lightning.Jag(lr, a, b, radius * 0.35f);
            Lightning.SetColor(lr, Color.Lerp(color, Color.white, Random.value * 0.6f), 1f);
        }
    }
}
