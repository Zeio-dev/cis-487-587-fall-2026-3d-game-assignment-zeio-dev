using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Makes the boss arena dark: while the player is inside Room_05_BossArena, the sun, the ambient light and the sky
/// fade almost to black, leaving only the braziers' lights and a faint pulsing glow from the magic circle
/// (its rune lines glow and a dim light sits over it). Leaving the arena fades everything back.
/// Added automatically by Boss Arena Lock (or Add Component > Level > Arena Darkness).
/// </summary>
[AddComponentMenu("Level/Arena Darkness")]
public class ArenaDarkness : MonoBehaviour
{
    [Tooltip("The arena floor. Empty = the object named below.")]
    public Transform arenaFloor;
    public string arenaFloorName = "Room_05_BossArena_Floor";

    [Header("Darkness")]
    [Tooltip("How dark it gets inside (1 = pitch black apart from lights).")]
    [Range(0f, 1f)] public float darkness = 0.95f;
    [Min(0.05f)] public float fadeSeconds = 1.5f;

    [Header("Magic circle")]
    [Tooltip("Materials on the arena floor whose name contains this glow faintly in the dark.")]
    public string runeMaterialName = "Rune";
    public Color runeColor = new Color(1f, 0.15f, 0.1f);
    [Tooltip("Strength of the rune lines' glow (faint = below 1).")]
    [Min(0f)] public float runeGlow = 0.7f;
    [Tooltip("A dim light over the circle so the floor around it is just visible.")]
    [Min(0f)] public float circleLightIntensity = 1.5f;
    [Min(1f)] public float circleLightRange = 11f;
    [Tooltip("Slow breathing of the glow (0 = steady).")]
    [Range(0f, 1f)] public float pulse = 0.3f;

    public bool PlayerInside { get; private set; }

    Transform player;
    Vector3 centre;
    float radius, top, bottom, d = -1f;
    readonly List<Light> suns = new List<Light>();
    readonly List<float> sunBase = new List<float>();
    SphericalHarmonicsL2 baseProbe;
    float baseReflection;
    Material baseSky, darkSky;
    float baseExposure = 1f;
    readonly List<Material> runes = new List<Material>();
    Light circleLight;
    bool ready;

    private void Start()
    {
        if (!arenaFloor) { var g = GameObject.Find(arenaFloorName); if (g) arenaFloor = g.transform; }
        if (!arenaFloor) { enabled = false; return; }

        Bounds b = arenaFloor.TryGetComponent(out Collider c) ? c.bounds
                 : arenaFloor.TryGetComponent(out Renderer r0) ? r0.bounds : new Bounds(arenaFloor.position, Vector3.one * 34f);
        centre = b.center;
        radius = Mathf.Max(b.extents.x, b.extents.z);
        bottom = b.min.y - 2f;
        top = b.max.y + 12f;

        foreach (var l in FindObjectsByType<Light>())
            if (l.type == LightType.Directional) { suns.Add(l); sunBase.Add(l.intensity); }
        baseProbe = RenderSettings.ambientProbe;
        baseReflection = RenderSettings.reflectionIntensity;
        baseSky = RenderSettings.skybox;
        if (baseSky && baseSky.HasProperty("_Exposure"))
        {
            darkSky = new Material(baseSky) { name = baseSky.name + " (dark)" };
            baseExposure = baseSky.GetFloat("_Exposure");
        }

        // the circle's rune lines: own copies of the materials so the glow can change
        if (arenaFloor.TryGetComponent(out Renderer fr))
        {
            var mats = fr.materials;
            foreach (var m in mats)
                if (m && m.name.Contains(runeMaterialName))
                {
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    runes.Add(m);
                }
        }
        circleLight = FxUtil.PointLight(transform, runeColor, circleLightRange, 0f);
        circleLight.transform.position = new Vector3(centre.x, b.max.y + 1.2f, centre.z);
        circleLight.name = "Magic Circle Glow";
        ready = true;
        Apply(0f);
    }

    private void Update()
    {
        if (!ready) return;
        if (!player) { var p = HudUtil.FindPlayer(); if (p) player = p.transform; else return; }
        Vector3 pos = player.position;
        Vector2 flat = new Vector2(pos.x - centre.x, pos.z - centre.z);
        PlayerInside = flat.magnitude < radius + 0.5f && pos.y > bottom && pos.y < top;

        float target = PlayerInside ? 1f : 0f;
        float next = Mathf.MoveTowards(Mathf.Max(d, 0f), target, Time.deltaTime / fadeSeconds);
        float breathe = 1f + pulse * Mathf.Sin(Time.time * 1.6f);
        if (!Mathf.Approximately(next, d) || next > 0f) Apply(next, breathe);
    }

    void Apply(float amount, float breathe = 1f)
    {
        d = amount;
        float keep = 1f - darkness * d;
        for (int i = 0; i < suns.Count; i++) if (suns[i]) suns[i].intensity = sunBase[i] * keep;
        RenderSettings.ambientProbe = baseProbe * keep;
        RenderSettings.reflectionIntensity = baseReflection * keep;
        if (darkSky)
        {
            darkSky.SetFloat("_Exposure", baseExposure * keep);
            RenderSettings.skybox = d > 0f ? darkSky : baseSky;
        }
        foreach (var m in runes)
            if (m && m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", runeColor * (runeGlow * d * breathe));
        if (circleLight) circleLight.intensity = circleLightIntensity * d * breathe;
    }

    private void OnDisable() { if (ready) Apply(0f); }

    private void OnDestroy()
    {
        if (ready) Apply(0f);
        if (darkSky) Destroy(darkSky);
    }
}
