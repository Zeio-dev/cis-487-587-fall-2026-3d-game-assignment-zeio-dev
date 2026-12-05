using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// The knight's attacks. Added by Knight Body (or Add Component > Player > Knight Combat).
///   SWORD (Left Mouse / J)
///     - Tap  = HEAVY ATTACK: sword raised overhead, then slammed down hitting a wide arc in front.
///              Counts as a strong attack (the Cinder Warden answers it with its earthquake).
///     - Hold = CHARGED ATTACK: the sword is drawn back and glows brighter (you move slowly);
///              release to lunge forward with a sweeping slash. More charge = further and harder.
///   MAGIC (Right Mouse / K)
///     - Hold = CHARGED MAGIC SHOT: an orb grows in your left hand; release to fire it where you aim.
///              More charge = bigger, faster, more damage and more Magic used. Full charge bursts on impact.
///              Uses the Player Magic gauge (crystals refill it); not enough magic = it fizzles.
/// Aim: toward the mouse cursor (top-down camera) or straight ahead (mouse-look camera).
/// Damages anything with Health (Rocklings, the Cinder Warden...), never the player.
/// </summary>
[AddComponentMenu("Player/Knight Combat")]
public class KnightCombat : MonoBehaviour
{
    enum State { Ready, SwordHeld, SwordCharging, HeavyWindup, HeavyStrike, ChargedLunge, MagicCharging, MagicRelease, Recover }

    [Header("Controls")]
    public KeyCode swordKey = KeyCode.Mouse0;
    public KeyCode swordKeyAlt = KeyCode.J;
    public KeyCode magicKey = KeyCode.Mouse1;
    public KeyCode magicKeyAlt = KeyCode.K;
    [Tooltip("Hold the sword button longer than this to charge instead of doing a heavy attack.")]
    [Min(0.05f)] public float holdToCharge = 0.22f;

    [Header("Heavy attack (tap sword)")]
    [Min(0f)] public float heavyDamage = 18f;
    [Min(0f)] public float heavyKnockback = 7f;
    [Tooltip("Reach of the slam (metres).")]
    [Min(0.5f)] public float heavyRange = 2.4f;
    [Tooltip("Width of the slam (degrees, centred in front).")]
    [Range(10f, 360f)] public float heavyArc = 140f;
    [Min(0.05f)] public float heavyWindup = 0.35f;
    [Min(0f)] public float heavyRecovery = 0.4f;
    [Tooltip("Tell the Cinder Warden this was a strong attack (it answers with its earthquake).")]
    public bool heavyCountsAsStrong = true;

    [Header("Charged sword attack (hold sword)")]
    [Tooltip("Seconds to reach full charge.")]
    [Min(0.1f)] public float swordChargeTime = 1.2f;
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

    [Header("Charged magic shot (hold magic)")]
    [Min(0.1f)] public float magicChargeTime = 1.5f;
    [Tooltip("Magic used at minimum / full charge.")]
    public Vector2 magicCost = new Vector2(8f, 30f);
    public Vector2 magicDamage = new Vector2(10f, 40f);
    [Tooltip("Orb size (metres) at minimum / full charge.")]
    public Vector2 orbSize = new Vector2(0.25f, 0.7f);
    public Vector2 boltSpeed = new Vector2(14f, 22f);
    [Tooltip("Burst radius of a fully charged shot (0 = no burst).")]
    [Min(0f)] public float fullChargeBurst = 2.5f;
    [Min(0f)] public float magicKnockback = 5f;
    [Min(0f)] public float magicRecovery = 0.3f;
    public Color magicColor = new Color(0.35f, 0.75f, 1f);

    [Header("Moving while attacking")]
    [Tooltip("Walk speed while charging (fraction of normal).")]
    [Range(0f, 1f)] public float chargingMoveSpeed = 0.35f;

    KnightRig rig;
    KnightBody body;
    PlayerMovement movement;
    PlayerMagic magic;
    Rigidbody rb;
    State state;
    float stateTime, charge;
    Vector3 aim = Vector3.forward, lungeDir;
    float lungeDist;
    MagicBolt orb;
    Light swordGlow;
    float baseWalk, baseSprint;
    bool speedChanged, movementOff;
    float nextSparkle;
    readonly HashSet<Health> hitThisSwing = new HashSet<Health>();
    readonly Collider[] overlap = new Collider[48];

