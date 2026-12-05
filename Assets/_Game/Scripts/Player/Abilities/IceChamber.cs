using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Ice Chamber pieces. A mirror of ice rises from the floor and a light-blue clone of the player steps out
/// in front of it. The clone is a turret: it turns to face the nearest enemy and throws homing ice needles
/// until its mirror is destroyed. The mirror has its own HP (it melts slowly and enemies standing next to it
/// smash it). The player's attacks ignore it (it's friendly).
/// </summary>
[AddComponentMenu("")]
public class IceMirror : MonoBehaviour
{
    public static readonly Color Ice = new Color(0.55f, 0.85f, 1f);

    public Health Health { get; private set; }
    public bool Alive => Health && !Health.IsDead;

    IceClone clone;
    Transform hpRoot, hpFill;
    float decayPerSecond, smashDps, smashRadius, rise;
    Transform pane;

    public struct Settings
    {
        public float health, decayPerSecond, smashDps, smashRadius;
        public float needleDamage, needleSpeed, fireInterval, range;
        public GameObject owner;
        [Tooltip("Mirrors keep this far from the player and follow them around.")]
        public float followDistance, followSharpness, orbitDegreesPerSecond;
    }

    // following the player: the mirror keeps its spot around them (angle/distance), facing outward
    Transform follow;
    float angle, distance, sharpness, orbit;
    const float CloneGap = 1.1f;

    /// <summary>
    /// A mirror standing 'forward' of 'player' (at Follow Distance), facing outward, with a clone copied from 'look'
    /// in front of it. It follows the player around (and slowly circles them if Orbit Degrees Per Second is set).
    /// </summary>
    public static IceMirror Spawn(Transform player, Vector3 forward, Transform look, Settings s)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 ground = EnemyFinder.Ground(player.position + forward * s.followDistance, 1.5f, 6f);
        var go = new GameObject("Ice Mirror");
        go.transform.SetPositionAndRotation(ground, Quaternion.LookRotation(forward));
        var m = go.AddComponent<IceMirror>();
        m.decayPerSecond = s.decayPerSecond; m.smashDps = s.smashDps; m.smashRadius = s.smashRadius;
        m.follow = player;
        m.angle = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        m.distance = s.followDistance;
        m.sharpness = s.followSharpness > 0f ? s.followSharpness : 5f;
        m.orbit = s.orbitDegreesPerSecond;
        m.BuildMirror();
        // (no collider: it never blocks the player; enemies smash it by standing next to it)

        m.Health = go.AddComponent<Health>();
        m.Health.friendly = true;
        m.Health.SetMaxHealth(s.health);
        m.Health.Died += _ => m.Shatter();
        m.Health.Damaged += _ => PlaceholderSparkle.Spawn(go.transform.position + Vector3.up * 1.2f, new Vector3(1.2f, 1.8f, 0.4f), Ice, Color.white, 8);

        Vector3 clonePos = EnemyFinder.Ground(ground + go.transform.forward * CloneGap, 1.5f, 4f);
        m.clone = IceClone.Build(look, clonePos, go.transform.rotation, s);

