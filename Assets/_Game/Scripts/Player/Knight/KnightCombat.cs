using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// The knight's attacks. Added by Knight Body (or Add Component > Player > Knight Combat).
///   SWORD (Left Mouse)
///     On the ground - a 7-hit COMBO: tap again within 1.5 s of the last hit to continue (hit 7 ends the combo).
///                     HOLD the button at any point = the combo ends with a STRONG attack:
///                       short hold -> HEAVY slam (sword overhead, slammed down in a wide arc)
///                       long hold  -> CHARGED lunge-slash (more charge = further and harder)
///     In the air    - an AIR COMBO of up to 5 hits; each hit hangs you in the air for a moment.
///                     After the 5th you free-fall until you land (same as after an air dash).
///   FIREBALL (Right Mouse) - hold to charge, release to throw:
///       small  (quick tap)       2 magic
///       medium (half charge)     5 magic, small chance to set the enemy on fire
///       big    (full charge)    10 magic, explodes, then fireballs are on an 8 s cooldown
///       keep holding a full charge for 3 s -> a GIANT fireball that explodes for 3x damage (also 8 s cooldown)
///   ULTIMATE (Tab, see Player Ultimate) - unlimited magic, no cooldown, every sword hit is a heavy hit with a
///       10% chance to stun.
/// Aim: toward the mouse cursor (top-down camera) or straight ahead (mouse-look camera).
/// Damages anything with Health (Rocklings, the Cinder Warden...), never the player.
/// </summary>
[AddComponentMenu("Player/Knight Combat")]
public class KnightCombat : MonoBehaviour
{
    enum State { Ready, SwordHeld, SwordCharging, LightWindup, LightStrike, HeavyWindup, HeavyStrike, ChargedLunge, MagicCharging, MagicRelease }

    [Header("Controls")]
    [Tooltip("Melee / melee combos.")]
    public KeyCode attackKey = KeyCode.Mouse0;
    [Tooltip("Extra melee buttons (None = off).")]
    public KeyCode swordKey = KeyCode.None;
    public KeyCode swordKeyAlt = KeyCode.None;
    [Tooltip("Magic (fireball).")]
    public KeyCode fireballKey = KeyCode.Mouse1;
    [Tooltip("Extra magic buttons (None = off).")]
    public KeyCode magicKey = KeyCode.None;
    public KeyCode magicKeyAlt = KeyCode.None;

    // scenes saved with the old Z / X layout are switched to left / right mouse once
    [SerializeField, HideInInspector] int controlsVersion;
    const int ControlsVersion = 2;

    void UpgradeControls()
    {
        if (controlsVersion >= ControlsVersion) return;
        controlsVersion = ControlsVersion;
        if (attackKey == KeyCode.Z) { attackKey = KeyCode.Mouse0; swordKey = KeyCode.None; swordKeyAlt = KeyCode.None; }
        if (fireballKey == KeyCode.X) { fireballKey = KeyCode.Mouse1; magicKey = KeyCode.None; magicKeyAlt = KeyCode.None; }
    }
    [Tooltip("Hold the attack button longer than this to end the combo with a strong attack.")]
    [Min(0.05f)] public float holdToCharge = 0.22f;

    [Header("Ground combo (tap)")]
    [Range(1, 7)] public int comboLength = 7;
    [Tooltip("Seconds after a hit in which the next tap continues the combo.")]
    [Min(0.1f)] public float comboWindow = 1.5f;
    [Min(0f)] public float lightDamage = 8f;
    [Tooltip("The last hit of the combo does this much more damage.")]
    [Min(1f)] public float lastHitMultiplier = 1.6f;
    [Min(0f)] public float lightKnockback = 3f;
    [Min(0.5f)] public float lightRange = 2.1f;
    [Range(10f, 360f)] public float lightArc = 130f;
    [Min(0.01f)] public float lightWindup = 0.07f;
    [Min(0.01f)] public float lightRecovery = 0.2f;
    [Tooltip("Small step forward with each hit (metres per second).")]
    [Min(0f)] public float lightStep = 3f;

    [Tooltip("During the ultimate every combo hit is a heavy hit. On = each one also provokes the Cinder Warden's " +
             "earthquake (like a real heavy attack). Off = only real heavy / full-charge attacks do.")]
    public bool ultimateHitsProvokeEarthquake = false;

    [Header("Air combo")]
    [Range(1, 10)] public int airComboLength = 5;
    [Tooltip("Seconds each air hit holds you up.")]
    [Min(0.05f)] public float airHang = 0.32f;

    [Header("Heavy attack (short hold)")]
    [Min(0f)] public float heavyDamage = 18f;
    [Min(0f)] public float heavyKnockback = 7f;
    [Tooltip("Reach of the slam (metres).")]
    [Min(0.5f)] public float heavyRange = 2.4f;
    [Tooltip("Width of the slam (degrees, centred in front).")]
    [Range(10f, 360f)] public float heavyArc = 140f;
    [Min(0.05f)] public float heavyWindup = 0.3f;
    [Min(0f)] public float heavyRecovery = 0.4f;
    [Tooltip("Tell the Cinder Warden this was a strong attack (it answers with its earthquake).")]
    public bool heavyCountsAsStrong = true;