    private void Start()
    {
        rig = GetComponent<KnightRig>();
        body = GetComponent<KnightBody>();
        movement = GetComponent<PlayerMovement>();
        magic = PlayerMagic.On(gameObject);
        rb = GetComponent<Rigidbody>();
    }

    private void OnDisable() { EndAttack(); }

    // ===================================================================== input / states
    private void Update()
    {
        if (PlayerStun.IsStunnedNow(gameObject)) { if (state != State.Ready) EndAttack(); return; }
        float dt = Time.deltaTime;
        stateTime += dt;

        bool swordDown = Pressed(swordKey, swordKeyAlt), swordHeld = Held(swordKey, swordKeyAlt);
        bool magicDown = Pressed(magicKey, magicKeyAlt), magicHeld = Held(magicKey, magicKeyAlt);

        switch (state)
        {
            case State.Ready:
                if (swordDown) Go(State.SwordHeld);
                else if (magicDown) BeginMagic();
                break;

            case State.SwordHeld:                 // tap or hold?
                UpdateAim();
                if (!swordHeld) BeginHeavy();
                else if (stateTime >= holdToCharge) BeginSwordCharge();
                break;

            case State.SwordCharging:
                UpdateAim();
                charge = Mathf.Clamp01(stateTime / swordChargeTime);
                rig.charge = charge;
                ChargeGlow(charge);
                if (!swordHeld) BeginLunge();
                break;

            case State.HeavyWindup:
                if (stateTime >= heavyWindup) { Go(State.HeavyStrike); rig.SetPose(KnightRig.Pose.HeavyStrike); }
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
                UpdateAim();
                float affordable = magic && magic.Current >= magicCost.x
                    ? Mathf.InverseLerp(magicCost.x, magicCost.y, magic.Current) : 0f;
                charge = Mathf.Min(Mathf.Clamp01(stateTime / magicChargeTime), affordable);   // can't charge past your magic
                rig.charge = charge;
                if (orb)
                {
                    orb.transform.position = body && body.magicPoint ? body.magicPoint.position : transform.position + aim + Vector3.up;
                    orb.SetSize(Mathf.Lerp(orbSize.x, orbSize.y, charge) * (1f + 0.08f * Mathf.Sin(Time.time * 18f)));
                }
                if (!magicHeld) ReleaseMagic();
                break;

            case State.MagicRelease:
                if (stateTime >= magicRecovery) EndAttack();
                break;
        }
    }

    private void FixedUpdate()
    {
        if (state != State.ChargedLunge || !rb || stateTime >= lungeTime) return;
        // drive the lunge ourselves (Player Movement is paused for it)
        Vector3 v = lungeDir * (lungeDist / lungeTime);
        rb.linearVelocity = new Vector3(v.x, rb.linearVelocity.y, v.z);
        SlashHits();
    }

    // ===================================================================== heavy
    bool heavyLanded;

    void BeginHeavy()
    {
        Go(State.HeavyWindup);
        hitThisSwing.Clear();
        heavyLanded = false;
        rig.SetPose(KnightRig.Pose.HeavyWindup);
        SetMovement(0f);
    }

