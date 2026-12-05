using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Abyss Drake's ward: glowing violet panels that spin around it, inside a faint dome. While it's up the drake
/// takes NO damage (hits just spark off it). It goes up for 5 seconds each time the drake's health drops past one of
/// the trigger percents: every other multiple of 7 = the odd ones, 91% 77% 63% 49% 35% 21% 7%.
/// Each trigger works once per fight (they re-arm when the drake is healed back to full, e.g. after the player dies).
/// Added automatically by the Abyss Drake AI.
/// </summary>
[AddComponentMenu("Enemies/Abyss Drake Shield")]
public class AbyssDrakeShield : MonoBehaviour
{
    [Tooltip("Health percents that raise the shield as the drake drops past them.")]
    public List<int> triggerPercents = new List<int> { 91, 77, 63, 49, 35, 21, 7 };
    [Min(0.1f)] public float shieldSeconds = 5f;

    [Header("Look")]
    public Color color = new Color(0.6f, 0.3f, 1f);
    [Range(3, 12)] public int panels = 6;
    [Tooltip("Degrees per second the panels circle the drake.")]
    public float spinSpeed = 110f;

    public bool Active => Time.time < activeUntil;
    public float TimeLeft => Mathf.Max(0f, activeUntil - Time.time);

    Health health;
    float activeUntil = -1f, lastFraction = 1f, appear;
    readonly HashSet<int> used = new HashSet<int>();
    Transform rig, dome;
    readonly List<Transform> plates = new List<Transform>();
    Light glow;
    float radius = 4f, height = 4f, centreY = 2f;

    private void Start()
    {
        health = GetComponent<Health>();
        if (!health) { enabled = false; return; }
        var previous = health.Blocker;
        health.Blocker = hit => Block(hit) || (previous != null && previous(hit));
        health.Damaged += _ => CheckTriggers();
        lastFraction = health.Normalized;
        Build();
    }

    bool Block(HitInfo hit)
    {
        if (!Active) return false;
        Vector3 at = hit.point != Vector3.zero ? hit.point : transform.position + Vector3.up * centreY;
        PlaceholderSparkle.Spawn(at, Vector3.one * 0.7f, color, Color.white, 14);
        appear = Mathf.Max(appear, 1.25f);                 // the panels flash where they're hit
        return true;
    }

    void CheckTriggers()
    {
        float now = health.Normalized;
        bool raise = false;
        foreach (int p in triggerPercents)
        {
            float t = p / 100f;
            if (!used.Contains(p) && lastFraction > t && now <= t) { used.Add(p); raise = true; }
        }
        lastFraction = now;
        if (raise && !health.IsDead) Raise();
    }

    /// <summary>Puts the shield up now (for the set seconds).</summary>
    public void Raise()
    {
        activeUntil = Time.time + shieldSeconds;
        MeasureBody();
        rig.gameObject.SetActive(true);
        PlaceholderSparkle.Spawn(transform.position + Vector3.up * centreY, new Vector3(radius * 2f, height, radius * 2f), color, Color.white, 150);
        ShockwaveRing.Spawn(transform.position + Vector3.up * 0.05f, radius + 2f, color, 0.6f);
        CameraShake.Shake(0.2f, 0.4f);
    }

    void End()
    {
        activeUntil = -1f;
        if (rig && rig.gameObject.activeSelf)
        {
            PlaceholderSparkle.Spawn(transform.position + Vector3.up * centreY, new Vector3(radius * 2f, height, radius * 2f), color, Color.white, 80);
            rig.gameObject.SetActive(false);
        }
    }

    void MeasureBody()
    {
        bool any = false; Bounds b = new Bounds(transform.position + Vector3.up * 2f, Vector3.one * 4f);
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || (rig && r.transform.IsChildOf(rig))) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        float s = Mathf.Max(0.05f, transform.lossyScale.y);
        radius = Mathf.Max(b.extents.x, b.extents.z) * 0.8f + 1f;
        height = b.size.y;
        centreY = (b.center.y - transform.position.y) / s;
        if (rig)
        {
            rig.localPosition = Vector3.up * centreY;
            float ls = 1f / s;
            for (int i = 0; i < plates.Count; i++)
                plates[i].localScale = new Vector3(radius * 0.95f, height * 0.75f, 0.12f) * ls;
            dome.localScale = new Vector3(radius * 2.1f, height * 1.15f, radius * 2.1f) * ls;
        }
    }

    void Build()
    {
        rig = new GameObject("Shield").transform;
        rig.SetParent(transform, false);
        var plateMat = FxUtil.Unlit(new Color(color.r, color.g, color.b, 0.4f), true);
        var domeMat = FxUtil.Unlit(new Color(color.r, color.g, color.b, 0.1f), true);
        dome = FxUtil.Shape(PrimitiveType.Sphere, "Dome", rig, domeMat).transform;
        for (int i = 0; i < panels; i++)
            plates.Add(FxUtil.Shape(PrimitiveType.Cube, "Panel", rig, plateMat).transform);
        glow = FxUtil.PointLight(rig, color, 10f, 3f);
        MeasureBody();
        rig.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!health) return;
        if (health.IsDead) { if (Active || (rig && rig.gameObject.activeSelf)) End(); return; }
        if (health.Normalized >= 0.999f && lastFraction < 0.999f) { used.Clear(); End(); }   // healed back to full: re-arm
        if (health.Normalized > lastFraction) lastFraction = health.Normalized;
        if (!Active && rig && rig.gameObject.activeSelf) End();
    }

    private void LateUpdate()
    {
        if (!rig || !rig.gameObject.activeSelf) return;
        // spin on its own, whatever way the drake is turning
        float t = Time.time;
        rig.SetPositionAndRotation(transform.position + Vector3.up * centreY * transform.lossyScale.y, Quaternion.Euler(0f, t * spinSpeed, 0f));
        float s = 1f / Mathf.Max(0.05f, transform.lossyScale.y);
        for (int i = 0; i < plates.Count; i++)
        {
            float a = i * Mathf.PI * 2f / plates.Count;
            var p = plates[i];
            p.localPosition = new Vector3(Mathf.Sin(a), 0.12f * Mathf.Sin(t * 2f + i), Mathf.Cos(a)) * radius * s;
            p.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)));
        }
        // flashes when hit, fades in its last second
        appear = Mathf.MoveTowards(appear, 1f, Time.deltaTime * 2f);
        float fade = Mathf.Clamp01(TimeLeft / 0.6f);
        float flicker = TimeLeft < 1.2f ? (Mathf.Sin(t * 30f) > 0f ? 1f : 0.4f) : 1f;     // about to drop: it flickers
        glow.intensity = 3f * appear * fade * flicker;
        float scale = 0.85f + 0.15f * appear;
        foreach (var p in plates) p.localScale = new Vector3(radius * 0.95f, height * 0.75f, 0.12f) * s * scale * Mathf.Lerp(0.6f, 1f, fade) * (flicker < 1f ? 0.97f : 1f);
    }
}
