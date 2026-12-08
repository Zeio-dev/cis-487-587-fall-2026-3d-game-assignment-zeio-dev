using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Shield, flash step, sprint and air dash, all on LEFT SHIFT.
///   - Hold Shift, standing still      = SHIELD: a see-through bubble appears around the player and blocks every hit.
///                                       It shrinks as it soaks up damage (and slowly while held) and regrows when
///                                       let go. If it breaks the player is STUNNED. The Cinder Warden's earthquake
///                                       breaks it instantly.
///   - TAP Shift + a direction         = FLASH STEP: the player blinks that way in a streak of light, leaving an
///                                       afterimage; invulnerable during it. Stops short of walls.
///   - HOLD Shift + a direction        = SPRINT (no flash step).
///   - In the air: Shift (+ direction) = AIR DASH: once per jump; after it you free-fall until you land
///                                       (no more air dashes or air attacks).
/// Flash step distance / speed / tap time are on Player Movement (it's saved in the scene, so you can set them there).
/// Added by Knight Body (or Add Component > Player > Player Defense).
/// </summary>
[AddComponentMenu("Player/Player Defense")]
[RequireComponent(typeof(Rigidbody))]
public class PlayerDefense : MonoBehaviour
{
    [Header("Key")]
    public KeyCode shieldKey = KeyCode.LeftShift;

    [Header("Shield")]
    [Tooltip("How much damage the shield can soak up before it breaks.")]
    [Min(1f)] public float shieldHealth = 50f;
    [Tooltip("Shield lost per second just by holding it up.")]
    [Min(0f)] public float drainPerSecond = 5f;
    [Tooltip("Shield regained per second while it's down.")]
    [Min(0f)] public float regenPerSecond = 12f;
    [Tooltip("Blocked damage x this = shield lost.")]
    [Min(0f)] public float blockCost = 1f;
    [Tooltip("Seconds the player is stunned when the shield breaks.")]
    [Min(0f)] public float breakStunSeconds = 3f;
    [Tooltip("Shield the player gets back after a break (fraction of full).")]
    [Range(0f, 1f)] public float afterBreak = 0.4f;
    [Tooltip("Size of the bubble (metres across) when full.")]
    [Min(0.5f)] public float bubbleSize = 2.3f;
    public Color shieldColor = new Color(0.4f, 0.8f, 1f, 0.35f);
    public Color lowShieldColor = new Color(1f, 0.3f, 0.3f, 0.4f);

    [Header("Flash step (distance, speed and tap time are on Player Movement)")]
    [Tooltip("Colour of the streak and afterimage.")]
    public Color flashColor = new Color(0.75f, 0.9f, 1f);
    [Tooltip("Seconds the afterimage left behind takes to fade.")]
    [Min(0.05f)] public float afterimageSeconds = 0.35f;

    // used only if the player has no Player Movement
    const float FallbackDistance = 5f, FallbackTime = 0.08f, FallbackTap = 0.2f, FallbackCooldown = 0.35f;

    [Header("Air dash (once per jump)")]
    [Min(0.5f)] public float airDashDistance = 5f;
    [Min(0.05f)] public float airDashTime = 0.3f;

    [Header("Events")]
    public UnityEvent onShieldBreak;
    public UnityEvent onDodge;

    public bool IsShielding { get; private set; }
    public bool IsDashing { get; private set; }
    /// <summary>Shielding or dashing: no attacking right now.</summary>
    public bool Busy => IsShielding || IsDashing;
    /// <summary>In the air with the air dash / air combo used up: just falling until landing.</summary>
    public bool FreeFalling { get; private set; }
    public bool AirDashUsed { get; private set; }
    public float ShieldFraction => hp / shieldHealth;