    void HeavyHit()
    {
        Vector3 centre = transform.position;
        int n = Physics.OverlapSphereNonAlloc(centre, heavyRange, overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = Enemy(overlap[i]);
            if (!h || hitThisSwing.Contains(h)) continue;
            Vector3 to = h.transform.position - centre; to.y = 0f;
            if (to.sqrMagnitude > 0.01f && Vector3.Angle(aim, to) > heavyArc * 0.5f) continue;
            hitThisSwing.Add(h);
            Damage(h, heavyDamage, heavyKnockback, to);
            if (heavyCountsAsStrong) TellStrong(h);
        }
        Vector3 impact = transform.position + aim * 1.6f;
        PlaceholderSparkle.Spawn(new Vector3(impact.x, transform.position.y - 0.8f, impact.z), new Vector3(1.6f, 0.3f, 1.6f),
                                 new Color(1f, 0.9f, 0.6f), Color.white, 40);
        CameraShake.Shake(0.18f, 0.2f);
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
        Go(State.ChargedLunge);
        rig.SetPose(KnightRig.Pose.SwordRelease);
        if (movement) { movement.enabled = false; movementOff = true; }
        if (swordGlow) Destroy(swordGlow.gameObject);
        if (body && body.swordTip)
            PlaceholderSparkle.Spawn(body.swordTip.position, Vector3.one * 0.6f, new Color(1f, 0.85f, 0.4f), Color.white, 30);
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
            if (fullChargeCountsAsStrong && charge >= 0.99f) TellStrong(h);
            PlaceholderSparkle.Spawn(h.transform.position + Vector3.up, Vector3.one * 0.5f, Color.white, new Color(1f, 0.85f, 0.4f), 20);
        }
    }

    void StopLungeMotion()
    {
        if (rb) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
        if (movementOff && movement) { movement.enabled = true; movementOff = false; }
        SetMovement(0.3f);
    }

    // ===================================================================== magic
    void BeginMagic()
    {
        if (!magic || magic.Current < magicCost.x)
        {
            // not enough magic: a little fizzle
            Vector3 p = body && body.magicPoint ? body.magicPoint.position : transform.position + Vector3.up;
            PlaceholderSparkle.Spawn(p, Vector3.one * 0.3f, new Color(0.5f, 0.5f, 0.6f), magicColor, 8);
            return;
        }
        UpdateAim();
        Go(State.MagicCharging);
        charge = 0f;
        rig.SetPose(KnightRig.Pose.MagicCharge);
        SetMovement(chargingMoveSpeed);
        Vector3 at = body && body.magicPoint ? body.magicPoint.position : transform.position + Vector3.up;
        orb = MagicBolt.CreateOrb(at, magicColor);
        orb.SetSize(orbSize.x);
    }

    void ReleaseMagic()
    {
        float cost = Mathf.Lerp(magicCost.x, magicCost.y, charge);
        if (!orb || !magic || !magic.TrySpend(cost))
        {
            if (orb) Destroy(orb.gameObject);
            EndAttack();
            return;
        }
        Vector3 dir = aim;
        orb.Fire(dir, Mathf.Lerp(boltSpeed.x, boltSpeed.y, charge), Mathf.Lerp(magicDamage.x, magicDamage.y, charge), magicKnockback,
                 Mathf.Lerp(orbSize.x, orbSize.y, charge) * 0.6f, charge >= 0.99f ? fullChargeBurst : 0f, 3f, gameObject);
        orb = null;
        Go(State.MagicRelease);
        rig.SetPose(KnightRig.Pose.MagicRelease);
    }

    // ===================================================================== helpers
    void Go(State s) { state = s; stateTime = 0f; }

    void EndAttack()
    {
        if (orb) { Destroy(orb.gameObject); orb = null; }
        if (swordGlow) { Destroy(swordGlow.gameObject); swordGlow = null; }
        if (movementOff && movement)
        {
            movement.enabled = true;
            // stunned mid-lunge: hand it to the stun so it stays off until the stun ends
            if (TryGetComponent(out PlayerStun s) && s.IsStunned) s.KeepOff(movement);
        }
        movementOff = false;
        SetMovement(1f);
        charge = 0f;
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
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.04f) aim = dir.normalized;
        if (rig) rig.aimDirection = aim;
    }

    Health Enemy(Collider c)
    {
        var h = c.GetComponentInParent<Health>();
        if (!h || h.IsDead || h.transform.IsChildOf(transform)) return null;   // never ourselves
        return h;
    }

    void Damage(Health h, float dmg, float push, Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) dir = aim;
        h.TakeHit(new HitInfo { damage = dmg, poiseDamage = dmg, knockback = dir.normalized * push, point = h.transform.position + Vector3.up, source = gameObject });
    }

    static void TellStrong(Health h)
    {
        var w = h.GetComponent<CinderWarden>();
        if (w) w.ReactToStrongAttack();
    }

    bool Pressed(KeyCode a, KeyCode b)
    {
        if (Input.GetKeyDown(b)) return true;
        if (!Input.GetKeyDown(a)) return false;
        // ignore mouse clicks on the HUD (skill buttons, mini-map menu)
        if (IsMouse(a) && EventSystem.current && EventSystem.current.IsPointerOverGameObject()) return false;
        return true;
    }

    static bool Held(KeyCode a, KeyCode b) => Input.GetKey(a) || Input.GetKey(b);
    static bool IsMouse(KeyCode k) => k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6;
}
