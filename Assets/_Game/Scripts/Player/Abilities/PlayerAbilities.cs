using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The player's three ultimate abilities, on the skill buttons (keys 1 / 2 / 3; set in Keys).
/// Each one costs ultimate gauge: Thunder 15, Fire Bolt 25, Ice Chamber 35 (usable once the gauge has that much).
/// Used WHILE the ultimate is running (Tab) they're free and become a 3x stronger, more extreme version - but
/// only ONE per ultimate: using any of them ends the ultimate on the spot (End Ultimate On Use).
///
///   1 THUNDER     - a storm cloud over you rains lightning on every enemy inside its ring.
///                   Ultimate: the storm covers the whole room, 3x damage.
///   2 FIRE BOLT   - a max-charged fireball wrapped in lightning flies at the locked-on enemy and stuns it
///                   (it can't attack) for 3 seconds. Ultimate: you rush the target and set off a massive
///                   explosion on it (3x damage, stuns everything around it).
///   3 ICE CHAMBER - an ice mirror (25 HP) and a light-blue clone of you that throws ice needles until the mirror
///                   breaks. Ultimate: 5 mirrors (50 HP) and 5 clones, 3x needle damage.
///                   While any mirror stands, it heals you 2 hearts every 5 seconds.
/// Added to the player automatically (or Add Component > Player > Player Abilities).
/// </summary>
[AddComponentMenu("Player/Player Abilities")]
public class PlayerAbilities : MonoBehaviour
{
    [Serializable]
    public class Ability
    {
        public string name;
        [Tooltip("Ultimate gauge it costs (outside the ultimate).")]
        [Min(0f)] public float ultimateCost;
        [Tooltip("Seconds before it can be used again (outside the ultimate).")]
        [Min(0f)] public float cooldown = 1f;
        [Tooltip("How many times the ultimate version can be used during one ultimate (0 = unlimited).")]
        [Min(0)] public int usesPerUltimate = 1;
        public Color color = Color.white;
        public Ability(string n, float cost, Color c) { name = n; ultimateCost = cost; color = c; }
    }

    public const int Thunder = 0, FireBolt = 1, IceChamber = 2;

    [Header("Slots (1 = Thunder, 2 = Fire Bolt, 3 = Ice Chamber)")]
    public Ability[] abilities = Defaults();

