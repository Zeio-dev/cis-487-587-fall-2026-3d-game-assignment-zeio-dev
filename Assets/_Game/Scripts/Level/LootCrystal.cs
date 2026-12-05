using UnityEngine;

/// <summary>
/// Small crystals that defeated enemies drop at random. RED crystals restore health, BLUE crystals restore magic
/// (and fill the ultimate gauge a little, like the big crystals). They pop out of the enemy, land, bob,
/// and fly into the player when they get close. They vanish after a while if nobody takes them.
/// Enemies call LootCrystal.Roll(...) when they die; you can also place one: Add Component > Level > Loot Crystal.
/// </summary>
[AddComponentMenu("Level/Loot Crystal")]
public class LootCrystal : MonoBehaviour
{
    public enum Kind { Health, Magic }

    public Kind kind = Kind.Magic;
    [Tooltip("Health restored (red) - 10 = one heart.")]
    [Min(0f)] public float healthAmount = 10f;
    [Tooltip("Magic restored (blue).")]
    [Min(0f)] public float magicAmount = 25f;
    [Tooltip("Ultimate gauge filled by a blue crystal.")]
    [Min(0f)] public float ultimateAmount = 15f;
    [Tooltip("The player is pulled in from this far away (metres).")]
    [Min(0.2f)] public float magnetRadius = 2.5f;
    [Tooltip("Seconds before it disappears (0 = never).")]
    [Min(0f)] public float lifetime = 25f;

    public static readonly Color HealthColor = new Color(1f, 0.22f, 0.32f);
    public static readonly Color MagicColor = new Color(0.25f, 0.7f, 1f);

    Transform player, visual;
    Vector3 vel, restPos;
    float born, flyT;
    bool landed, flying;
    static Mesh crystalMesh;

    /// <summary>
    /// Rolls the dice for an enemy's drop at 'pos': with 'chance' (0-1) it drops 'count' crystals, each one
    /// health or magic at random (more likely health when the player is hurt).
    /// </summary>
    public static void Roll(Vector3 pos, float chance, int count = 1)
    {
        if (Random.value > chance) return;
        var p = HudUtil.FindPlayer();
        float hurt = 0f;
        if (p && p.TryGetComponent(out Health h)) hurt = 1f - h.Normalized;
        for (int i = 0; i < count; i++)
            Spawn(pos, Random.value < 0.35f + hurt * 0.4f ? Kind.Health : Kind.Magic);
    }

    public static LootCrystal Spawn(Vector3 pos, Kind kind)
    {
        var go = new GameObject(kind == Kind.Health ? "Health Crystal" : "Magic Crystal");
        go.transform.position = pos + Vector3.up * 0.8f;
        var c = go.AddComponent<LootCrystal>();
        c.kind = kind;
        float a = Random.value * Mathf.PI * 2f;
        c.vel = new Vector3(Mathf.Cos(a) * 2.2f, 5.5f, Mathf.Sin(a) * 2.2f);   // pops up and out
        return c;
    }

    private void Start()
    {
        born = Time.time;
        var p = HudUtil.FindPlayer();
        if (p) player = p.transform;
        Color col = kind == Kind.Health ? HealthColor : MagicColor;

        var v = new GameObject("Crystal");
        v.transform.SetParent(transform, false);
        v.AddComponent<MeshFilter>().sharedMesh = CrystalMesh();
        var r = v.AddComponent<MeshRenderer>();
        r.sharedMaterial = FxUtil.Glowing(col, 1.4f);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        v.transform.localScale = Vector3.one * 0.35f;
        visual = v.transform;
        FxUtil.PointLight(transform, col, 2.5f, 1.5f);
        if (vel == Vector3.zero) { landed = true; restPos = transform.position; }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (lifetime > 0f && Time.time - born > lifetime) { Destroy(gameObject); return; }
        if (lifetime > 0f && Time.time - born > lifetime - 3f && visual)           // blink before vanishing
            visual.gameObject.SetActive(Mathf.Repeat(Time.time * 8f, 1f) > 0.3f);
        if (visual) visual.Rotate(0f, 140f * dt, 0f, Space.World);

        if (flying) { Fly(dt); return; }
        if (!landed) { Fall(dt); return; }

        transform.position = restPos + Vector3.up * (0.35f + Mathf.Sin(Time.time * 3f + born) * 0.08f);
        if (!player || Time.time - born < 0.5f) return;
        Vector3 d = player.position - restPos;
        if (Mathf.Abs(d.y) < 3f && new Vector2(d.x, d.z).magnitude <= magnetRadius && Wanted()) { flying = true; flyT = 0f; }
    }

