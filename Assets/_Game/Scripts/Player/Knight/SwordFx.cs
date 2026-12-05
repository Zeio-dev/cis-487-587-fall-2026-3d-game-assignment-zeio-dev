using System.Collections;
using UnityEngine;

/// <summary>
/// Effects that make the sword feel heavy: crescent slash arcs that sweep through the air, a glowing blade trail,
/// hit-stop (the game freezes for a split second when a hit lands), and impact flashes.
/// Used by Knight Combat; everything is built in code and cleans itself up.
/// </summary>
public static class SwordFx
{
    // ------------------------------------------------------------------ hit-stop
    static HitStopRunner runner;

    /// <summary>Freezes the game almost completely for this many (real) seconds - the "crunch" of a big hit.</summary>
    public static void HitStop(float seconds, float slowScale = 0.04f)
    {
        if (seconds <= 0f || Time.timeScale <= 0f) return;      // never fight a pause menu
        if (!runner)
        {
            var go = new GameObject("Hit Stop") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            runner = go.AddComponent<HitStopRunner>();
        }
        runner.Stop(seconds, slowScale);
    }

    class HitStopRunner : MonoBehaviour
    {
        float until;
        bool running;

        public void Stop(float seconds, float scale)
        {
            until = Mathf.Max(until, Time.unscaledTime + seconds);
            if (running) return;
            StartCoroutine(Run(scale));
        }

        IEnumerator Run(float scale)
        {
            running = true;
            Time.timeScale = scale;
            while (Time.unscaledTime < until) yield return null;
            if (Mathf.Approximately(Time.timeScale, scale)) Time.timeScale = 1f;
            running = false;
        }
    }

    // ------------------------------------------------------------------ slash arc
    /// <summary>
    /// A bright crescent that sweeps around 'centre' in the plane given by 'rotation' (forward = middle of the arc,
    /// up = the arc's axis). 'clockwise' picks which way it sweeps. Fades out over 'duration'.
    /// </summary>
    public static void Slash(Vector3 centre, Quaternion rotation, float radius, float arcDegrees, float width, Color color,
                             float duration = 0.22f, bool clockwise = true)
    {
        var go = new GameObject("Slash Arc");
        go.transform.SetPositionAndRotation(centre, rotation);
        var arc = go.AddComponent<SlashArc>();
        arc.Init(radius, arcDegrees, width, color, duration, clockwise);
    }

    /// <summary>A quick bright flash + sparks where a hit lands.</summary>
    public static void Impact(Vector3 at, Color color, float size = 0.6f)
    {
        var go = FxUtil.Shape(PrimitiveType.Sphere, "Impact Flash", null, Material(Color.white));
        go.transform.position = at;
        go.AddComponent<FlashFade>().Init(size, 0.12f);
        PlaceholderSparkle.Spawn(at, Vector3.one * size, Color.white, color, 18);
    }

    static Material spriteMat;
    /// <summary>A transparent, vertex-coloured material (one per effect, so each can fade on its own).</summary>
    public static Material Material(Color c)
    {
        if (!spriteMat) spriteMat = new Material(Shader.Find("Sprites/Default")) { name = "Sword FX (generated)" };
        var m = new Material(spriteMat) { color = c };
        return m;
    }

    /// <summary>A glowing trail that follows the sword tip. Switch it on/off with trail.emitting.</summary>
    public static TrailRenderer AddTrail(Transform tip, Color color, float width)
    {
        var go = new GameObject("Sword Trail");
        go.transform.SetParent(tip, false);
        var tr = go.AddComponent<TrailRenderer>();
        tr.time = 0.16f;
        tr.minVertexDistance = 0.03f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(1f, 0f));
        tr.sharedMaterial = Material(Color.white);
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.alignment = LineAlignment.View;
        SetTrailColor(tr, color);
        tr.emitting = false;
        return tr;
    }

    public static void SetTrailColor(TrailRenderer tr, Color c)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(c, 0.35f), new GradientColorKey(c, 1f) },
                  new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
        tr.colorGradient = g;
    }

    // ------------------------------------------------------------------ pieces
    [AddComponentMenu("")]
    class SlashArc : MonoBehaviour
    {
        const int Segs = 28;
        float radius, arc, width, duration, age;
        bool clockwise;
        Color color;
        Mesh mesh;
        Material mat;
        readonly Vector3[] verts = new Vector3[(Segs + 1) * 2];
        readonly Color[] cols = new Color[(Segs + 1) * 2];

        public void Init(float r, float arcDeg, float w, Color c, float dur, bool cw)
        {
            radius = r; arc = arcDeg; width = w; color = c; duration = dur; clockwise = cw;
            mesh = new Mesh { name = "Slash Arc" };
            var tris = new int[Segs * 6];
            for (int i = 0; i < Segs; i++)
            {
                int a = i * 2;
                tris[i * 6] = a; tris[i * 6 + 1] = a + 2; tris[i * 6 + 2] = a + 1;
                tris[i * 6 + 3] = a + 1; tris[i * 6 + 4] = a + 2; tris[i * 6 + 5] = a + 3;
            }
            Rebuild(0f);
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = gameObject.AddComponent<MeshRenderer>();
            mat = SwordFx.Material(Color.white);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // the crescent: thick in the middle, tapering to points at both ends; it "draws" itself along the swing
        void Rebuild(float t)
        {
            float reveal = Mathf.Clamp01(t / 0.35f);                 // the blade sweeps through in the first third
            float fade = 1f - Mathf.Clamp01((t - 0.3f) / 0.7f);
            float grow = 1f + 0.12f * t;
            for (int i = 0; i <= Segs; i++)
            {
                float f = i / (float)Segs;                             // 0..1 along the arc, in swing order
                float a = Mathf.Lerp(-arc * 0.5f, arc * 0.5f, clockwise ? f : 1f - f) * Mathf.Deg2Rad;
                float thick = width * Mathf.Sin(f * Mathf.PI) * (0.4f + 0.6f * f);   // fattest near the leading edge
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                verts[i * 2] = dir * (radius * grow);
                verts[i * 2 + 1] = dir * (radius * grow - thick);
                float shown = f <= reveal ? 1f : 0f;
                float trailFade = Mathf.Clamp01(1f - (reveal - f) * 1.6f); // the older part of the arc is dimmer
                Color c = Color.Lerp(color, Color.white, 0.5f * trailFade);
                c.a = shown * fade * Mathf.Lerp(0.25f, 1f, trailFade);
                cols[i * 2] = c;
                c.a *= 0.35f;
                cols[i * 2 + 1] = c;
            }
            mesh.vertices = verts;
            mesh.colors = cols;
        }

        private void Update()
        {
            age += Time.deltaTime;
            float t = age / duration;
            if (t >= 1f) { Destroy(gameObject); return; }
            Rebuild(t);
        }

        private void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (mat) Destroy(mat);
        }
    }

    [AddComponentMenu("")]
    class FlashFade : MonoBehaviour
    {
        float size, life, age;
        Material mat;

        public void Init(float s, float l)
        {
            size = s; life = l;
            mat = GetComponent<MeshRenderer>().sharedMaterial;
            transform.localScale = Vector3.one * size * 0.3f;
        }

        private void Update()
        {
            age += Time.unscaledDeltaTime;          // still pops during hit-stop
            float t = age / life;
            if (t >= 1f) { Destroy(mat); Destroy(gameObject); return; }
            transform.localScale = Vector3.one * size * Mathf.Lerp(0.3f, 1.2f, t);
            mat.color = new Color(1f, 1f, 1f, 1f - t);
        }
    }
}
