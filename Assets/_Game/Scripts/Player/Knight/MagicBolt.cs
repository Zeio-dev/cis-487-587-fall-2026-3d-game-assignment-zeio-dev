using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The knight's charged magic shot: a glowing orb that flies straight, damages the first enemy it touches
/// (a fully charged one bursts and hits everything around it), and pops on walls. Built in code; cleans itself up.
/// Also used (without moving) as the orb that grows in the knight's hand while charging.
/// </summary>
[AddComponentMenu("")]   // made by Knight Combat
public class MagicBolt : MonoBehaviour
{
    Vector3 velocity;
    float damage, knockback, radius, burstRadius, life;
    GameObject owner;
    Color color;
    bool flying;
    static Material glowMat;
    readonly Collider[] overlap = new Collider[32];

    /// <summary>A glowing orb (not moving yet). Scale it with SetSize.</summary>
    public static MagicBolt CreateOrb(Vector3 pos, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Magic Orb";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = pos;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = Glow(color);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point; light.color = color; light.range = 4f; light.intensity = 2f; light.shadows = LightShadows.None;
        var b = go.AddComponent<MagicBolt>();
        b.color = color;
        return b;
    }

    public void SetSize(float diameter)
    {
        transform.localScale = Vector3.one * diameter;
        var l = GetComponent<Light>();
        if (l) { l.range = 2f + diameter * 6f; l.intensity = 1.5f + diameter * 4f; }
    }

    /// <summary>Launches this orb as a shot.</summary>
    public void Fire(Vector3 dir, float speed, float dmg, float push, float hitRadius, float burst, float lifetime, GameObject from)
    {
        transform.SetParent(null, true);
        velocity = dir.normalized * speed;
        damage = dmg; knockback = push; radius = hitRadius; burstRadius = burst; life = lifetime; owner = from;
        flying = true;
        var trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.25f;
        trail.startWidth = transform.localScale.x * 0.9f;
        trail.endWidth = 0f;
        trail.sharedMaterial = GetComponent<MeshRenderer>().sharedMaterial;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void Update()
    {
        if (!flying) return;
        float dt = Time.deltaTime;
        Vector3 pos = transform.position, step = velocity * dt;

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
            if (h && !h.IsDead && (!owner || !h.transform.IsChildOf(owner.transform))) return h;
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
                if (h && (!owner || !h.transform.IsChildOf(owner.transform))) Hit(h, done);
            }
        }
        float size = Mathf.Max(transform.localScale.x, 0.3f);
        PlaceholderSparkle.Spawn(transform.position, Vector3.one * (burstRadius > 0f ? burstRadius : size * 2f), color, Color.white,
                                 burstRadius > 0f ? 120 : 40);
        if (burstRadius > 0f) CameraShake.Shake(0.15f, 0.25f);
        Destroy(gameObject);
    }

    void Hit(Health h, HashSet<Health> done)
    {
        if (!done.Add(h) || h.IsDead) return;
        Vector3 push = h.transform.position - transform.position; push.y = 0f;
        if (push.sqrMagnitude < 0.01f) push = velocity; push.y = 0f;
        h.TakeHit(new HitInfo { damage = damage, knockback = push.normalized * knockback, point = transform.position, source = owner });
    }

    static Material Glow(Color c)
    {
        if (glowMat) return glowMat;
        var s = Shader.Find("Universal Render Pipeline/Unlit");
        if (!s) s = Shader.Find("Unlit/Color");
        glowMat = new Material(s) { name = "Magic Glow (generated)" };
        Color bright = c * 2.2f; bright.a = 1f;
        if (glowMat.HasProperty("_BaseColor")) glowMat.SetColor("_BaseColor", bright);
        glowMat.color = bright;
        return glowMat;
    }
}