    [Header("Charged sword attack (long hold)")]
    [Tooltip("Seconds to reach full charge.")]
    [Min(0.1f)] public float swordChargeTime = 1.2f;
    [Tooltip("Released with less charge than this = heavy slam; more = charged lunge.")]
    [Range(0f, 1f)] public float lungeAbove = 0.35f;
    [Tooltip("Damage at minimum / full charge.")]
    public Vector2 chargedDamage = new Vector2(14f, 40f);
    [Tooltip("Lunge distance at minimum / full charge (metres).")]
    public Vector2 lungeDistance = new Vector2(2f, 5f);
    [Min(0.05f)] public float lungeTime = 0.28f;
    [Tooltip("Width of the sweeping slash (metres).")]
    [Min(0.3f)] public float slashRadius = 1.6f;
    [Min(0f)] public float chargedKnockback = 9f;
    [Min(0f)] public float chargedRecovery = 0.35f;
    [Tooltip("A full-charge slash also counts as a strong attack.")]
    public bool fullChargeCountsAsStrong = true;

    [Header("Fireball (hold to charge)")]
    [Tooltip("Seconds to reach full charge.")]
    [Min(0.1f)] public float magicChargeTime = 1.5f;
    [Tooltip("Magic cost: small / medium / full charge.")]
    public Vector3 fireballCost = new Vector3(2f, 5f, 10f);
    [Tooltip("Damage: small / medium / full charge.")]
    public Vector3 fireballDamage = new Vector3(10f, 20f, 35f);
    [Tooltip("Size in metres: small / medium / full charge.")]
    public Vector3 fireballSize = new Vector3(0.3f, 0.5f, 0.8f);
    [Tooltip("Speed: small / medium / full charge.")]
    public Vector3 fireballSpeed = new Vector3(16f, 18f, 20f);
    [Tooltip("Chance (0-1) to set the enemy on fire: small / medium / full charge.")]
    public Vector3 burnChance = new Vector3(0f, 0.2f, 0f);
    [Tooltip("Burn damage per second, and how long it burns.")]
    public Vector2 burn = new Vector2(4f, 4f);
    [Tooltip("Explosion radius of a full-charge fireball.")]
    [Min(0f)] public float fullChargeBurst = 2.5f;
    [Tooltip("Seconds before you can throw fireballs again after a full-charge (or giant) one.")]
    [Min(0f)] public float fullChargeCooldown = 8f;

    [Header("Giant fireball (hold a full charge)")]
    [Tooltip("Seconds to keep holding a full charge before the giant fireball fires by itself.")]
    [Min(0.1f)] public float giantAfter = 3f;
    [Tooltip("Damage = full-charge damage x this.")]
    [Min(1f)] public float giantDamageMultiplier = 3f;
    [Min(0.1f)] public float giantSize = 1.8f;
    [Min(1f)] public float giantSpeed = 12f;
    [Min(0f)] public float giantBurst = 5f;
    [Tooltip("Chance (0-1) the giant fireball sets enemies on fire.")]
    [Range(0f, 1f)] public float giantBurnChance = 0.5f;
    [Min(0f)] public float magicKnockback = 5f;
    [Min(0f)] public float magicRecovery = 0.3f;
    public Color fireColor = new Color(1f, 0.45f, 0.08f);

    [Header("Fireball lock-on")]
    [Tooltip("Fireballs lock on to an enemy automatically (marked with a ring) and home in on it.")]
    public bool autoLockRanged = true;
    [Tooltip("How far away an enemy can be locked on to (metres).")]
    [Min(1f)] public float lockRange = 22f;
    [Tooltip("Enemies within this angle of where you're aiming are preferred (degrees either side). " +
             "If none are, the closest enemy anywhere in range is used.")]
    [Range(10f, 180f)] public float lockPreferAngle = 70f;
    [Tooltip("Only lock on to enemies you can actually see (not behind walls).")]
    public bool lockNeedsLineOfSight = true;
    [Tooltip("How sharply a locked fireball curves toward its target (degrees per second, 0 = flies straight at where it was).")]
    [Min(0f)] public float homing = 280f;
    public Color lockColor = new Color(1f, 0.35f, 0.15f);

    [Header("Drama (sword effects)")]
    [Tooltip("Slash arcs, blade trail, impact flashes and ground cracks.")]
    public bool slashEffects = true;
    [Tooltip("Seconds the game freezes when a combo hit lands (heavier attacks freeze longer). 0 = off.")]
    [Range(0f, 0.2f)] public float hitStop = 0.05f;
    public Color slashColor = new Color(1f, 0.92f, 0.65f);
    public Color ultimateSlashColor = new Color(0.45f, 0.85f, 1f);

    [Header("Moving while attacking")]
    [Tooltip("Walk speed while charging (fraction of normal).")]
    [Range(0f, 1f)] public float chargingMoveSpeed = 0.35f;

    /// <summary>Busy with an attack right now (no shielding / dodging).</summary>
    public bool IsAttacking => state != State.Ready;
    /// <summary>Seconds until fireballs can be thrown again (0 = ready).</summary>
    public float FireballCooldownLeft => Mathf.Max(0f, fireballReadyAt - Time.time);