        PlaceholderSparkle.Spawn(ground + Vector3.up, new Vector3(1.8f, 2.2f, 1.8f), Ice, Color.white, 50);
        return m;
    }

    void BuildMirror()
    {
        var frameMat = FxUtil.Glowing(new Color(0.85f, 0.95f, 1f), 0.6f);
        var paneMat = FxUtil.Unlit(new Color(0.55f, 0.85f, 1f, 0.45f), transparent: true);
        var t = transform;

        var basePart = FxUtil.Shape(PrimitiveType.Cylinder, "Base", t, frameMat);
        basePart.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        basePart.transform.localScale = new Vector3(1.4f, 0.08f, 0.7f);

        pane = FxUtil.Shape(PrimitiveType.Cube, "Pane", t, paneMat).transform;
        pane.localPosition = new Vector3(0f, 1.25f, 0f);
        pane.localScale = new Vector3(1.2f, 2f, 0.05f);
        var shine = FxUtil.Shape(PrimitiveType.Cube, "Shine", pane, FxUtil.Unlit(new Color(1f, 1f, 1f, 0.35f), transparent: true));
        shine.transform.localPosition = new Vector3(-0.15f, 0.1f, -0.6f);
        shine.transform.localRotation = Quaternion.Euler(0f, 0f, 30f);
        shine.transform.localScale = new Vector3(0.1f, 0.9f, 0.2f);

        void Bar(string n, Vector3 pos, Vector3 size)
        {
            var b = FxUtil.Shape(PrimitiveType.Cube, n, t, frameMat);
            b.transform.localPosition = pos; b.transform.localScale = size;
        }
        Bar("Frame Top", new Vector3(0f, 2.3f, 0f), new Vector3(1.45f, 0.12f, 0.14f));
        Bar("Frame Bottom", new Vector3(0f, 0.2f, 0f), new Vector3(1.45f, 0.12f, 0.14f));
        Bar("Frame Left", new Vector3(-0.66f, 1.25f, 0f), new Vector3(0.12f, 2.2f, 0.14f));
        Bar("Frame Right", new Vector3(0.66f, 1.25f, 0f), new Vector3(0.12f, 2.2f, 0.14f));
        // ice spikes on top
        for (int i = -1; i <= 1; i++)
        {
            var s = FxUtil.Shape(PrimitiveType.Cube, "Spike", t, frameMat);
            s.transform.localPosition = new Vector3(i * 0.45f, 2.45f + (i == 0 ? 0.12f : 0f), 0f);
            s.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            s.transform.localScale = Vector3.one * (i == 0 ? 0.3f : 0.2f);
        }
        var light = FxUtil.PointLight(t, Ice, 4f, 1.5f);
        light.transform.localPosition = new Vector3(0f, 1.3f, 0.6f);

        // HP bar
        hpRoot = new GameObject("HP Bar").transform;
        hpRoot.SetParent(t, false);
        hpRoot.localPosition = Vector3.up * 2.95f;
        var back = FxUtil.Shape(PrimitiveType.Cube, "Back", hpRoot, FxUtil.Unlit(new Color(0.05f, 0.08f, 0.15f)));
        back.transform.localScale = new Vector3(1.1f, 0.14f, 0.02f);
        hpFill = FxUtil.Shape(PrimitiveType.Cube, "Fill", hpRoot, FxUtil.Unlit(Ice)).transform;
        hpFill.localPosition = new Vector3(0f, 0f, -0.015f);
        hpFill.localScale = new Vector3(1f, 0.09f, 0.02f);

        transform.localScale = new Vector3(1f, 0.01f, 1f);   // rises out of the floor
    }

    private void Update()
    {
        if (!Alive) return;
        Follow(Time.deltaTime);
        rise = Mathf.MoveTowards(rise, 1f, Time.deltaTime * 3f);
        transform.localScale = new Vector3(1f, Mathf.Max(0.01f, 1f - (1f - rise) * (1f - rise)), 1f);

        // melts slowly; enemies standing next to it smash it
        float dmg = decayPerSecond * Time.deltaTime;
        if (smashDps > 0f && EnemyFinder.InRadius(transform.position + Vector3.up, smashRadius).Count > 0) dmg += smashDps * Time.deltaTime;
        if (dmg > 0f) Health.TakeHit(new HitInfo { damage = dmg, noFlinch = true, point = transform.position + Vector3.up });

        float f = Health.Normalized;
        hpFill.localScale = new Vector3(f, 0.09f, 0.02f);
        hpFill.localPosition = new Vector3(-0.5f * (1f - f), 0f, -0.015f);
        var cam = Camera.main;
        if (cam) hpRoot.rotation = cam.transform.rotation;
    }

    // glides after the player, keeping its place around them; the clone keeps its place in front of the mirror
    void Follow(float dt)
    {
        if (!follow || dt <= 0f) return;
        angle += orbit * dt;
        Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        Vector3 goal = follow.position + dir * distance;
        Vector3 pos = Vector3.Lerp(transform.position, goal, 1f - Mathf.Exp(-sharpness * dt));
        pos = EnemyFinder.Ground(pos, 2f, 8f);
        transform.SetPositionAndRotation(pos, Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1f - Mathf.Exp(-8f * dt)));
        if (clone) clone.MoveTo(EnemyFinder.Ground(pos + transform.forward * CloneGap, 1.5f, 4f), dt);
    }

    void Shatter()
    {
        Vector3 c = transform.position + Vector3.up * 1.2f;
        PlaceholderSparkle.Spawn(c, new Vector3(1.8f, 2.4f, 1.2f), Ice, Color.white, 90);
        ShockwaveRing.Spawn(transform.position + Vector3.up * 0.05f, 2.2f, Ice, 0.4f);
        if (clone) clone.Shatter();
        Destroy(gameObject);
    }

    /// <summary>Breaks the mirror (and its clone) right away.</summary>
    public void Break() { if (Alive) Health.TakeHit(new HitInfo { damage = Health.Max * 10f, noFlinch = true }); else Shatter(); }
}

