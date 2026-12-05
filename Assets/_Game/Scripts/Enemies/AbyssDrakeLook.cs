using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Abyss Drake's look in the dark arena: a glossy black body with a faint violet sheen and dark smoke curling
/// off it ("glowing black"), its red trim and blades smouldering, and blazing red eyes that light up its face.
/// Works on the Maya model by material name (M_Eye = eyes, M_Red / M_Crystal / M_Claw = trim, the rest = body).
/// Added automatically by Boss Arena Lock (or Add Component > Enemies > Abyss Drake Look).
/// </summary>
[AddComponentMenu("Enemies/Abyss Drake Look")]
public class AbyssDrakeLook : MonoBehaviour
{
    [Header("Body")]
    public Color bodyColor = new Color(0.015f, 0.012f, 0.02f);
    [Tooltip("The faint glow on the black hide (keep it very dark).")]
    public Color bodySheen = new Color(0.07f, 0.01f, 0.11f);
    [Range(0f, 1f)] public float bodySmoothness = 0.75f;
    [Tooltip("Dark smoke rising off the body.")]
    public bool darkAura = true;
    public Color auraColor = new Color(0.12f, 0.02f, 0.18f);
    [Tooltip("A dim violet light under the drake so its black shape stands out against the dark.")]
    [Min(0f)] public float auraLightIntensity = 1.2f;

    [Header("Trim / blades")]
    public Color trimColor = new Color(0.7f, 0.03f, 0.07f);
    [Min(0f)] public float trimGlow = 1.2f;

    [Header("Eyes")]
    public Color eyeColor = new Color(1f, 0.06f, 0.03f);
    [Tooltip("How hard the eyes glow (HDR: above 1 blooms if the camera has Bloom).")]
    [Min(0f)] public float eyeGlow = 10f;
    [Tooltip("Small red lights at the eyes that light up the face.")]
    [Min(0f)] public float eyeLightIntensity = 3f;
    [Min(0.1f)] public float eyeLightRange = 3f;

    readonly List<Light> eyeLights = new List<Light>();
    Light auraLight;
    Bounds body;
    bool applied;

    public static AbyssDrakeLook Apply(GameObject drake)
    {
        if (!drake.TryGetComponent(out AbyssDrakeLook look)) look = drake.AddComponent<AbyssDrakeLook>();
        look.ApplyNow();
        return look;
    }

    private void Start() => ApplyNow();

    public void ApplyNow()
    {
        if (applied) return;
        applied = true;

        var bodyMat = Make("Abyss Drake Body", bodyColor, bodySheen, bodySmoothness);
        var trimMat = Make("Abyss Drake Trim", trimColor * 0.6f, trimColor * trimGlow, 0.5f);
        var eyeMat = Make("Abyss Drake Eyes", eyeColor, eyeColor * eyeGlow, 0.9f);

        var eyeRenderers = new List<Renderer>();
        bool anyBounds = false;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            var mats = r.sharedMaterials;
            bool eye = false;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = (mats[i] ? mats[i].name : "").ToLowerInvariant();
                if (n.Contains("eye")) { mats[i] = eyeMat; eye = true; }
                else if (n.Contains("red") || n.Contains("crystal") || n.Contains("claw")) mats[i] = trimMat;
                else mats[i] = bodyMat;
            }
            r.sharedMaterials = mats;
            if (eye || r.name.ToLowerInvariant().Contains("eye")) eyeRenderers.Add(r);
            if (!anyBounds) { body = r.bounds; anyBounds = true; } else body.Encapsulate(r.bounds);
        }
        if (!anyBounds) body = new Bounds(transform.position + Vector3.up * 2f, Vector3.one * 3f);

        // eye lights: on each eye mesh, or (if the eyes share a mesh with the head) in front of the head
        foreach (var r in eyeRenderers)
            if (r.bounds.size.magnitude < body.size.magnitude * 0.2f) AddEyeLight(r.bounds.center, r.transform);
        if (eyeLights.Count == 0)
        {
            Transform head = FindDeep(transform, "Head");
            if (head) AddEyeLight(head.position + transform.forward * 0.3f * Mathf.Max(1f, body.size.y / 5f), head);
        }

        auraLight = FxUtil.PointLight(transform, auraColor, Mathf.Max(body.size.x, body.size.z) * 0.9f, auraLightIntensity);
        auraLight.transform.position = new Vector3(body.center.x, body.min.y + 0.4f, body.center.z);
        auraLight.name = "Dark Aura Light";
        if (darkAura) BuildSmoke();
    }

    // one looping emitter of soft black-violet smoke (alpha blended, so it darkens instead of glowing)
    void BuildSmoke()
    {
        var go = new GameObject("Dark Aura Smoke");
        go.transform.SetParent(transform, false);
        go.transform.position = body.center;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
        float s = Mathf.Max(0.4f, body.size.y * 0.15f);
        main.startSize = new ParticleSystem.MinMaxCurve(s * 0.6f, s * 1.4f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0f, 0f, 0f, 0.55f), new Color(auraColor.r, auraColor.g, auraColor.b, 0.45f));
        main.gravityModifier = -0.08f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 300;

        var emission = ps.emission;
        emission.rateOverTime = 45f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = Vector3.Scale(body.size, new Vector3(0.7f, 0.7f, 0.7f));

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.5f));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col.color = fade;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = SmokeMaterial();
        ps.Play();
    }

    static Material smokeMat;
    static Material SmokeMaterial()
    {
        if (smokeMat) return smokeMat;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();
        smokeMat = new Material(Shader.Find("Sprites/Default")) { name = "Abyss Smoke", mainTexture = tex };
        return smokeMat;
    }

    void AddEyeLight(Vector3 at, Transform follow)
    {
        var l = FxUtil.PointLight(follow, eyeColor, eyeLightRange, eyeLightIntensity);
        l.transform.position = at;
        l.name = "Eye Glow";
        eyeLights.Add(l);
    }

    static Material Make(string name, Color baseColor, Color emission, float smooth)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        var m = new Material(shader) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
        m.color = baseColor;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.2f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
        return m;
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>())
            if (t.name == name || t.name.EndsWith(":" + name) || t.name.EndsWith("_" + name)) return t;
        return null;
    }

    private void Update()
    {
        // the eyes smoulder and the aura breathes
        float t = Time.time;
        for (int i = 0; i < eyeLights.Count; i++)
            if (eyeLights[i]) eyeLights[i].intensity = eyeLightIntensity * (0.8f + 0.35f * Mathf.PerlinNoise(t * 3f, i * 7.1f));
        if (auraLight) auraLight.intensity = auraLightIntensity * (0.8f + 0.2f * Mathf.Sin(t * 1.3f));
    }
}