    void Fall(float dt)
    {
        vel += Physics.gravity * dt;
        Vector3 step = vel * dt;
        if (vel.y < 0f && Physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, -step.y + 0.05f, ~0, QueryTriggerInteraction.Ignore)
            && !hit.collider.GetComponentInParent<Health>())
        {
            landed = true;
            restPos = hit.point;
            return;
        }
        // stop at walls
        if (Physics.Raycast(transform.position, new Vector3(step.x, 0f, step.z).normalized, new Vector2(step.x, step.z).magnitude + 0.2f,
                            ~0, QueryTriggerInteraction.Ignore))
        { vel.x = 0f; vel.z = 0f; step.x = 0f; step.z = 0f; }
        transform.position += step;
        if (transform.position.y < -100f) Destroy(gameObject);
    }

    bool Wanted()
    {
        if (kind == Kind.Health)
            return player.TryGetComponent(out Health h) && h.Current < h.Max;
        bool magicWanted = player.TryGetComponent(out PlayerMagic m) && !m.IsFull;
        bool ultWanted = player.TryGetComponent(out PlayerUltimate u) && !u.IsFull && !u.IsActive;
        return magicWanted || ultWanted;
    }

    void Fly(float dt)
    {
        flyT += dt / 0.25f;
        Vector3 target = player.position + Vector3.up * 0.8f;
        transform.position = Vector3.Lerp(transform.position, target, Mathf.Clamp01(flyT));
        if (flyT < 1f) return;

        if (kind == Kind.Health) { if (player.TryGetComponent(out Health h)) h.Heal(healthAmount); }
        else
        {
            PlayerMagic.On(player.gameObject).Add(magicAmount);
            PlayerUltimate.On(player.gameObject).Add(ultimateAmount);
        }
        PlaceholderSparkle.Spawn(target, Vector3.one * 0.6f, kind == Kind.Health ? HealthColor : MagicColor, Color.white, 20);
        Destroy(gameObject);
    }

    // a 6-sided double-pointed crystal, flat shaded
    static Mesh CrystalMesh()
    {
        if (crystalMesh) return crystalMesh;
        const int sides = 6;
        var top = new Vector3(0f, 1f, 0f);
        var bottom = new Vector3(0f, -0.6f, 0f);
        var verts = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            var p0 = new Vector3(Mathf.Cos(a0) * 0.45f, 0.15f, Mathf.Sin(a0) * 0.45f);
            var p1 = new Vector3(Mathf.Cos(a1) * 0.45f, 0.15f, Mathf.Sin(a1) * 0.45f);
            int b = verts.Count;
            verts.AddRange(new[] { top, p1, p0 });
            tris.AddRange(new[] { b, b + 1, b + 2 });
            b = verts.Count;
            verts.AddRange(new[] { bottom, p0, p1 });
            tris.AddRange(new[] { b, b + 1, b + 2 });
        }
        crystalMesh = new Mesh { name = "Loot Crystal" };
        crystalMesh.SetVertices(verts);
        crystalMesh.SetTriangles(tris, 0);
        crystalMesh.RecalculateNormals();
        crystalMesh.RecalculateBounds();
        return crystalMesh;
    }
}