    Rigidbody rb;
    PlayerMovement movement;
    Health health;
    KnightCombat combat;
    float hp, regenAt, dashEnd, nextDodge, hitFlash;
    Vector3 dashVel;
    bool movementOff, gravityWas = true;
    Transform bubble;
    Material bubbleMat;
    float bubbleHeight = 1f;

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        movement = GetComponent<PlayerMovement>();
        combat = GetComponent<KnightCombat>();
        health = GetComponent<Health>();
        if (!health) health = gameObject.AddComponent<Health>();
        health.Blocker = Block;
        hp = shieldHealth;
    }

    private void OnDisable()
    {
        LowerShield();
        if (IsDashing) EndDash();
        if (movement) movement.ExternalSprint = false;
    }

    float StepDistance => movement ? movement.dodgeDistance : FallbackDistance;
    float StepTime => movement ? movement.dodgeTime : FallbackTime;
    float TapTime => movement ? movement.tapTime : FallbackTap;
    float StepCooldown => movement ? movement.dodgeCooldown : FallbackCooldown;

    float shiftDownAt = -10f;
    bool tapArmed;
    Vector3 tapDir;

    // ================================================================== input
    private void Update()
    {
        if (PauseMenu.IsPaused) return;
        float dt = Time.deltaTime;
        bool grounded = !movement || movement.IsGrounded;
        if (grounded && !IsDashing) { FreeFalling = false; AirDashUsed = false; }

        if (PlayerStun.IsStunnedNow(gameObject)) { tapArmed = false; Sprint(false); LowerShield(); Regen(dt); return; }
        if (IsDashing) { Sprint(false); if (Time.time >= dashEnd) EndDash(); return; }

        bool attacking = combat && combat.IsAttacking;
        bool held = Input.GetKey(shieldKey);
        bool shiftDown = Input.GetKeyDown(shieldKey);
        bool shiftUp = Input.GetKeyUp(shieldKey);
        Vector3 dir = movement ? movement.MoveDirection : Vector3.zero;

        // a press starts a possible TAP; holding past Tap Time turns it into a hold (sprint / shield)
        if (shiftDown) { shiftDownAt = Time.time; tapArmed = true; tapDir = dir; }
        if (held && dir != Vector3.zero) tapDir = dir;
        bool inTapWindow = Time.time - shiftDownAt < TapTime;
        if (held && !inTapWindow) tapArmed = false;

        // AIR DASH: Shift in the air, straight away
        if (shiftDown && !grounded && !attacking && !AirDashUsed && !FreeFalling)
        {
            tapArmed = false; LowerShield();
            StartDash(dir, airDashDistance, airDashTime, air: true);
            return;
        }

        // FLASH STEP: Shift tapped (pressed and let go quickly) with a direction
        if (shiftUp && tapArmed)
        {
            tapArmed = false;
            if (grounded && !attacking && tapDir != Vector3.zero && inTapWindow && Time.time >= nextDodge)
            {
                LowerShield();
                FlashStep(tapDir);
                return;
            }
        }

        // SPRINT: Shift held (past a tap) while moving
        Sprint(held && grounded && dir != Vector3.zero && !inTapWindow);

        // SHIELD: hold Shift on the ground, standing still
        if (held && grounded && !attacking && hp > 0f && dir == Vector3.zero) RaiseShield();
        else LowerShield();

        if (IsShielding)
        {
            hp -= drainPerSecond * dt;
            if (hp <= 0f) { Break(); return; }
            if (rb) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            UpdateBubble(dt);
        }
        else Regen(dt);
    }

    void Regen(float dt)
    {
        if (Time.time >= regenAt) hp = Mathf.Min(shieldHealth, hp + regenPerSecond * dt);
    }

    // ================================================================== shield
    void RaiseShield()
    {
        if (IsShielding) return;
        IsShielding = true;
        if (movement && movement.enabled) { movement.enabled = false; movementOff = true; }
        if (!bubble) BuildBubble();
        bubble.gameObject.SetActive(true);
        UpdateBubble(0f);
    }

    void LowerShield()
    {
        if (!IsShielding) return;
        IsShielding = false;
        regenAt = Time.time + 0.6f;
        if (bubble) bubble.gameObject.SetActive(false);
        GiveMovementBack();
    }

    bool Block(HitInfo hit)
    {
        if (!IsShielding) return false;
        hp -= hit.damage * blockCost;
        hitFlash = 1f;
        Vector3 at = bubble ? bubble.position : transform.position + Vector3.up;
        PlaceholderSparkle.Spawn(hit.point != Vector3.zero ? Vector3.Lerp(at, hit.point, 0.6f) : at, Vector3.one * 0.5f,
                                 shieldColor, Color.white, 14);
        if (hp <= 0f) Break();
        return true;            // blocked: no damage, no knockback (even if this hit broke it)
    }

    /// <summary>Breaks the shield (if it's up): the player is stunned. Returns true if there was a shield to break.</summary>
    public bool BreakShield()
    {
        if (!IsShielding) return false;
        Break();
        return true;
    }

    /// <summary>Breaks the player's shield if they're holding it up (e.g. the Cinder Warden's earthquake).</summary>
    public static bool BreakShieldOf(GameObject player) =>
        player && player.TryGetComponent(out PlayerDefense d) && d.BreakShield();

    void Break()
    {
        Vector3 at = bubble ? bubble.position : transform.position + Vector3.up;
        LowerShield();
        hp = shieldHealth * afterBreak;
        regenAt = Time.time + breakStunSeconds;
        PlaceholderSparkle.Spawn(at, Vector3.one * bubbleSize, shieldColor, Color.white, 90);
        CameraShake.Shake(0.25f, 0.3f);
        if (breakStunSeconds > 0f) PlayerStun.On(gameObject).Stun(breakStunSeconds);
        onShieldBreak?.Invoke();
    }

    void BuildBubble()
    {
        bubbleHeight = FxUtil.TopOf(transform) * 0.5f;
        bubbleMat = new Material(FxUtil.Unlit(shieldColor, transparent: true)) { name = "Shield Bubble (instance)" };
        var go = FxUtil.Shape(PrimitiveType.Sphere, "Shield Bubble", transform, bubbleMat);
        go.transform.localPosition = Vector3.up * bubbleHeight;
        bubble = go.transform;
        // a bright rim so it reads as a bubble
        var rim = FxUtil.Shape(PrimitiveType.Sphere, "Rim", bubble,
                               FxUtil.Unlit(new Color(0.8f, 0.95f, 1f, 0.12f), transparent: true));
        rim.transform.localScale = Vector3.one * 1.04f;
    }

    void UpdateBubble(float dt)
    {
        if (!bubble) return;
        hitFlash = Mathf.MoveTowards(hitFlash, 0f, dt * 5f);
        float f = Mathf.Clamp01(hp / shieldHealth);
        float wobble = 1f + 0.03f * Mathf.Sin(Time.time * 9f) + 0.08f * hitFlash;
        float size = bubbleSize * Mathf.Lerp(0.45f, 1f, f) * wobble;
        // Max(...) keeps it round even if the player is scaled
        float s = Mathf.Max(transform.lossyScale.y, 0.0001f);
        bubble.localScale = Vector3.one * size / s;
        bubble.localPosition = Vector3.up * bubbleHeight / s;
        Color c = Color.Lerp(lowShieldColor, shieldColor, f);
        c = Color.Lerp(c, new Color(1f, 1f, 1f, 0.6f), hitFlash * 0.6f);
        if (bubbleMat.HasProperty("_BaseColor")) bubbleMat.SetColor("_BaseColor", c);
        bubbleMat.color = c;
    }

    void Sprint(bool on)
    {
        if (movement) movement.ExternalSprint = on;
    }

    // ================================================================== flash step / air dash
    bool flashing;
    Vector3 flashFrom, flashDir;
    readonly System.Collections.Generic.List<Renderer> hidden = new System.Collections.Generic.List<Renderer>();

    /// <summary>The ground dodge: a near-instant blink in a streak of light, cut short by walls.</summary>
    void FlashStep(Vector3 dir)
    {
        float distance = StepDistance;
        Vector3 from = transform.position;

        // stop short of walls, pillars, gates and enemies (casts at knee and chest height)
        foreach (float h in new[] { -0.4f, 0.4f })
            foreach (var hit in Physics.SphereCastAll(from + Vector3.up * h, 0.35f, dir, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.distance <= 0f) continue;
                distance = Mathf.Min(distance, hit.distance - 0.15f);
            }
        distance = Mathf.Max(0f, distance);

        flashing = true;
        flashFrom = from;
        flashDir = dir;
        FlashStepFx.Afterimage(transform, flashColor, afterimageSeconds);
        PlaceholderSparkle.Spawn(from + Vector3.up * 0.2f, new Vector3(0.8f, 1.4f, 0.8f), flashColor, Color.white, 18);

        // the body vanishes for the blink (it's back the moment it lands)
        hidden.Clear();
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (r.enabled && !(r is ParticleSystemRenderer) && !(bubble && r.transform.IsChildOf(bubble))) { r.enabled = false; hidden.Add(r); }

        StartDash(dir, Mathf.Max(0.01f, distance), StepTime, air: false, roll: false);
    }

    void StartDash(Vector3 dir, float distance, float time, bool air, bool roll = true)
    {
        if (dir == Vector3.zero) dir = air ? Facing() : Vector3.zero;
        IsDashing = true;
        dashEnd = Time.time + time;
        dashVel = dir * (distance / time);
        if (air)
        {
            AirDashUsed = true;
            if (rb) { gravityWas = rb.useGravity; rb.useGravity = false; }
        }
        if (movement && movement.enabled) { movement.enabled = false; movementOff = true; }
        if (health) health.GrantInvulnerability(time + (flashing ? 0.12f : 0.05f));
        if (rb && !rb.isKinematic) rb.linearVelocity = new Vector3(dashVel.x, air ? 0f : rb.linearVelocity.y, dashVel.z);
        if (roll)
        {
            var rig = GetComponent<KnightRig>();
            if (!rig) rig = GetComponentInChildren<KnightRig>();
            if (rig) rig.PlayRoll(dir, time);
            PlaceholderSparkle.Spawn(transform.position + Vector3.up * 0.8f, new Vector3(0.8f, 1.4f, 0.8f),
                                     new Color(0.85f, 0.9f, 1f), Color.white, 16);
        }
        onDodge?.Invoke();
    }

    private void FixedUpdate()
    {
        if (!IsDashing || !rb || rb.isKinematic) return;
        bool air = !rb.useGravity;
        rb.linearVelocity = new Vector3(dashVel.x, air ? 0f : Mathf.Min(rb.linearVelocity.y, 0f), dashVel.z);
    }

    void EndDash()
    {
        bool air = AirDashUsed && rb && !rb.useGravity;
        IsDashing = false;
        nextDodge = Time.time + (flashing ? StepCooldown : 0.3f);
        if (rb && !rb.isKinematic)
        {
            if (air) { rb.useGravity = gravityWas; FreeFalling = true; }
            // a flash step stops dead (a crisp landing); the air dash keeps a little drift
            float keep = flashing ? 0f : 0.25f;
            rb.linearVelocity = new Vector3(dashVel.x * keep, rb.linearVelocity.y, dashVel.z * keep);
        }
        else if (air && rb) { rb.useGravity = gravityWas; FreeFalling = true; }

        if (flashing)
        {
            flashing = false;
            foreach (var r in hidden) if (r) r.enabled = true;
            hidden.Clear();
            FlashStepFx.Streak(flashFrom, transform.position, flashColor);
            PlaceholderSparkle.Spawn(transform.position + Vector3.up * 0.2f, new Vector3(0.9f, 1.4f, 0.9f), flashColor, Color.white, 22);
        }
        GiveMovementBack();
    }

    /// <summary>Called by the air combo after its last hit: no more air actions until landing.</summary>
    public void StartFreeFall() => FreeFalling = true;

    void GiveMovementBack()
    {
        if (!movementOff || IsShielding || IsDashing) return;
        movementOff = false;
        if (!movement) return;
        movement.enabled = true;
        if (TryGetComponent(out PlayerStun s) && s.IsStunned) s.KeepOff(movement);
    }

    Vector3 Facing()
    {
        var model = transform.Find("Knight Model");
        Vector3 f = model ? model.forward : transform.forward; f.y = 0f;
        return f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
    }
}