    static Ability[] Defaults() => new[]
    {
        new Ability("Thunder", 15f, new Color(0.45f, 0.75f, 1f)),
        new Ability("Fire Bolt", 25f, new Color(1f, 0.55f, 0.2f)),
        new Ability("Ice Chamber", 35f, new Color(0.6f, 0.9f, 1f)),
    };
    [Tooltip("Keyboard keys for slots 1 / 2 / 3 (gamepad: Y, B, LB via Player Input Reader).")]
    public KeyCode[] keys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3 };

    // A / S / D are movement now: scenes saved with them as ability keys switch to 1 / 2 / 3 once
    [SerializeField, HideInInspector] int controlsVersion;
    const int ControlsVersion = 3;

    void UpgradeControls()
    {
        if (controlsVersion >= ControlsVersion) return;
        if (controlsVersion < 3 && Mathf.Approximately(magicPerClonePerSecond, 3f)) magicPerClonePerSecond = 1f;   // gentler drain
        controlsVersion = ControlsVersion;
        if (keys == null || keys.Length < 3 || (keys[0] == KeyCode.A && keys[1] == KeyCode.S && keys[2] == KeyCode.D))
            keys = new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3 };
    }
    [Tooltip("Using any ultimate-version ability (during the ultimate) ends the ultimate right away, so you get ONE per ultimate.")]
    public bool endUltimateOnUse = true;
    [Tooltip("The ultimate versions are this many times stronger.")]
    [Min(1f)] public float ultimateMultiplier = 3f;

    [Header("Thunder")]
    [Min(1f)] public float thunderRadius = 7f;
    [Tooltip("Radius of the ultimate version (big enough to cover the room).")]
    [Min(1f)] public float thunderUltimateRadius = 30f;
    [Min(0.5f)] public float thunderDuration = 3f;
    [Min(0.5f)] public float thunderUltimateDuration = 4.5f;
    [Tooltip("Seconds between strikes on each enemy.")]
    [Min(0.1f)] public float thunderPulse = 0.6f;
    [Min(0f)] public float thunderDamage = 6f;

    [Header("Fire Bolt")]
    [Min(0f)] public float fireBoltDamage = 30f;
    [Min(0f)] public float fireBoltStunSeconds = 3f;
    [Min(1f)] public float fireBoltSpeed = 24f;
    [Tooltip("How far it looks for a target when nothing is locked on.")]
    [Min(1f)] public float fireBoltRange = 25f;
    [Tooltip("Ultimate: how fast you rush at the target, and the size of the explosion.")]
    [Min(5f)] public float rushSpeed = 34f;
    [Min(1f)] public float rushExplosionRadius = 8f;

    [Header("Ice Chamber")]
    [Min(1f)] public float mirrorHealth = 25f;
    [Min(1f)] public float ultimateMirrorHealth = 50f;
    [Min(1)] public int ultimateMirrorCount = 5;
    [Min(0f)] public float needleDamage = 6f;
    [Min(0.1f)] public float throwInterval = 0.9f;
    [Min(1f)] public float cloneRange = 15f;
    [Tooltip("HP a mirror loses each second on its own (melting).")]
    [Min(0f)] public float mirrorMeltPerSecond = 0.8f;
    [Tooltip("HP per second a mirror loses while an enemy is right next to it.")]
    [Min(0f)] public float mirrorSmashPerSecond = 5f;
    [Tooltip("Mirrors follow you around. How far from you a single mirror stays (metres).")]
    [Min(0.5f)] public float mirrorDistance = 2.2f;
    [Tooltip("Where a single mirror sits around you (degrees from your facing: 0 = in front, 90 = right, 180 = behind).")]
    [Range(-180f, 180f)] public float mirrorAngle = 130f;
    [Tooltip("Radius of the ring of mirrors in the ultimate version.")]
    [Min(0.5f)] public float ultimateMirrorDistance = 4f;
    [Tooltip("How fast the ultimate ring circles around you (degrees per second, 0 = still).")]
    public float ultimateMirrorOrbit = 20f;
    [Tooltip("How snappily mirrors keep up with you (higher = tighter).")]
    [Min(0.5f)] public float mirrorFollowSharpness = 5f;
    [Tooltip("Hearts healed every Heal Interval while any mirror stands.")]
    [Min(0f)] public float healHearts = 2f;
    [Min(0.5f)] public float healInterval = 5f;
    [Tooltip("Magic drained per second for EACH clone while the mirrors stand (1 clone = 3/s, 5 clones = 15/s). " +
             "When the magic meter runs dry, the mirrors shatter.")]
    [Min(0f)] public float magicPerClonePerSecond = 1f;

    /// <summary>Fires after an ability is used: (slot, was it the ultimate version).</summary>
    public event Action<int, bool> Used;
    /// <summary>Fires when an ability was pressed but couldn't be used (not enough gauge, cooling down...).</summary>
    public event Action<int> Denied;

    /// <summary>The key shown on the button for a slot ("1", "2", "3").</summary>
    public string KeyName(int slot) => slot < keys.Length ? KeyLabel(keys[slot]) : (slot + 1).ToString();

    public static string KeyLabel(KeyCode k)
    {
        string s = k.ToString();
        return s.StartsWith("Alpha") ? s.Substring(5) : s;
    }

    PlayerUltimate ultimate;
    KnightCombat combat;
    KnightRig rig;
    PlayerMovement movement;
    PlayerInputReader reader;
    Health health;
    Rigidbody rb;
    PlayerMagic magic;
    readonly float[] readyAt = new float[3];
    readonly int[] usedThisUltimate = new int[3];
    readonly List<IceMirror> mirrors = new List<IceMirror>();
    float nextHeal;
    bool rushing;

    public static PlayerAbilities On(GameObject player)
    {
        if (!player.TryGetComponent(out PlayerAbilities a)) a = player.AddComponent<PlayerAbilities>();
        return a;
    }

    private void OnValidate()
    {
        UpgradeControls();
        if (abilities == null || abilities.Length != 3)
        {
            var old = abilities ?? new Ability[0];
            abilities = new Ability[3];
            var defaults = Defaults();
            for (int i = 0; i < 3; i++) abilities[i] = i < old.Length && old[i] != null ? old[i] : defaults[i];
        }
    }

    private void Start()
    {
        UpgradeControls();
        ultimate = PlayerUltimate.On(gameObject);
        ultimate.ActiveChanged += OnUltimate;
        combat = GetComponent<KnightCombat>();
        rig = GetComponent<KnightRig>();
        movement = GetComponent<PlayerMovement>();
        reader = GetComponent<PlayerInputReader>();
        health = GetComponent<Health>();
        rb = GetComponent<Rigidbody>();
        if (reader) reader.SkillPressed += OnSkillInput;
    }

    private void OnDestroy()
    {
        if (ultimate) ultimate.ActiveChanged -= OnUltimate;
        if (reader) reader.SkillPressed -= OnSkillInput;
    }

    void OnUltimate(bool on)
    {
        for (int i = 0; i < 3; i++) usedThisUltimate[i] = 0;
    }

    // keys are normally handled by the skill buttons; with no HUD buttons on screen we listen ourselves
    void OnSkillInput(int slot)
    {
        if (SkillButton.AbilityButtons == 0 && slot < 3) TryUse(slot);
    }

    // ===================================================================== state for the HUD

    public bool UltimateOn => ultimate && ultimate.IsActive;
    public float Cost(int slot) => abilities[slot].ultimateCost;
    public float CooldownLeft(int slot) => UltimateOn ? 0f : Mathf.Max(0f, readyAt[slot] - Time.time);
    public float CooldownFraction(int slot) => abilities[slot].cooldown > 0f ? CooldownLeft(slot) / abilities[slot].cooldown : 0f;

    /// <summary>0-1: how much of the cost the gauge holds (1 during the ultimate unless used up).</summary>
    public float ChargeFraction(int slot)
    {
        if (!ultimate) return 0f;
        if (UltimateOn) return UsedUp(slot) ? 0f : 1f;
        float cost = Cost(slot);
        return cost <= 0f ? 1f : Mathf.Clamp01(ultimate.Current / cost);
    }

    bool UsedUp(int slot) => abilities[slot].usesPerUltimate > 0 && usedThisUltimate[slot] >= abilities[slot].usesPerUltimate;

    public bool CanUse(int slot)
    {
        if (slot < 0 || slot >= 3 || !ultimate || rushing || PlayerStun.IsStunnedNow(gameObject)) return false;
        if (slot == IceChamber && !HasMirrorMagic()) return false;
        if (UltimateOn) return !UsedUp(slot);
        return Time.time >= readyAt[slot] && ultimate.Current + 0.001f >= Cost(slot);
    }

    // Ice Chamber needs at least one second of its magic drain in the meter (otherwise the mirrors would pop at once)
    bool HasMirrorMagic()
    {
        if (!magic) magic = PlayerMagic.On(gameObject);
        int clones = UltimateOn ? ultimateMirrorCount : 1;
        return magicPerClonePerSecond <= 0f || magic.Current >= magicPerClonePerSecond * clones;
    }

    // ===================================================================== use

    /// <summary>Uses ability 'slot' (0 Thunder, 1 Fire Bolt, 2 Ice Chamber) if possible. True if it fired.</summary>
    public bool TryUse(int slot)
    {
        if (!isActiveAndEnabled || slot < 0 || slot >= 3) return false;
        if (!CanUse(slot)) { Denied?.Invoke(slot); return false; }
        bool ult = UltimateOn;
        if (ult) usedThisUltimate[slot]++;
        else
        {
            if (!ultimate.TrySpend(Cost(slot))) { Denied?.Invoke(slot); return false; }
            readyAt[slot] = Time.time + abilities[slot].cooldown;
        }
        switch (slot)
        {
            case Thunder: CastThunder(ult); break;
            case FireBolt: CastFireBolt(ult); break;
            case IceChamber: CastIceChamber(ult); break;
        }
        Used?.Invoke(slot, ult);
        // balance: an ultimate ability is the finisher - using one ends the ultimate (gauge empties)
        if (ult && endUltimateOnUse) ultimate.EndNow();
        return true;
    }

    float Mult(bool ult) => ult ? ultimateMultiplier : 1f;

    Vector3 Forward()
    {
        Vector3 f = rig && rig.model ? rig.model.forward : transform.forward;
        f.y = 0f;
        return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
    }

    void Face(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f && rig) rig.aimDirection = dir.normalized;
    }

    Health Target(float range)
    {
        Health t = combat ? combat.FindTarget() : null;
        return t ? t : EnemyFinder.Nearest(transform.position, range);
    }

    // ----------------------------------------------------------------- Thunder
    void CastThunder(bool ult)
    {
        var c = abilities[Thunder].color;
        ThunderStorm.Spawn(transform, ult ? thunderUltimateRadius : thunderRadius, ult ? thunderUltimateDuration : thunderDuration,
                           thunderPulse, thunderDamage * Mult(ult), c, gameObject, ult);
        Lightning.Strike(transform.position + Vector3.up * 9f, transform.position + Vector3.up * 1f, c, 0.2f, 0.35f, 3);
        PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(2f, 2f, 2f), c, Color.white, 50);
    }

    // ----------------------------------------------------------------- Fire Bolt
    void CastFireBolt(bool ult)
    {
        var target = Target(ult ? fireBoltRange * 1.4f : fireBoltRange);
        if (ult) { StartCoroutine(Rush(target)); return; }

        Vector3 from = transform.position + Vector3.up * 1.3f + Forward() * 0.7f;
        Vector3 dir = target ? EnemyFinder.Centre(target) - from : Forward();
        Face(dir);
        var orb = MagicBolt.CreateOrb(from, abilities[FireBolt].color);
        orb.fire = true;
        orb.SetSize(0.95f);
        orb.SetBurn(0.5f, 4f, 3f);
        if (target) orb.SetHoming(target, EnemyFinder.Centre(target) - target.transform.position, 400f);
        ArcCrackle.Add(orb.transform, Vector3.zero, 0.75f, abilities[Thunder].color, 0f, 4);
        float stun = fireBoltStunSeconds;
        Color bolt = abilities[Thunder].color;
        orb.onExplode = (direct, at) =>
        {
            var hit = direct ? direct : EnemyFinder.Nearest(at, 2.5f);
            Lightning.FromSky(at, bolt, 9f, 0.18f);
            if (!hit) return;
            EnemyStatus.Stun(hit, stun);
            ArcCrackle.Add(hit.transform, EnemyFinder.Centre(hit) - hit.transform.position, 0.8f, bolt, stun, 4);
        };
        orb.Fire(dir, fireBoltSpeed, fireBoltDamage, 7f, 0.5f, 2.5f, 3f, gameObject);
        CameraShake.Shake(0.12f, 0.15f);
    }

    // ultimate: dash at the target wrapped in fire and lightning, then blow up on it
    IEnumerator Rush(Health target)
    {
        rushing = true;
        var c = abilities[FireBolt].color;
        var e = abilities[Thunder].color;
        rushMoveWas = movement && movement.enabled;
        if (movement) movement.enabled = false;
        rushGravityWas = !rb || rb.useGravity;
        if (rb) rb.useGravity = false;
        if (health) health.Invulnerable = true;
        rushCrackle = ArcCrackle.Add(transform, Vector3.up, 0.9f, e, 0f, 5);

        Vector3 fallback = transform.position + Forward() * 8f;
        float t = 0f;
        while (t < 0.8f)
        {
            Vector3 goal = target && !target.IsDead ? target.transform.position : fallback;
            Vector3 to = goal - transform.position; to.y = 0f;
            float stopAt = target ? Mathf.Max(1.4f, KnightCombat.BoundsOf(target.transform).extents.x + 0.8f) : 0.3f;
            if (to.magnitude <= stopAt) break;
            Face(to);
            if (rb) rb.linearVelocity = to.normalized * rushSpeed;
            else transform.position += to.normalized * rushSpeed * Time.deltaTime;
            PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(1f, 1.6f, 1f), c, e, 6);
            t += Time.deltaTime;
            yield return null;
        }
        if (rb) rb.linearVelocity = Vector3.zero;

        Vector3 at = target && !target.IsDead ? target.transform.position : transform.position + Forward() * 1.5f;
        Explosion(EnemyFinder.Ground(at, 1.5f, 6f));

        yield return new WaitForSecondsRealtime(0.25f);
        EndRush();
    }

    bool rushMoveWas, rushGravityWas;
    ArcCrackle rushCrackle;

    void EndRush()
    {
        if (!rushing) return;
        rushing = false;
        if (rushCrackle) Destroy(rushCrackle.gameObject);
        if (movement && rushMoveWas) movement.enabled = true;
        if (rb) rb.useGravity = rushGravityWas;
        if (health) { health.Invulnerable = false; health.GrantInvulnerability(0.6f); }
    }

    private void OnDisable() => EndRush();

    /// <summary>Shatters every Ice Chamber mirror (and its clone), e.g. when the player dies.</summary>
    public void BreakMirrors()
    {
        foreach (var m in mirrors) if (m) m.Break();
        mirrors.Clear();
    }

    void Explosion(Vector3 ground)
    {
        var c = abilities[FireBolt].color;
        var e = abilities[Thunder].color;
        float r = rushExplosionRadius;
        float dmg = fireBoltDamage * ultimateMultiplier;
        Vector3 centre = ground + Vector3.up;
        foreach (var h in EnemyFinder.InRadius(centre, r))
        {
            Vector3 push = h.transform.position - ground; push.y = 0f;
            h.TakeHit(new HitInfo { damage = dmg, poiseDamage = dmg, knockback = push.normalized * 12f + Vector3.up * 4f, point = EnemyFinder.Centre(h), source = gameObject });
            if (!h.IsDead)
            {
                EnemyStatus.Stun(h, fireBoltStunSeconds);
                EnemyStatus.Burn(h, 5f, 4f, gameObject);
            }
            Lightning.Strike(centre + Vector3.up * 10f, EnemyFinder.Centre(h), e, 0.2f, 0.35f, 3);
        }
        Blast.Spawn(centre, r, c);
        Blast.Spawn(centre, r * 0.6f, new Color(1f, 0.92f, 0.6f));
        ShockwaveRing.Spawn(ground + Vector3.up * 0.05f, r, c, 0.5f);
        ShockwaveRing.Spawn(ground + Vector3.up * 0.1f, r * 1.3f, e, 0.7f);
        PlaceholderSparkle.Spawn(centre, Vector3.one * r, c, new Color(1f, 0.9f, 0.4f), 200);
        PlaceholderSparkle.Spawn(centre, Vector3.one * r * 0.8f, e, Color.white, 80);
        for (int i = 0; i < 8; i++)
        {
            Vector2 d = UnityEngine.Random.insideUnitCircle * r;
            Lightning.FromSky(EnemyFinder.Ground(ground + new Vector3(d.x, 0f, d.y), 3f, 8f), e, 11f, 0.16f, i < 2);
        }
        SwordFx.HitStop(0.12f, 0.05f);
        CameraShake.Shake(0.7f, 0.6f);
    }

    // ----------------------------------------------------------------- Ice Chamber
    void CastIceChamber(bool ult)
    {
        var s = new IceMirror.Settings
        {
            health = ult ? ultimateMirrorHealth : mirrorHealth,
            decayPerSecond = mirrorMeltPerSecond,
            smashDps = mirrorSmashPerSecond,
            smashRadius = 2.2f,
            needleDamage = needleDamage * Mult(ult),
            needleSpeed = 22f,
            fireInterval = throwInterval,
            range = cloneRange,
            owner = gameObject,
            followDistance = ult ? ultimateMirrorDistance : mirrorDistance,
            followSharpness = mirrorFollowSharpness,
            orbitDegreesPerSecond = ult ? ultimateMirrorOrbit : 0f,
        };
        Transform look = rig && rig.model ? rig.model : null;
        Vector3 fwd = Forward();
        int count = ult ? ultimateMirrorCount : 1;
        for (int i = 0; i < count; i++)
        {
            // one mirror: behind and to the right of you, out of the way; ultimate: a ring all around you
            Vector3 dir = count == 1 ? Quaternion.Euler(0f, mirrorAngle, 0f) * fwd : Quaternion.Euler(0f, 360f * i / count, 0f) * fwd;
            mirrors.Add(IceMirror.Spawn(transform, dir, look, s));
        }
        if (nextHeal < Time.time) nextHeal = Time.time + healInterval;
        CameraShake.Shake(0.1f, 0.2f);
    }

    private void Update()
    {
        if (PauseMenu.IsPaused) return;
        for (int i = 0; i < 3 && i < keys.Length; i++)
            if (keys[i] != KeyCode.None && Input.GetKeyDown(keys[i])) TryUse(i);

        // mirrors heal the player while any of them stands
        mirrors.RemoveAll(m => !m || !m.Alive);

        // the mirrors live on magic: 1 per second per clone (magicPerClonePerSecond); an empty meter shatters them all
        if (mirrors.Count > 0 && magicPerClonePerSecond > 0f)
        {
            if (!magic) magic = PlayerMagic.On(gameObject);
            if (!magic.Drain(magicPerClonePerSecond * mirrors.Count * Time.deltaTime)) BreakMirrors();
        }
        if (mirrors.Count > 0 && Time.time >= nextHeal)
        {
            nextHeal = Time.time + healInterval;
            if (health && !health.IsDead && healHearts > 0f)
            {
                var bar = FindAnyObjectByType<HeartHealthBar>();
                health.Heal(healHearts * (bar ? bar.healthPerHeart : 10f));
                PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(1.2f, 2f, 1.2f), new Color(0.5f, 1f, 0.7f), IceMirror.Ice, 30);
            }
        }
    }
}