    KnightRig rig;
    KnightBody body;
    PlayerMovement movement;
    PlayerDefense defense;
    PlayerMagic magic;
    PlayerUltimate ultimate;
    Rigidbody rb;
    State state;
    float stateTime, charge, pressTime = -1f, lastHitEnd = -99f, fireballReadyAt, fullHeld;
    int comboStep, airHits, maxTier;
    bool buffered, airAttack, gravityOff, lightLanded;
    Vector3 aim = Vector3.forward, lungeDir;
    float lungeDist;
    MagicBolt orb;
    Light swordGlow;
    float baseWalk, baseSprint;
    bool speedChanged, movementOff;
    float nextSparkle;
    readonly HashSet<Health> hitThisSwing = new HashSet<Health>();
    readonly Collider[] overlap = new Collider[48];

    bool UltimateOn => ultimate && ultimate.IsActive;
    bool Grounded => !movement || movement.IsGrounded;

    private void OnValidate() => UpgradeControls();

    private void Start()
    {
        UpgradeControls();
        rig = GetComponent<KnightRig>();
        body = GetComponent<KnightBody>();
        movement = GetComponent<PlayerMovement>();
        if (!TryGetComponent(out defense)) defense = gameObject.AddComponent<PlayerDefense>();   // shield / dodge on Left Shift
        magic = PlayerMagic.On(gameObject);
        ultimate = PlayerUltimate.On(gameObject);
        rb = GetComponent<Rigidbody>();
        if (slashEffects && body && body.swordTip) trail = SwordFx.AddTrail(body.swordTip, slashColor, 0.32f);
    }

    // ===================================================================== drama
    TrailRenderer trail;
    bool lungeHitStopDone;

    Color SlashColor => UltimateOn ? ultimateSlashColor : slashColor;
    Vector3 Chest => transform.position + Vector3.up * 0.25f;

    // each combo swing's arc: tilt (degrees, 90 = vertical), sweep direction, arc size, radius, width
    static readonly (float tilt, bool cw, float arc, float radius, float width)[] Swings =
    {
        ( 15f, false, 150f, 1.9f, 0.55f),   // 1 forehand, right to left
        (-15f, true,  150f, 1.9f, 0.55f),   // 2 backhand, left to right
        ( 90f, false, 140f, 1.9f, 0.6f ),   // 3 overhead chop, top to bottom
        (  0f, false,  35f, 2.4f, 0.35f),   // 4 thrust: a narrow stab
        ( 90f, true,  140f, 1.9f, 0.6f ),   // 5 rising slash, bottom to top
        (  5f, false, 330f, 2.0f, 0.6f ),   // 6 spinning sweep all round
        ( 90f, false, 170f, 2.6f, 0.95f),   // 7 two-handed finisher
    };

    void SwingArc(int variant, bool big)
    {
        if (!slashEffects) return;
        var s = Swings[Mathf.Clamp(variant, 0, Swings.Length - 1)];
        float scale = big ? 1.25f : 1f;
        SwordFx.Slash(Chest, Quaternion.LookRotation(aim) * Quaternion.Euler(0f, 0f, s.tilt), s.radius * scale, s.arc, s.width * scale,
                      SlashColor, 0.24f, s.cw);
    }

    void UpdateTrail()
    {
        if (!trail) return;
        bool swinging = state == State.LightWindup || state == State.LightStrike || state == State.HeavyWindup ||
                        state == State.HeavyStrike || state == State.ChargedLunge || (state == State.SwordCharging && charge >= 0.99f);
        trail.emitting = swinging;
        Color c = state == State.SwordCharging || state == State.ChargedLunge ? new Color(1f, 0.75f, 0.3f) : SlashColor;
        if (c != trailColor) { trailColor = c; SwordFx.SetTrailColor(trail, c); }
    }

    Color trailColor;

    // ===================================================================== fireball lock-on
    Health lockTarget;
    LockOnMarker marker;
    readonly Collider[] lockBuffer = new Collider[96];

    /// <summary>Combined bounds of something's colliders (or renderers), for aiming at its middle.</summary>
    public static Bounds BoundsOf(Transform t)
    {
        bool any = false;
        var b = new Bounds(t.position + Vector3.up, Vector3.one);
        foreach (var c in t.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger) continue;
            if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
        }
        if (any) return b;
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    Vector3 CentreOf(Health h) => BoundsOf(h.transform).center;

    bool CanSee(Health h, Vector3 from)
    {
        if (!lockNeedsLineOfSight) return true;
        Vector3 to = CentreOf(h) - from;
        var hits = Physics.RaycastAll(from, to.normalized, to.magnitude, ~0, QueryTriggerInteraction.Ignore);
        foreach (var hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;               // ourselves
            var other = hit.collider.GetComponentInParent<Health>();
            if (other) continue;                                                      // the target / other enemies don't block it
            return false;                                                             // a wall / floor in the way
        }
        return true;
    }