/// <summary>The mirror's light-blue clone of the player: turns to face the nearest enemy and throws ice needles.</summary>
[AddComponentMenu("")]
public class IceClone : MonoBehaviour
{
    static Material iceMat;
    IceMirror.Settings s;
    float nextThrow, throwAnim, baseY;
    Transform body;

    public static Material IceMaterial
    {
        get
        {
            if (iceMat) return iceMat;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            iceMat = new Material(shader) { name = "Ice Clone (generated)" };
            var c = new Color(0.6f, 0.88f, 1f, 0.6f);
            if (iceMat.HasProperty("_BaseColor")) iceMat.SetColor("_BaseColor", c);
            iceMat.color = c;
            if (iceMat.HasProperty("_Smoothness")) iceMat.SetFloat("_Smoothness", 0.9f);
            iceMat.EnableKeyword("_EMISSION");
            if (iceMat.HasProperty("_EmissionColor")) iceMat.SetColor("_EmissionColor", new Color(0.2f, 0.5f, 0.75f));
            if (iceMat.HasProperty("_Surface")) iceMat.SetFloat("_Surface", 1f);
            if (iceMat.HasProperty("_Blend")) iceMat.SetFloat("_Blend", 0f);
            iceMat.SetOverrideTag("RenderType", "Transparent");
            iceMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            iceMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            iceMat.SetInt("_ZWrite", 1);
            iceMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            iceMat.renderQueue = (int)RenderQueue.Transparent;
            return iceMat;
        }
    }

    /// <summary>Copies the look of 'look' (its pose right now, frozen in ice) and stands it at pos.</summary>
    public static IceClone Build(Transform look, Vector3 pos, Quaternion rot, IceMirror.Settings settings)
    {
        var root = new GameObject("Ice Clone");
        root.transform.SetPositionAndRotation(pos, rot);
        var c = root.AddComponent<IceClone>();
        c.s = settings;
        c.body = new GameObject("Body").transform;
        c.body.SetParent(root.transform, false);
        c.nextThrow = Time.time + 0.5f;

        bool any = false;
        if (look)
        {
            // build the copy where the original stands, then move the whole thing into place
            var copy = new GameObject("Copy").transform;
            Vector3 lookGround = look.position;
            Quaternion lookYaw = Quaternion.LookRotation(Flat(look.forward));
            copy.SetPositionAndRotation(lookGround, lookYaw);
            foreach (var r in look.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                Mesh mesh; Vector3 scale;
                if (r is SkinnedMeshRenderer smr) { mesh = new Mesh(); smr.BakeMesh(mesh, true); scale = Vector3.one; }
                else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh) { mesh = mf.sharedMesh; scale = r.transform.lossyScale; }
                else continue;
                var part = new GameObject(r.name);
                part.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                part.transform.localScale = scale;
                part.transform.SetParent(copy, true);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = part.AddComponent<MeshRenderer>();
                var mats = new Material[Mathf.Max(1, mesh.subMeshCount)];
                for (int i = 0; i < mats.Length; i++) mats[i] = IceMaterial;
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                any = true;
            }
            // the parts keep their offsets from the original's root, so re-rooting the copy moves them all into place
            copy.SetParent(c.body, false);
            copy.localPosition = Vector3.zero;
            copy.localRotation = Quaternion.identity;
        }
        if (!any)
        {
            // nothing to copy: a simple ice figure
            var mat = IceMaterial;
            var torso = FxUtil.Shape(PrimitiveType.Capsule, "Torso", c.body, mat);
            torso.transform.localPosition = Vector3.up * 0.9f; torso.transform.localScale = new Vector3(0.5f, 0.55f, 0.35f);
            var head = FxUtil.Shape(PrimitiveType.Sphere, "Head", c.body, mat);
            head.transform.localPosition = Vector3.up * 1.6f; head.transform.localScale = Vector3.one * 0.38f;
        }
        c.baseY = 0f;
        PlaceholderSparkle.Spawn(pos + Vector3.up, new Vector3(1.2f, 2f, 1.2f), IceMirror.Ice, Color.white, 30);
        return c;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward; }

    private void Update()
    {
        var target = EnemyFinder.Nearest(transform.position + Vector3.up, s.range);
        hasTarget = target;
        if (target)
        {
            Vector3 to = Flat(target.transform.position - transform.position);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 360f * Time.deltaTime);
            if (Time.time >= nextThrow)
            {
                nextThrow = Time.time + s.fireInterval;
                Throw(target);
            }
        }
        // throw = quick lean forward and back; idle = gentle float
        throwAnim = Mathf.MoveTowards(throwAnim, 0f, Time.deltaTime * 5f);
        float lean = Mathf.Sin(throwAnim * Mathf.PI) * 18f;
        body.localRotation = Quaternion.Euler(lean, 0f, 0f);
        body.localPosition = Vector3.up * (baseY + 0.05f * Mathf.Sin(Time.time * 2.5f));
    }

    void Throw(Health target)
    {
        throwAnim = 1f;
        Vector3 hand = transform.position + Vector3.up * 1.35f + transform.forward * 0.5f + transform.right * 0.3f;
        IceNeedle.Spawn(hand, target, s.needleDamage, s.needleSpeed, s.owner);
        PlaceholderSparkle.Spawn(hand, Vector3.one * 0.4f, IceMirror.Ice, Color.white, 6);
    }

    /// <summary>Moves with its mirror; while idle it turns to face where it's walking.</summary>
    public void MoveTo(Vector3 pos, float dt)
    {
        Vector3 step = pos - transform.position; step.y = 0f;
        transform.position = pos;
        if (!hasTarget && step.sqrMagnitude > 0.0004f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(step.normalized), 360f * dt);
    }

    bool hasTarget;

    public void Shatter()
    {
        PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(1f, 2f, 1f), IceMirror.Ice, Color.white, 60);
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh && mf.sharedMesh.name == "") Destroy(mf.sharedMesh);   // baked copies
        Destroy(gameObject);
    }
}

