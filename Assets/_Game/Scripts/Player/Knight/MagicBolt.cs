using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The knight's fireball (or any magic orb): flies straight, damages the first enemy it touches
/// (a fully charged / giant one explodes and hits everything around it), and pops on walls.
/// Can set enemies on fire (SetBurn). Built in code; cleans itself up.
/// Also used (without moving) as the orb that grows in the knight's hand while charging.
/// </summary>
[AddComponentMenu("")]   // made by Knight Combat
public class MagicBolt : MonoBehaviour
{
    /// <summary>Fireball look: flickering flames and a smoky trail.</summary>
    [HideInInspector] public bool fire;

    Vector3 velocity;
    float damage, knockback, radius, burstRadius, life, burnChance, burnDps, burnSeconds, nextFlame, baseGlow = 2f;
    GameObject owner;
    Color color;
    bool flying;
    Light glow;
    readonly Collider[] overlap = new Collider[48];

    /// <summary>A glowing orb (not moving yet). Scale it with SetSize.</summary>
    public static MagicBolt CreateOrb(Vector3 pos, Color color)
    {
        Color bright = color * 2.2f; bright.a = 1f;
        var go = FxUtil.Shape(PrimitiveType.Sphere, "Magic Orb", null, FxUtil.Unlit(bright));
        go.transform.position = pos;
        // a hot core inside
        var core = FxUtil.Shape(PrimitiveType.Sphere, "Core", go.transform, FxUtil.Unlit(new Color(1f, 0.95f, 0.7f)));
        core.transform.localScale = Vector3.one * 0.6f;
        var b = go.AddComponent<MagicBolt>();
        b.color = color;
        b.glow = go.AddComponent<Light>();
        b.glow.type = LightType.Point; b.glow.color = color; b.glow.range = 4f; b.glow.intensity = 2f; b.glow.shadows = LightShadows.None;
        return b;
    }

    public void SetSize(float diameter)
    {
        transform.localScale = Vector3.one * diameter;
        baseGlow = 1.5f + diameter * 4f;
        if (glow) { glow.range = 2f + diameter * 6f; glow.intensity = baseGlow; }
    }

    /// <summary>Chance (0-1) to set what it hits on fire, burning for dps x seconds.</summary>
    public void SetBurn(float chance, float dps, float seconds)
    {
        burnChance = chance; burnDps = dps; burnSeconds = seconds;
    }

    /// <summary>Called when it bursts: (the enemy it hit directly or null, where it burst).</summary>
    public System.Action<Health, Vector3> onExplode;

    Health homeTarget;
    Vector3 homeOffset;
    float homeTurn;

    /// <summary>Curves toward this enemy (aiming at its position + offset) by up to turnDegreesPerSecond.</summary>
    public void SetHoming(Health target, Vector3 offset, float turnDegreesPerSecond)
    {
        homeTarget = target; homeOffset = offset; homeTurn = turnDegreesPerSecond;
    }

    /// <summary>Launches this orb as a shot.</summary>
    public void Fire(Vector3 dir, float speed, float dmg, float push, float hitRadius, float burst, float lifetime, GameObject from)
    {
        transform.SetParent(null, true);
        velocity = dir.normalized * speed;
        damage = dmg; knockback = push; radius = hitRadius; burstRadius = burst; life = lifetime; owner = from;
        flying = true;
        var trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = fire ? 0.35f : 0.25f;
        trail.startWidth = transform.localScale.x * 0.9f;
        trail.endWidth = 0f;
        trail.sharedMaterial = GetComponent<MeshRenderer>().sharedMaterial;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void Update()
    {
        if (fire && glow) glow.intensity = baseGlow * (0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 15f, 0f));   // flicker
        if (!flying) return;
        float dt = Time.deltaTime;
        if (homeTarget && !homeTarget.IsDead && homeTurn > 0f)
        {
            Vector3 want = homeTarget.transform.position + homeOffset - transform.position;
            if (want.sqrMagnitude > 0.01f)
                velocity = Vector3.RotateTowards(velocity, want.normalized * velocity.magnitude, homeTurn * Mathf.Deg2Rad * dt, 0f);
        }
        Vector3 pos = transform.position, step = velocity * dt;

        if (fire && Time.time >= nextFlame)
        {
            nextFlame = Time.time + 0.04f;
            PlaceholderSparkle.Spawn(pos, Vector3.one * transform.localScale.x, color, new Color(1f, 0.85f, 0.3f), 2);
        }

        // enemy hit?
        var target = FindEnemy(pos, radius + step.magnitude * 0.5f);
        if (target) { Explode(target); return; }

        // wall?
        if (Physics.SphereCast(pos, radius * 0.5f, velocity.normalized, out RaycastHit hit, step.magnitude, ~0, QueryTriggerInteraction.Ignore)
            && !(owner && hit.collider.transform.IsChildOf(owner.transform)) && !hit.collider.GetComponentInParent<Health>())
        {
            transform.position = hit.point;
            Explode(null);
            return;
        }

        transform.position = pos + step;
        life -= dt;
        if (life <= 0f) Explode(null);
    }

    Health FindEnemy(Vector3 at, float r)
    {
        int n = Physics.OverlapSphereNonAlloc(at, r, overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = overlap[i].GetComponentInParent<Health>();
            if (h && !h.IsDead && !h.friendly && (!owner || !h.transform.IsChildOf(owner.transform))) return h;
        }
        return null;
    }

    void Explode(Health direct)
    {
        flying = false;
        var done = new HashSet<Health>();
        if (direct) Hit(direct, done);
        if (burstRadius > 0f)
        {
            int n = Physics.OverlapSphereNonAlloc(transform.position, burstRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = overlap[i].GetComponentInParent<Health>();
                if (h && !h.friendly && (!owner || !h.transform.IsChildOf(owner.transform))) Hit(h, done);
            }
        }
        onExplode?.Invoke(direct, transform.position);
        float size = Mathf.Max(transform.localScale.x, 0.3f);
        Vector3 area = Vector3.one * (burstRadius > 0f ? burstRadius : size * 2f);
        PlaceholderSparkle.Spawn(transform.position, area, color, Color.white, burstRadius > 0f ? 120 : 40);
        if (fire && burstRadius > 0f)
        {
            PlaceholderSparkle.Spawn(transform.position, area * 0.7f, new Color(1f, 0.85f, 0.3f), new Color(0.35f, 0.3f, 0.28f), 80);
            ShockwaveRing.Spawn(transform.position + Vector3.down * Mathf.Min(size, 1f), burstRadius, color, 0.4f);
        }
        if (burstRadius > 0f) CameraShake.Shake(Mathf.Clamp(burstRadius * 0.06f, 0.1f, 0.4f), 0.25f + burstRadius * 0.03f);
        Destroy(gameObject);
    }

    void Hit(Health h, HashSet<Health> done)
    {
        if (!done.Add(h) || h.IsDead) return;
        Vector3 push = h.transform.position - transform.position; push.y = 0f;
        if (push.sqrMagnitude < 0.01f) push = velocity; push.y = 0f;
        h.TakeHit(new HitInfo { damage = damage, knockback = push.normalized * knockback, point = transform.position, source = owner });
        if (burnChance > 0f && Random.value < burnChance) EnemyStatus.Burn(h, burnDps, burnSeconds, owner);
    }
}