    // picks the best enemy: alive, in range, visible; those near the aim direction win, then the closest
    Health FindLockTarget()
    {
        Vector3 from = MagicPoint();
        int n = Physics.OverlapSphereNonAlloc(transform.position, lockRange, lockBuffer, ~0, QueryTriggerInteraction.Ignore);
        Health best = null;
        float bestScore = float.MaxValue;
        var seen = new HashSet<Health>();
        for (int i = 0; i < n; i++)
        {
            var h = Enemy(lockBuffer[i]);
            if (!h || !seen.Add(h)) continue;
            Vector3 to = h.transform.position - transform.position; to.y = 0f;
            float dist = to.magnitude;
            if (dist > lockRange) continue;
            float angle = dist > 0.01f ? Vector3.Angle(aim, to) : 0f;
            float score = dist * (1f + angle / 45f) + (angle > lockPreferAngle ? 1000f : 0f);
            if (h == lockTarget) score *= 0.7f;                                      // sticky: don't flicker between two
            if (score >= bestScore || !CanSee(h, from)) continue;
            best = h; bestScore = score;
        }
        return best;
    }

    /// <summary>The enemy a lock-on shot would fly at right now (null if none). Used by the abilities.</summary>
    public Health FindTarget() => autoLockRanged ? FindLockTarget() : null;

    void UpdateLock()
    {
        if (!autoLockRanged) { ClearLock(); return; }
        lockTarget = FindLockTarget();
        if (!marker) marker = LockOnMarker.Create(lockColor);
        marker.Show(lockTarget);
        if (!lockTarget) return;
        Vector3 to = lockTarget.transform.position - transform.position; to.y = 0f;
        if (to.sqrMagnitude > 0.01f) aim = to.normalized;                              // face the target
        if (rig) rig.aimDirection = aim;
    }

    void ClearLock()
    {
        lockTarget = null;
        if (marker) marker.Show(null);
    }

    private void OnDestroy() { if (marker) Destroy(marker.gameObject); }

    // the floor under a point (ignores the player), for ground cracks / shockwaves
    Vector3 GroundBelow(Vector3 p)
    {
        var hits = Physics.RaycastAll(p + Vector3.up, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; Vector3 at = p + Vector3.down;
        foreach (var hit in hits)
            if (!hit.collider.transform.IsChildOf(transform) && !hit.collider.GetComponentInParent<Health>() && hit.distance < best)
            { best = hit.distance; at = hit.point; }
        return at;
    }

    private void LateUpdate() => UpdateTrail();

    void HitFx(Health h, float stop)
    {
        if (!slashEffects) return;
        SwordFx.Impact(h.transform.position + Vector3.up * 0.8f, SlashColor, 0.7f);
        if (hitStop > 0f) SwordFx.HitStop(stop);
    }

    private void OnDisable() { EndAttack(); }

    // ===================================================================== input / states
    private void Update()
    {
        if (PauseMenu.IsPaused) return;
        if (PlayerStun.IsStunnedNow(gameObject)) { if (state != State.Ready) EndAttack(); return; }
        float dt = Time.deltaTime;
        stateTime += dt;
        if (Grounded && state != State.LightStrike && state != State.LightWindup) airHits = 0;

        bool swordDown = Pressed(attackKey, swordKey, swordKeyAlt), swordHeld = Held(attackKey, swordKey, swordKeyAlt);
        bool magicDown = Pressed(fireballKey, magicKey, magicKeyAlt), magicHeld = Held(fireballKey, magicKey, magicKeyAlt);
        if (swordDown) { pressTime = Time.time; if (state == State.LightWindup || state == State.LightStrike) buffered = true; }
        if (state == State.Ready && defense && defense.Busy) return;

        switch (state)
        {
            case State.Ready:
                if (swordDown || buffered) { buffered = false; StartSword(); }   // (buffered = tapped during the last hit)
                else if (magicDown) BeginMagic();
                break;

            case State.SwordHeld:                 // tap (combo hit) or hold (strong finisher)?
                UpdateAim();
                if (!swordHeld) BeginLight(false);
                else if (Time.time - pressTime >= holdToCharge) BeginSwordCharge();
                break;

            case State.SwordCharging:
                UpdateAim();
                charge = Mathf.Clamp01(stateTime / swordChargeTime);
                rig.charge = charge;
                ChargeGlow(charge);
                if (!swordHeld)
                {
                    if (charge < lungeAbove) BeginHeavy();
                    else BeginLunge();
                }
                break;

            case State.LightWindup:
                if (stateTime >= lightWindup) { Go(State.LightStrike); rig.SetPose(KnightRig.Pose.LightStrike); lightLanded = false; }
                break;

            case State.LightStrike:
                if (!lightLanded) { lightLanded = true; LightHit(); }
                if (stateTime >= Mathf.Max(lightRecovery, airAttack ? airHang - lightWindup : 0f)) EndLight();
                break;

            case State.HeavyWindup:
                if (stateTime >= heavyWindup)
                {
                    Go(State.HeavyStrike);
                    rig.SetPose(KnightRig.Pose.HeavyStrike);
                    SwingArc(6, true);                        // a huge vertical crescent as the sword comes down
                }
                else if (slashEffects && body && body.swordTip && Time.time >= nextSparkle)
                {   // power gathering on the raised blade
                    nextSparkle = Time.time + 0.04f;
                    PlaceholderSparkle.Spawn(body.swordTip.position, Vector3.one * 0.5f, SlashColor, Color.white, 4);
                }
                break;

            case State.HeavyStrike:
                if (!heavyLanded && stateTime >= 0.06f) { heavyLanded = true; HeavyHit(); }   // as the sword comes down
                if (stateTime >= 0.15f + heavyRecovery) EndAttack();
                break;

            case State.ChargedLunge:
                if (stateTime >= lungeTime + chargedRecovery) EndAttack();
                else if (stateTime >= lungeTime) StopLungeMotion();
                break;

            case State.MagicCharging:
                UpdateMagicCharge(magicHeld, dt);
                break;

            case State.MagicRelease:
                if (stateTime >= magicRecovery) EndAttack();
                break;
        }
    }

    private void FixedUpdate()
    {
        if (!rb) return;
        if (gravityOff) rb.linearVelocity = new Vector3(rb.linearVelocity.x * 0.8f, 0f, rb.linearVelocity.z * 0.8f);   // air combo hang
        if (state != State.ChargedLunge || stateTime >= lungeTime) return;
        // drive the lunge ourselves (Player Movement is paused for it)
        Vector3 v = lungeDir * (lungeDist / lungeTime);
        rb.linearVelocity = new Vector3(v.x, rb.linearVelocity.y, v.z);
        SlashHits();
    }

    void StartSword()
    {
        if (!Grounded)
        {
            // air combo: straight into a hit (no hold check in the air)
            if ((defense && defense.FreeFalling) || airHits >= airComboLength) return;
            UpdateAim();
            BeginLight(true);
            return;
        }
        Go(State.SwordHeld);
        UpdateAim();
    }

    // ===================================================================== light combo (ground + air)
    void BeginLight(bool air)
    {
        airAttack = air;
        if (!air && Time.time - lastHitEnd > comboWindow) comboStep = 0;   // too slow: combo starts over
        int variant = air ? new[] { 0, 1, 2, 4, 6 }[airHits % 5] : comboStep;
        if (air)
        {
            airHits++;
            if (rb) { rb.useGravity = false; gravityOff = true; rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z); }
        }
        hitThisSwing.Clear();
        rig.lightVariant = variant;
        rig.SetPose(KnightRig.Pose.LightWindup);
        Go(State.LightWindup);
        SetMovement(air ? 1f : 0.25f);
    }

