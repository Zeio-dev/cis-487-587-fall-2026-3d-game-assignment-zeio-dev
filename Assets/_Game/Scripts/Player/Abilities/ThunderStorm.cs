using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Thunder ability: a dark storm cloud gathers over the player and lightning rains down inside a ring.
/// Every pulse, each enemy inside the ring is struck and electrocuted. Follows the player; cleans itself up.
/// The ultimate version is the same storm blown up to cover the whole room at 3x damage.
/// </summary>
[AddComponentMenu("")]
public class ThunderStorm : MonoBehaviour
{
    Transform follow;
    GameObject owner;
    float radius, duration, pulse, damage, cloudHeight, age, nextPulse, nextBolt;
    Color color;
    bool huge;
    Transform cloud;
    readonly List<Renderer> puffs = new List<Renderer>();
    LineRenderer ring;
    Light glow;
    Material cloudMat;

    public static ThunderStorm Spawn(Transform follow, float radius, float duration, float pulse, float damage, Color color, GameObject owner, bool huge)
    {
        var go = new GameObject(huge ? "Thunder Storm (Ultimate)" : "Thunder Storm");
        go.transform.position = follow.position;
        var s = go.AddComponent<ThunderStorm>();
        s.follow = follow; s.owner = owner; s.radius = radius; s.duration = duration; s.pulse = pulse;
        s.damage = damage; s.color = color; s.huge = huge;
        s.cloudHeight = huge ? 11f : 6.5f;
        s.nextPulse = Time.time + 0.35f;           // the first strike lands as the cloud forms
        s.Build();
        return s;
    }

    void Build()
    {
        cloudMat = new Material(FxUtil.Unlit(new Color(0.12f, 0.13f, 0.2f, 0.85f), transparent: true));
        cloud = new GameObject("Cloud").transform;
        cloud.SetParent(transform, false);
        cloud.localPosition = Vector3.up * cloudHeight;
        int count = huge ? 60 : 16;
        float spread = huge ? radius * 0.9f : radius * 0.85f;
        for (int i = 0; i < count; i++)
        {
            var p = FxUtil.Shape(PrimitiveType.Sphere, "Puff", cloud, cloudMat);
            Vector2 d = Random.insideUnitCircle * spread;
            float s = huge ? Random.Range(4f, 8f) : Random.Range(2f, 3.8f);
            p.transform.localPosition = new Vector3(d.x, Random.Range(-0.4f, 0.5f), d.y);
            p.transform.localScale = new Vector3(s, s * 0.45f, s);
            puffs.Add(p.GetComponent<Renderer>());
        }
        ring = Lightning.NewLine(transform, huge ? 0.25f : 0.1f, 64);
        ring.loop = true;
        ring.useWorldSpace = false;
        glow = FxUtil.PointLight(transform, color, radius * 1.6f, 0f);
        glow.transform.localPosition = Vector3.up * (cloudHeight - 1f);
        CameraShake.Shake(huge ? 0.35f : 0.15f, 0.4f);
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= duration) { Destroy(gameObject); return; }
        if (follow) transform.position = EnemyFinder.Ground(follow.position, 1.5f, 6f);

        // the cloud grows in, churns, and shrinks away at the end
        float grow = Mathf.Clamp01(age / 0.35f) * Mathf.Clamp01((duration - age) / 0.4f);
        cloud.localScale = new Vector3(grow, 1f, grow);
        cloud.Rotate(0f, 25f * Time.deltaTime, 0f);
        cloudMat.color = new Color(0.12f, 0.13f, 0.2f, 0.85f * grow);
        if (cloudMat.HasProperty("_BaseColor")) cloudMat.SetColor("_BaseColor", cloudMat.color);

        // the ring on the ground marks the storm's reach
        for (int i = 0; i < ring.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / ring.positionCount + Time.time * 0.8f;
            float r = radius * grow * (i % 8 < 4 ? 1f : 0.97f);
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0.08f, Mathf.Sin(a) * r));
        }
        Lightning.SetColor(ring, color, 0.8f * grow);
        if (glow) glow.intensity = Mathf.MoveTowards(glow.intensity, 1.5f * grow, Time.deltaTime * 30f);

        // random strikes for the look
        if (Time.time >= nextBolt && grow > 0.3f)
        {
            nextBolt = Time.time + (huge ? 0.05f : 0.14f);
            Vector2 d = Random.insideUnitCircle * radius;
            Vector3 ground = EnemyFinder.Ground(transform.position + new Vector3(d.x, 0f, d.y), 3f, 10f);
            Lightning.FromSky(ground, color, cloudHeight, huge ? 0.16f : 0.1f, flash: Random.value < 0.3f);
            if (glow) glow.intensity = 6f;
        }

        if (Time.time >= nextPulse) { nextPulse = Time.time + pulse; Pulse(); }
    }

    // every enemy inside gets hit by its own bolt
    void Pulse()
    {
        bool any = false;
        foreach (var h in EnemyFinder.InRadius(transform.position, radius))
        {
            Vector3 c = EnemyFinder.Centre(h);
            Vector3 flat = c - transform.position; flat.y = 0f;
            if (flat.magnitude > radius + 0.5f) continue;
            any = true;
            Lightning.Strike(c + new Vector3(Random.Range(-1.5f, 1.5f), cloudHeight, Random.Range(-1.5f, 1.5f)), c, color, huge ? 0.2f : 0.14f, 0.3f, 3);
            ArcCrackle.Add(h.transform, c - h.transform.position, 0.6f, color, pulse * 0.8f, 3);
            PlaceholderSparkle.Spawn(c, Vector3.one * 1.2f, color, Color.white, 14);
            Vector3 push = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.zero;
            h.TakeHit(new HitInfo { damage = damage, poiseDamage = damage, knockback = push * 2f, point = c, source = owner });
        }
        if (any) CameraShake.Shake(huge ? 0.18f : 0.08f, 0.15f);
    }

    private void OnDestroy() { if (cloudMat) Destroy(cloudMat); }
}