/// <summary>A homing ice needle thrown by the ice clone.</summary>
[AddComponentMenu("")]
public class IceNeedle : MonoBehaviour
{
    Health target;
    Vector3 velocity;
    float damage, life = 2.5f;
    GameObject owner;

    public static void Spawn(Vector3 from, Health target, float damage, float speed, GameObject owner)
    {
        var go = new GameObject("Ice Needle");
        go.transform.position = from;
        var n = go.AddComponent<IceNeedle>();
        n.target = target; n.damage = damage; n.owner = owner;
        Vector3 aim = target ? EnemyFinder.Centre(target) - from : Vector3.forward;
        n.velocity = aim.normalized * speed;

        var shard = FxUtil.Shape(PrimitiveType.Cube, "Shard", go.transform, FxUtil.Glowing(new Color(0.75f, 0.93f, 1f), 1.5f));
        shard.transform.localScale = new Vector3(0.07f, 0.07f, 0.55f);
        shard.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var tip = FxUtil.Shape(PrimitiveType.Cube, "Tip", go.transform, FxUtil.Unlit(Color.white));
        tip.transform.localPosition = new Vector3(0f, 0f, 0.3f);
        tip.transform.localScale = new Vector3(0.05f, 0.05f, 0.12f);
        var trail = go.AddComponent<TrailRenderer>();
        trail.time = 0.15f; trail.startWidth = 0.08f; trail.endWidth = 0f;
        trail.sharedMaterial = FxUtil.Unlit(IceMirror.Ice);
        trail.shadowCastingMode = ShadowCastingMode.Off;
        go.transform.rotation = Quaternion.LookRotation(n.velocity);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (target && !target.IsDead)
        {
            Vector3 want = EnemyFinder.Centre(target) - transform.position;
            velocity = Vector3.RotateTowards(velocity, want.normalized * velocity.magnitude, 540f * Mathf.Deg2Rad * dt, 0f);
        }
        Vector3 pos = transform.position, step = velocity * dt;

        foreach (var h in EnemyFinder.InRadius(pos + step * 0.5f, 0.3f + step.magnitude * 0.5f))
        {
            h.TakeHit(new HitInfo { damage = damage, poiseDamage = damage * 0.5f, knockback = velocity.normalized * 1.5f, point = pos, source = owner });
            Burst(pos);
            return;
        }
        if (Physics.Raycast(pos, velocity.normalized, out RaycastHit hit, step.magnitude, ~0, QueryTriggerInteraction.Ignore)
            && !hit.collider.GetComponentInParent<Health>() && !hit.collider.GetComponentInParent<IceClone>()
            && !(owner && hit.collider.transform.IsChildOf(owner.transform)))
        {
            Burst(hit.point);
            return;
        }
        transform.position = pos + step;
        if (velocity.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(velocity);
        life -= dt;
        if (life <= 0f) Burst(transform.position);
    }

    void Burst(Vector3 at)
    {
        PlaceholderSparkle.Spawn(at, Vector3.one * 0.6f, IceMirror.Ice, Color.white, 12);
        Destroy(gameObject);
    }
}