    void LightHit()
    {
        bool last = !airAttack && comboStep == comboLength - 1;
        bool asHeavy = UltimateOn;                        // ultimate: every hit is a heavy hit
        float dmg = asHeavy ? heavyDamage : lightDamage;
        if (last || (airAttack && airHits == airComboLength)) dmg *= lastHitMultiplier;
        float push = asHeavy ? heavyKnockback : lightKnockback * (last ? 2f : 1f);
        float range = asHeavy ? Mathf.Max(lightRange, heavyRange) : lightRange;

        Vector3 centre = transform.position;
        int n = Physics.OverlapSphereNonAlloc(centre, range, overlap, ~0, QueryTriggerInteraction.Ignore);
        int landed = 0;
        for (int i = 0; i < n; i++)
        {
            var h = Enemy(overlap[i]);
            if (!h || hitThisSwing.Contains(h)) continue;
            Vector3 to = h.transform.position - centre; to.y = 0f;
            if (to.sqrMagnitude > 0.01f && Vector3.Angle(aim, to) > lightArc * 0.5f) continue;
            hitThisSwing.Add(h);
            Damage(h, dmg, push, to);
            if (asHeavy && ultimateHitsProvokeEarthquake) TellStrong(h);
            UltimateStun(h);
            landed++;
            PlaceholderSparkle.Spawn(h.transform.position + Vector3.up, Vector3.one * 0.35f, Color.white,
                                     asHeavy ? new Color(0.5f, 0.85f, 1f) : new Color(1f, 0.9f, 0.6f), 10);
            HitFx(h, 0f);
        }

        // drama: the crescent of the swing, a freeze-frame when it connects, and a ground blast on the finisher
        SwingArc(rig ? rig.lightVariant : comboStep, last || asHeavy);
        if (landed > 0 && hitStop > 0f) SwordFx.HitStop(hitStop * (last ? 2.2f : asHeavy ? 1.4f : 1f));
        if (landed > 0) CameraShake.Shake(last ? 0.22f : 0.06f, last ? 0.2f : 0.08f);
        if (last && slashEffects)
        {
            Vector3 ground = GroundBelow(transform.position + aim * 1.4f);
            ShockwaveRing.Spawn(ground, 2.4f, SlashColor, 0.45f);
            GroundBurstEffect.Rocks(ground, 0.8f, null, 6);
        }
        // a short step into the swing (ground only)
        if (!airAttack && rb && lightStep > 0f) rb.linearVelocity = new Vector3(aim.x * lightStep, rb.linearVelocity.y, aim.z * lightStep);
        if (body && body.swordTip)
            PlaceholderSparkle.Spawn(body.swordTip.position, Vector3.one * 0.4f, asHeavy ? new Color(0.5f, 0.85f, 1f) : new Color(1f, 0.95f, 0.8f), Color.white, 6);
    }