/// <summary>A see-through ball of fire / light that swells and fades (explosions).</summary>
[AddComponentMenu("")]
public class Blast : MonoBehaviour
{
    Material mat;
    Light flash;
    Color color;
    float radius, age;
    const float Life = 0.45f;

    public static void Spawn(Vector3 centre, float radius, Color color)
    {
        var go = FxUtil.Shape(PrimitiveType.Sphere, "Blast", null, FxUtil.Unlit(color));
        go.transform.position = centre;
        var b = go.AddComponent<Blast>();
        b.color = color; b.radius = radius;
        b.mat = new Material(FxUtil.Unlit(new Color(color.r, color.g, color.b, 0.7f), transparent: true));
        go.GetComponent<MeshRenderer>().sharedMaterial = b.mat;
        b.flash = FxUtil.PointLight(go.transform, color, radius * 3f, 12f);
        go.transform.localScale = Vector3.zero;
    }

    private void Update()
    {
        age += Time.unscaledDeltaTime;
        float f = age / Life;
        if (f >= 1f) { Destroy(mat); Destroy(gameObject); return; }
        float grow = 1f - (1f - f) * (1f - f) * (1f - f);
        transform.localScale = Vector3.one * radius * 2f * grow;
        var c = color; c.a = 0.75f * (1f - f);
        mat.color = c;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        if (flash) flash.intensity = 12f * (1f - f);
    }
}
