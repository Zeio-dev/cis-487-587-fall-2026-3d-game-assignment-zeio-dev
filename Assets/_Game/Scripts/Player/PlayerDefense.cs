using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Shield, dodge and air dash, all on LEFT SHIFT.
///   - Hold Shift (no arrow key)       = SHIELD: a see-through bubble appears around the player and blocks every hit.
///                                       It shrinks as it soaks up damage (and slowly while held) and regrows when
///                                       let go. If it breaks the player is STUNNED. The Cinder Warden's earthquake
///                                       breaks it instantly.
///   - Shift + an arrow key            = DODGE: an instant dash that way, invulnerable for the dash.
///                                       (Works while shielding too: hold Shift, tap an arrow to roll out.)
///   - In the air: Shift (+ arrow)     = AIR DASH: once per jump; after it you free-fall until you land
///                                       (no more air dashes or air attacks).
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

    [Header("Dodge (ground)")]
    [Min(0.5f)] public float dodgeDistance = 4.5f;
    [Tooltip("Seconds the dodge (and its roll animation) takes.")]
    [Min(0.05f)] public float dodgeTime = 0.36f;
    [Tooltip("Play the roll animation when dodging (Maya clip on humanoid models, a code roll on the knight).")]
    public bool rollAnimation = true;
    [Tooltip("Seconds before you can dodge again.")]
    [Min(0f)] public float dodgeCooldown = 0.3f;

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
    }

    // ================================================================== input
    private void Update()
    {
        if (PauseMenu.IsPaused) return;
        float dt = Time.deltaTime;
        bool grounded = !movement || movement.IsGrounded;
        if (grounded && !IsDashing) { FreeFalling = false; AirDashUsed = false; }

        if (PlayerStun.IsStunnedNow(gameObject)) { LowerShield(); Regen(dt); return; }
        if (IsDashing) { if (Time.time >= dashEnd) EndDash(); return; }

        bool attacking = combat && combat.IsAttacking;
        bool held = Input.GetKey(shieldKey);
        Vector3 dir = movement ? movement.MoveDirection : Vector3.zero;

        // DODGE / AIR DASH: Shift pressed with an arrow held, or an arrow pressed while Shift is held
        bool shiftDown = Input.GetKeyDown(shieldKey);
        bool arrowDown = movement && movement.MoveKeyDown;    // W A S D (or arrows)
        if (!attacking && ((shiftDown && dir != Vector3.zero) || (held && arrowDown && dir != Vector3.zero) || (shiftDown && !grounded)))
        {
            if (grounded && Time.time >= nextDodge) { LowerShield(); StartDash(dir, dodgeDistance, dodgeTime, air: false); return; }
            if (!grounded && !AirDashUsed && !FreeFalling) { LowerShield(); StartDash(dir, airDashDistance, airDashTime, air: true); return; }
        }

        // SHIELD: hold Shift on the ground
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

    // ================================================================== dodge / air dash
    void StartDash(Vector3 dir, float distance, float time, bool air)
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
        if (health) health.GrantInvulnerability(time + 0.05f);
        if (rb) rb.linearVelocity = new Vector3(dashVel.x, air ? 0f : rb.linearVelocity.y, dashVel.z);
        if (rollAnimation)
        {
            var rig = GetComponent<KnightRig>();
            if (!rig) rig = GetComponentInChildren<KnightRig>();
            if (rig) rig.PlayRoll(dir, time);
        }
        PlaceholderSparkle.Spawn(transform.position + Vector3.up * 0.8f, new Vector3(0.8f, 1.4f, 0.8f),
                                 new Color(0.85f, 0.9f, 1f), Color.white, 16);
        onDodge?.Invoke();
    }

    private void FixedUpdate()
    {
        if (!IsDashing || !rb) return;
        bool air = !rb.useGravity;
        rb.linearVelocity = new Vector3(dashVel.x, air ? 0f : Mathf.Min(rb.linearVelocity.y, 0f), dashVel.z);
    }

    void EndDash()
    {
        bool air = AirDashUsed && rb && !rb.useGravity;
        IsDashing = false;
        nextDodge = Time.time + dodgeCooldown;
        if (rb)
        {
            if (air) { rb.useGravity = gravityWas; FreeFalling = true; }
            rb.linearVelocity = new Vector3(dashVel.x * 0.25f, rb.linearVelocity.y, dashVel.z * 0.25f);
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