    void EndLight()
    {
        bool air = airAttack;
        lastHitEnd = Time.time;
        if (!air) comboStep = (comboStep + 1) % comboLength;     // after the 7th hit the combo starts over
        RestoreGravity();
        if (air && airHits >= airComboLength && defense) defense.StartFreeFall();
        EndAttack(keepCombo: true);
    }

    void RestoreGravity()
    {
        if (!gravityOff) return;
        gravityOff = false;
        if (rb) rb.useGravity = true;
    }

    // ===================================================================== heavy
    bool heavyLanded;

    void BeginHeavy()
    {
        if (swordGlow) Destroy(swordGlow.gameObject);
        Go(State.HeavyWindup);
        hitThisSwing.Clear();
        heavyLanded = false;
        comboStep = 0;
        rig.SetPose(KnightRig.Pose.HeavyWindup);
        SetMovement(0f);
    }

    void HeavyHit()
    {
        int landed = 0;
        Vector3 centre = transform.position;
        int n = Physics.OverlapSphereNonAlloc(centre, heavyRange, overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = Enemy(overlap[i]);
            if (!h || hitThisSwing.Contains(h)) continue;
            Vector3 to = h.transform.position - centre; to.y = 0f;
            if (to.sqrMagnitude > 0.01f && Vector3.Angle(aim, to) > heavyArc * 0.5f) continue;
            hitThisSwing.Add(h);
            Damage(h, heavyDamage * (UltimateOn ? 1.5f : 1f), heavyKnockback, to);
            if (heavyCountsAsStrong) TellStrong(h);
            UltimateStun(h);
            HitFx(h, 0f);
            landed++;
        }
        // the slam: dust and rock chunks thrown up, a shockwave racing out, a hard freeze-frame and shake
        Vector3 impact = GroundBelow(transform.position + aim * 1.6f);
        PlaceholderSparkle.Spawn(impact + Vector3.up * 0.2f, new Vector3(1.6f, 0.3f, 1.6f), new Color(1f, 0.9f, 0.6f), Color.white, 40);
        if (slashEffects)
        {
            ShockwaveRing.Spawn(impact, heavyRange * 1.3f, SlashColor, 0.5f);
            GroundBurstEffect.Spawn(impact, 0.9f, 0.25f, null, 10);
        }
        if (landed > 0 && hitStop > 0f) SwordFx.HitStop(hitStop * 2.4f);
        CameraShake.Shake(landed > 0 ? 0.32f : 0.22f, 0.28f);
    }

    // ===================================================================== charged sword
    void BeginSwordCharge()
    {
        Go(State.SwordCharging);
        charge = 0f;
        rig.SetPose(KnightRig.Pose.SwordCharge);
        SetMovement(chargingMoveSpeed);
        if (body && body.swordTip)
        {
            var go = new GameObject("Sword Glow");
            go.transform.SetParent(body.swordTip, false);
            swordGlow = go.AddComponent<Light>();
            swordGlow.type = LightType.Point; swordGlow.color = new Color(1f, 0.85f, 0.5f);
            swordGlow.range = 3f; swordGlow.intensity = 0f; swordGlow.shadows = LightShadows.None;
        }
    }

    void ChargeGlow(float c)
    {
        if (swordGlow) { swordGlow.intensity = c * 4f; swordGlow.range = 2f + c * 3f; }
        if (body && body.swordTip && Time.time >= nextSparkle)
        {
            nextSparkle = Time.time + Mathf.Lerp(0.3f, 0.08f, c);
            PlaceholderSparkle.Spawn(body.swordTip.position, Vector3.one * 0.25f, new Color(1f, 0.85f, 0.4f), Color.white,
                                     c >= 1f ? 10 : 4);
        }
    }

    void BeginLunge()
    {
        lungeDir = aim;
        lungeDist = Mathf.Lerp(lungeDistance.x, lungeDistance.y, charge);
        hitThisSwing.Clear();
        comboStep = 0;
        Go(State.ChargedLunge);
        rig.SetPose(KnightRig.Pose.SwordRelease);
        if (movement && movement.enabled) { movement.enabled = false; movementOff = true; }
        if (swordGlow) Destroy(swordGlow.gameObject);
        if (body && body.swordTip)
            PlaceholderSparkle.Spawn(body.swordTip.position, Vector3.one * 0.6f, new Color(1f, 0.85f, 0.4f), Color.white, 30);
        lungeHitStopDone = false;
        if (slashEffects)
        {   // a wide sweeping crescent; a full charge also blasts a shockwave from the start point
            SwordFx.Slash(Chest + lungeDir * 0.6f, Quaternion.LookRotation(lungeDir) * Quaternion.Euler(0f, 0f, -10f),
                          slashRadius + 0.9f * (1f + charge), 200f, 0.6f + 0.5f * charge,
                          charge >= 0.99f ? new Color(1f, 0.75f, 0.3f) : SlashColor, 0.3f, false);
            if (charge >= 0.99f) ShockwaveRing.Spawn(GroundBelow(transform.position), 2.5f, new Color(1f, 0.75f, 0.3f), 0.4f);
            CameraShake.Shake(0.08f + 0.12f * charge, 0.2f);
        }
    }

    void SlashHits()
    {
        Vector3 centre = transform.position + lungeDir * 1.0f;
        int n = Physics.OverlapSphereNonAlloc(centre, slashRadius, overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = Enemy(overlap[i]);
            if (!h || !hitThisSwing.Add(h)) continue;
            Vector3 push = h.transform.position - transform.position; push.y = 0f;
            Damage(h, Mathf.Lerp(chargedDamage.x, chargedDamage.y, charge), chargedKnockback * Mathf.Lerp(0.6f, 1f, charge), push);
            if (fullChargeCountsAsStrong && (charge >= 0.99f || UltimateOn)) TellStrong(h);
            UltimateStun(h);
            PlaceholderSparkle.Spawn(h.transform.position + Vector3.up, Vector3.one * 0.5f, Color.white, new Color(1f, 0.85f, 0.4f), 20);
            HitFx(h, 0f);
            if (!lungeHitStopDone && hitStop > 0f) { lungeHitStopDone = true; SwordFx.HitStop(hitStop * (1.2f + charge)); }
        }
    }

    void StopLungeMotion()
    {
        if (rb) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
        if (movementOff && movement) { movement.enabled = true; movementOff = false; }
        SetMovement(0.3f);
    }

    // ===================================================================== fireball
    // charge 0..1: under 1/3 = small, under full = medium, full = big; held full for giantAfter s = giant
    int TierOf(float c) => c >= 0.999f ? 2 : c >= 0.34f ? 1 : 0;

    void BeginMagic()
    {
        bool cooling = FireballCooldownLeft > 0f && !UltimateOn;
        maxTier = !magic ? -1 : magic.Has(fireballCost.z) ? 2 : magic.Has(fireballCost.y) ? 1 : magic.Has(fireballCost.x) ? 0 : -1;
        if (cooling || maxTier < 0)
        {
            // on cooldown / not enough magic: a little puff of smoke
            Vector3 p = MagicPoint();
            PlaceholderSparkle.Spawn(p, Vector3.one * 0.3f, new Color(0.45f, 0.42f, 0.4f), fireColor, 8);
            return;
        }
        UpdateAim();
        UpdateLock();
        Go(State.MagicCharging);
        charge = 0f;
        fullHeld = 0f;
        rig.SetPose(KnightRig.Pose.MagicCharge);
        SetMovement(chargingMoveSpeed);
        orb = MagicBolt.CreateOrb(MagicPoint(), fireColor);
        orb.fire = true;
        orb.SetSize(fireballSize.x);
    }

    void UpdateMagicCharge(bool held, float dt)
    {
        UpdateAim();
        UpdateLock();
        float cap = maxTier >= 2 ? 1f : maxTier == 1 ? 0.98f : 0.33f;        // can't charge past what you can pay for
        charge = Mathf.Min(Mathf.Clamp01(stateTime / magicChargeTime), cap);
        int tier = TierOf(charge);
        if (tier == 2) fullHeld += dt;
        float giantT = tier == 2 ? Mathf.Clamp01(fullHeld / giantAfter) : 0f;
        rig.charge = charge;

        if (orb)
        {
            orb.transform.position = MagicPoint() + Vector3.up * giantT * 0.6f;
            float size = Mathf.Lerp(fireballSize.x, fireballSize.z, charge);
            if (giantT > 0f) size = Mathf.Lerp(fireballSize.z, giantSize, giantT * giantT);
            float throb = 1f + (0.06f + 0.1f * giantT) * Mathf.Sin(Time.time * (18f + 20f * giantT));
            orb.SetSize(size * throb);
            if (Time.time >= nextSparkle)
            {
                nextSparkle = Time.time + Mathf.Lerp(0.15f, 0.04f, Mathf.Max(charge, giantT));
                PlaceholderSparkle.Spawn(orb.transform.position, Vector3.one * size, fireColor, new Color(1f, 0.9f, 0.4f), 3 + tier * 2);
            }
        }

        if (tier == 2 && fullHeld >= giantAfter) { ReleaseMagic(giant: true); return; }
        if (!held) ReleaseMagic(giant: false);
    }

    void ReleaseMagic(bool giant)
    {
        int tier = TierOf(charge);
        float cost = giant ? fireballCost.z : fireballCost[tier];
        if (!orb || !magic || !magic.TrySpend(cost))
        {
            if (orb) Destroy(orb.gameObject);
            EndAttack();
            return;
        }
        float dmg = giant ? fireballDamage.z * giantDamageMultiplier : fireballDamage[tier];
        float speed = giant ? giantSpeed : fireballSpeed[tier];
        float size = giant ? giantSize : fireballSize[tier];
        float burst = giant ? giantBurst : tier == 2 ? fullChargeBurst : 0f;
        orb.SetSize(size);
        orb.SetBurn(giant ? giantBurnChance : burnChance[tier], burn.x, burn.y);
        // locked on: fly straight at the enemy's middle and keep curving toward it; otherwise straight ahead
        Vector3 dir = aim;
        if (lockTarget && !lockTarget.IsDead)
        {
            Vector3 centre = CentreOf(lockTarget);
            dir = (centre - orb.transform.position).normalized;
            orb.SetHoming(lockTarget, centre - lockTarget.transform.position, homing);
        }
        orb.Fire(dir, speed, dmg, magicKnockback * (giant ? 2f : 1f), size * 0.6f, burst, giant ? 5f : 3f, gameObject);
        orb = null;
        ClearLock();
        if ((tier == 2 || giant) && !UltimateOn) fireballReadyAt = Time.time + fullChargeCooldown;
        if (giant) CameraShake.Shake(0.2f, 0.25f);
        Go(State.MagicRelease);
        rig.SetPose(KnightRig.Pose.MagicRelease);
    }

    Vector3 MagicPoint() => body && body.magicPoint ? body.magicPoint.position : transform.position + aim * 0.6f + Vector3.up;

    // ===================================================================== helpers
    void Go(State s) { state = s; stateTime = 0f; }

    void EndAttack() => EndAttack(false);

    void EndAttack(bool keepCombo)
    {
        if (orb) { Destroy(orb.gameObject); orb = null; }
        ClearLock();
        if (swordGlow) { Destroy(swordGlow.gameObject); swordGlow = null; }
        RestoreGravity();
        if (movementOff && movement)
        {
            movement.enabled = true;
            // stunned mid-lunge: hand it to the stun so it stays off until the stun ends
            if (TryGetComponent(out PlayerStun s) && s.IsStunned) s.KeepOff(movement);
        }
        movementOff = false;
        SetMovement(1f);
        charge = 0f;
        if (!keepCombo) buffered = false;
        if (rig) { rig.charge = 0f; rig.SetPose(KnightRig.Pose.None); }
        state = State.Ready;
        stateTime = 0f;
    }

    // scales Player Movement's walk/sprint speed (1 = normal)
    void SetMovement(float factor)
    {
        if (!movement) return;
        if (!speedChanged) { baseWalk = movement.walkSpeed; baseSprint = movement.sprintSpeed; speedChanged = true; }
        movement.walkSpeed = baseWalk * factor;
        movement.sprintSpeed = baseSprint * factor;
        if (factor >= 1f) speedChanged = false;
    }

    void UpdateAim()
    {
        Vector3 dir = Vector3.zero;
        var cam = Camera.main;
        if (cam && Cursor.lockState != CursorLockMode.Locked)
        {
            // top-down: aim at the point on the floor under the mouse
            var plane = new Plane(Vector3.up, transform.position);
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            if (plane.Raycast(ray, out float d)) dir = ray.GetPoint(d) - transform.position;
        }
        else if (cam) dir = cam.transform.forward;
        // holding an arrow key aims that way instead (handy with the keyboard-only controls)
        if (movement && movement.MoveDirection != Vector3.zero) dir = movement.MoveDirection;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.04f) aim = dir.normalized;
        if (rig) rig.aimDirection = aim;
    }

    Health Enemy(Collider c)
    {
        var h = c.GetComponentInParent<Health>();
        if (!h || h.IsDead || h.friendly || h.transform.IsChildOf(transform)) return null;   // never ourselves / our mirrors
        return h;
    }

    void Damage(Health h, float dmg, float push, Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) dir = aim;
        h.TakeHit(new HitInfo { damage = dmg, poiseDamage = dmg, knockback = dir.normalized * push, point = h.transform.position + Vector3.up, source = gameObject });
    }

    // ultimate: each sword hit has a small chance to stun
    void UltimateStun(Health h)
    {
        if (!UltimateOn || h.IsDead) return;
        if (Random.value < ultimate.stunChance) EnemyStatus.Stun(h, ultimate.stunSeconds);
    }

    static void TellStrong(Health h)
    {
        var w = h.GetComponent<CinderWarden>();
        if (w) w.ReactToStrongAttack();
    }

    bool Pressed(KeyCode a, KeyCode b, KeyCode c)
    {
        foreach (var k in new[] { a, b, c })
        {
            if (!Input.GetKeyDown(k)) continue;
            // ignore mouse clicks on the HUD (skill buttons, mini-map menu)
            if (IsMouse(k) && EventSystem.current && EventSystem.current.IsPointerOverGameObject()) continue;
            return true;
        }
        return false;
    }

    static bool Held(KeyCode a, KeyCode b, KeyCode c) => Input.GetKey(a) || Input.GetKey(b) || Input.GetKey(c);
    static bool IsMouse(KeyCode k) => k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6;

    // fireball cooldown readout above the HUD
    private void OnGUI()
    {
        float left = FireballCooldownLeft;
        if (left <= 0f || UltimateOn) return;
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 18 };
        var r = new Rect(Screen.width * 0.5f - 160f, Screen.height - 70f, 320f, 30f);
        style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), $"FIREBALL RECHARGING  {left:0.0}s", style);
        style.normal.textColor = new Color(1f, 0.6f, 0.2f);
        GUI.Label(r, $"FIREBALL RECHARGING  {left:0.0}s", style);
    }
}
