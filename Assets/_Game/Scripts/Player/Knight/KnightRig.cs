using UnityEngine;

/// <summary>
/// Animates the knight in code by turning its joints (no Animator): breathing idle, a walk/run cycle that
/// follows the player's real speed, a jump pose, a swaying cape, turning to face where it moves/aims,
/// and the poses for every attack (heavy slam, charged sword, charged magic), getting hit and being stunned.
/// Added by Knight Body. Knight Combat tells it which attack pose to use.
/// </summary>
[AddComponentMenu("Player/Knight Rig")]
public class KnightRig : MonoBehaviour
{
    public enum Pose { None, HeavyWindup, HeavyStrike, SwordCharge, SwordRelease, MagicCharge, MagicRelease, LightWindup, LightStrike }

    /// <summary>Which of the 7 combo swings LightWindup / LightStrike show (0-6).</summary>
    [HideInInspector] public int lightVariant;

    // the 7 combo swings: windup and strike targets
    // (right shoulder pitch, side, elbow bend, torso twist, lean, crouch)
    // (public so the Shadow Double swings exactly like the player)
    public static readonly float[,] LightWind =
    {
        { -60f,  70f, -30f,  35f,  0f, 0.03f },   // 1 forehand sweep (right to left)
        { -80f, -30f, -50f, -40f,  0f, 0.03f },   // 2 backhand (left to right)
        {-160f,  10f, -40f,   0f, -8f, 0.02f },   // 3 overhead chop
        {  10f,  20f, -90f,  25f, -4f, 0.05f },   // 4 thrust
        {  30f,  30f, -10f,  20f,  4f, 0.10f },   // 5 rising slash
        { -70f,  80f, -20f,  60f,  0f, 0.06f },   // 6 wide spin-sweep
        {-170f,   0f, -30f,   0f,-12f, 0.02f },   // 7 two-handed finisher
    };
    public static readonly float[,] LightHit =
    {
        { -80f, -20f,  -5f, -40f,  8f, 0.06f },
        { -70f,  75f,  -5f,  40f,  6f, 0.06f },
        { -35f,   5f,  -5f,   0f, 20f, 0.08f },
        { -85f,   5f,   0f, -10f, 15f, 0.06f },
        {-150f,  20f, -10f, -15f, -6f, 0.00f },
        { -75f, -40f,  -5f, -75f, 10f, 0.08f },
        { -30f,   0f,   0f,   0f, 28f, 0.15f },
    };

    [Tooltip("The knight model (built by Knight Body).")]
    public Transform model;

    [Header("Movement")]
    [Tooltip("Speed (m/s) at which the walk cycle is at full stride.")]
    [Min(0.5f)] public float fullStrideSpeed = 7f;
    [Tooltip("Steps per second at full stride.")]
    [Min(0.1f)] public float stepRate = 1.6f;
    [Tooltip("How quickly the knight turns to face where it's going.")]
    [Min(1f)] public float turnSharpness = 14f;

    [Header("Poses")]
    [Min(1f)] public float windupSpeed = 12f;
    [Min(1f)] public float strikeSpeed = 30f;

    /// <summary>Set by Knight Combat while attacking: the knight faces this way instead of where it walks.</summary>
    [HideInInspector] public Vector3 aimDirection;
    /// <summary>0..1 how charged the current attack is (adds a little shake at full charge).</summary>
    [HideInInspector] public float charge;

    public Pose CurrentPose { get; private set; }

    class Part
    {
        public Transform t; public Vector3 pos; public Quaternion rot;
        public Part(Transform t) { this.t = t; pos = t.localPosition; rot = t.localRotation; }
        public void Reset() { t.localPosition = pos; t.localRotation = rot; }
    }

    Part hips, torso, head, cape, shR, shL, elR, elL, legR, legL, kneeR, kneeL, footR, footL;
    Part[] all;
    Animator anim;
    bool humanoid, swordAligned;
    Transform handR;
    float attackBlend;
    Rigidbody rb;
    PlayerMovement movement;
    PlayerStun stun;
    PlayerDefense defense;
    bool ready;
    float phase, moveW, airW, flinch, capeLag;
    Vector3 lastFacing = Vector3.forward;

    // smoothed pose values (degrees / metres)
    float shRPitch, shRSide, elRBend, shLPitch, shLSide, elLBend, twist, lean, drop, stance;

    private void Awake() => Init();

    void Init()
    {
        if (ready) return;
        if (!model) model = transform.Find("Knight Model");
        if (!model) return;
        Part Get(string n)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name == n) return new Part(t);
            return null;
        }
        // a humanoid model (real animations play on it): use its bones and only add attack poses on top
        anim = model.GetComponentInChildren<Animator>();
        humanoid = anim && anim.avatar && anim.avatar.isHuman;
        if (humanoid)
        {
            Part Bone(HumanBodyBones b) { var t = anim.GetBoneTransform(b); return t ? new Part(t) : null; }
            hips = Bone(HumanBodyBones.Hips);
            torso = Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine);
            head = Bone(HumanBodyBones.Head);
            shR = Bone(HumanBodyBones.RightUpperArm); elR = Bone(HumanBodyBones.RightLowerArm);
            shL = Bone(HumanBodyBones.LeftUpperArm); elL = Bone(HumanBodyBones.LeftLowerArm);
            handR = anim.GetBoneTransform(HumanBodyBones.RightHand);
        }
        else
        {
            hips = Get("Hips"); torso = Get("Torso"); head = Get("Head"); cape = Get("Cape");
            shR = Get("Shoulder_R"); shL = Get("Shoulder_L"); elR = Get("Elbow_R"); elL = Get("Elbow_L");
            legR = Get("Leg_R"); legL = Get("Leg_L"); kneeR = Get("Knee_R"); kneeL = Get("Knee_L");
            footR = Get("Foot_R"); footL = Get("Foot_L");
        }
        all = new[] { hips, torso, head, cape, shR, shL, elR, elL, legR, legL, kneeR, kneeL, footR, footL };
        rb = GetComponentInParent<Rigidbody>();
        movement = GetComponentInParent<PlayerMovement>();
        stun = GetComponentInParent<PlayerStun>();
        defense = GetComponentInParent<PlayerDefense>();
        var h =GetComponentInParent<Health>();
        if (h) h.Damaged += _ => flinch = 1f;
        lastFacing = model.forward;
        facing = model.rotation;
        modelRestPos = model.localPosition;
        locomotion = GetComponentInParent<HumanoidLocomotion>();
        if (!locomotion) locomotion = model.GetComponentInChildren<HumanoidLocomotion>();
        ready = true;
    }

    // ===================================================================== dodge roll
    Quaternion facing = Quaternion.identity;
    Vector3 modelRestPos;
    HumanoidLocomotion locomotion;
    float rollStart = -99f, rollDuration = 0.4f;
    bool rollWithClip;

    bool RollingNow => Time.time - rollStart < rollDuration;

    /// <summary>
    /// Forward roll toward 'direction' lasting 'seconds' (Player Defense calls this on a dodge).
    /// Humanoid models play the Maya-made roll clip; the knight / hero tuck up and roll in code.
    /// </summary>
    public void PlayRoll(Vector3 direction, float seconds)
    {
        if (!ready) Init();
        if (!ready) return;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f) { lastFacing = direction.normalized; facing = Quaternion.LookRotation(lastFacing); }
        rollStart = Time.time;
        rollDuration = Mathf.Max(0.1f, seconds);
        if (!locomotion) locomotion = GetComponentInParent<HumanoidLocomotion>();
        if (!locomotion && model) locomotion = model.GetComponentInChildren<HumanoidLocomotion>();
        rollWithClip = humanoid && locomotion && locomotion.HasRoll;
        if (rollWithClip) locomotion.PlayRoll(rollDuration);
    }

    // 0..1 through the roll, or -1 when not rolling
    float RollT => RollingNow ? Mathf.Clamp01((Time.time - rollStart) / rollDuration) : -1f;

    // turns the whole model head-over-heels around the middle of its tucked body (not needed with the clip)
    void ApplyRoll()
    {
        float t = RollT;
        if (t < 0f || rollWithClip) return;
        float e = t * t * (3f - 2f * t);
        float h = 1.7f * model.lossyScale.y;
        Vector3 pivot = model.position + Vector3.up * h * 0.32f;
        model.RotateAround(pivot, model.right, 360f * e);
        model.position += Vector3.down * h * 0.18f * Mathf.Sin(t * Mathf.PI);      // dips low through the roll
    }

    public void SetPose(Pose p) => CurrentPose = p;

    // ===================================================================== healing kneel
    bool kneelOn;
    float kneelW;

    /// <summary>
    /// Kneels down on one knee (true) or stands back up (false). Player Heal calls this while you hold the Heal key.
    /// Humanoid models play the Maya-made kneel clip; the knight / hero kneel in code.
    /// </summary>
    public void SetKneel(bool on)
    {
        if (!ready) Init();
        if (!ready) return;
        kneelOn = on;
        if (!locomotion) locomotion = GetComponentInParent<HumanoidLocomotion>();
        if (!locomotion && model) locomotion = model.GetComponentInChildren<HumanoidLocomotion>();
        if (humanoid && locomotion) locomotion.SetKneel(on);
    }

    // ===================================================================== death
    bool deadOn;
    float deadStart;

    /// <summary>Collapses (drops to the knees, then falls forward) when true; stands back up when false (respawn).</summary>
    public void SetDead(bool dead)
    {
        if (!ready) Init();
        if (!ready) return;
        deadOn = dead;
        deadStart = Time.time;
        CurrentPose = Pose.None;
        charge = 0f;
        SetKneel(dead);
        if (!dead) { kneelW = 0f; model.localPosition = modelRestPos; }
    }

    void ApplyDeath()
    {
        if (!deadOn) return;
        float t = Mathf.Clamp01((Time.time - deadStart - 0.35f) / 0.45f);     // knees first, then the fall
        float e = t * t;                                                          // accelerates like falling
        float h = 1.7f * model.lossyScale.y;
        Vector3 pivot = model.position + model.forward * h * 0.12f;
        model.RotateAround(pivot, model.right, 82f * e);
        model.position += Vector3.down * h * 0.12f * e;
    }

    // knight / hero: one knee down, other foot forward, head bowed, hand on the chest
    void ApplyKneel(float dt)
    {
        kneelW = Mathf.MoveTowards(kneelW, kneelOn ? 1f : 0f, dt * (kneelOn ? 6f : 4f));
        if (kneelW <= 0.001f) return;
        float w = kneelW * kneelW * (3f - 2f * kneelW);
        Vector3 up = model.up, right = model.right;
        if (hips != null) Move(hips, -up * 0.42f * w * model.lossyScale.y);
        if (torso != null) Turn(torso, right, 12f * w);
        if (head != null) Turn(head, right, 22f * w);
        Leg(legL, kneeL, footL, 88f * w, 90f * w, 0f, 0f);       // front leg: thigh level, shin upright
        Leg(legR, kneeR, footR, 4f * w, 92f * w, 0f, 0f);        // back leg: knee on the floor, shin flat behind
        Arm(shR, elR, -35f * w, -25f * w, -95f * w);             // right hand across the chest
        Arm(shL, elL, -40f * w, 0f, -15f * w);                   // left hand on the front knee
    }

    private void LateUpdate()
    {
        if (!ready) { Init(); if (!ready) return; }
        float dt = Time.deltaTime;
        if (!stun) stun = GetComponentInParent<PlayerStun>();
        bool stunned = stun && stun.IsStunned;

        // ---------- movement info
        Vector3 vel = rb ? rb.linearVelocity : Vector3.zero;
        Vector3 flat = new Vector3(vel.x, 0f, vel.z);
        float speed = flat.magnitude;
        bool inAir = movement && movement.state == PlayerMovement.MovementState.air;
        moveW = Mathf.MoveTowards(moveW, Mathf.Clamp01(speed / fullStrideSpeed), dt * 5f);
        airW = Mathf.MoveTowards(airW, inAir ? 1f : 0f, dt * 6f);
        phase += dt * stepRate * Mathf.PI * 2f * Mathf.Lerp(0.6f, 1.25f, moveW) * (speed > 0.3f ? 1f : 0f);
        flinch = Mathf.MoveTowards(flinch, 0f, dt * 4f);

        // ---------- facing: aim while attacking, otherwise the way it moves
        Vector3 want = CurrentPose != Pose.None && aimDirection.sqrMagnitude > 0.01f ? aimDirection
                     : speed > 0.6f ? flat : lastFacing;
        want.y = 0f;
        model.localPosition = modelRestPos;                // (a roll moves it; put it back first)
        if (want.sqrMagnitude > 0.0001f && !stunned && !RollingNow)
        {
            lastFacing = want.normalized;
            float sharp = CurrentPose != Pose.None ? turnSharpness * 2f : turnSharpness;
            facing = Quaternion.Slerp(facing, Quaternion.LookRotation(lastFacing), 1f - Mathf.Exp(-sharp * dt));
        }
        model.rotation = facing;

        // ---------- attack pose targets
        float tShRP = 0f, tShRS = 10f, tElR = -20f, tShLP = 0f, tShLS = -10f, tElL = -15f, tTwist = 0f, tLean = 0f, tDrop = 0f, tStance = 0f;
        bool fast = false;
        switch (CurrentPose)
        {
            case Pose.HeavyWindup:   // sword raised high overhead, leaning back
                tShRP = -165f; tShRS = 15f; tElR = -35f; tShLP = -40f; tShLS = -15f; tElL = -30f;
                tTwist = -12f; tLean = -10f; tDrop = 0.03f; tStance = 1f;
                break;
            case Pose.HeavyStrike:   // brought down hard in front, body following through
                tShRP = -40f; tShRS = 5f; tElR = -5f; tShLP = 15f; tShLS = -20f; tElL = -20f;
                tTwist = 10f; tLean = 24f; tDrop = 0.14f; tStance = 1f; fast = true;
                break;
            case Pose.SwordCharge:   // sword drawn back low to the right, crouched, coiled
                tShRP = 25f; tShRS = 55f; tElR = -45f; tShLP = -55f; tShLS = -25f; tElL = -30f;
                tTwist = 40f; tLean = 8f; tDrop = 0.12f; tStance = 1f;
                break;
            case Pose.SwordRelease:  // sweeping slash across the front while lunging
                tShRP = -75f; tShRS = 25f; tElR = -5f; tShLP = 10f; tShLS = -30f; tElL = -20f;
                tTwist = -50f; tLean = 14f; tDrop = 0.08f; tStance = 1f; fast = true;
                break;
            case Pose.MagicCharge:   // casting hand held out in front, sword lowered behind
                tShRP = 20f; tShRS = 15f; tElR = -10f; tShLP = -80f; tShLS = -8f; tElL = -12f;
                tTwist = 18f; tLean = -3f; tDrop = 0.04f; tStance = 0.6f;
                break;
            case Pose.MagicRelease:  // thrust the casting hand forward
                tShRP = 25f; tShRS = 20f; tElR = -10f; tShLP = -95f; tShLS = -2f; tElL = 0f;
                tTwist = 28f; tLean = 9f; tDrop = 0.02f; tStance = 0.6f; fast = true;
                break;
            case Pose.LightWindup:
            case Pose.LightStrike:
            {
                var t = CurrentPose == Pose.LightWindup ? LightWind : LightHit;
                int v = Mathf.Clamp(lightVariant, 0, 6);
                tShRP = t[v, 0]; tShRS = t[v, 1]; tElR = t[v, 2]; tTwist = t[v, 3]; tLean = t[v, 4]; tDrop = t[v, 5];
                tShLP = v == 6 ? tShRP : -30f; tShLS = v == 6 ? -tShRS : -25f; tElL = v == 6 ? tElR : -40f;   // 7th hit: both hands
                tStance = 0.8f; fast = true;
                break;
            }
        }
        if (CurrentPose == Pose.None && defense && defense.IsShielding)
        {   // guard: arms crossed in front, crouched behind the bubble
            tShRP = -70f; tShRS = -30f; tElR = -70f; tShLP = -70f; tShLS = 30f; tElL = -70f; tLean = 8f; tDrop = 0.08f; tStance = 1f;
        }
        if (stunned) { tShRP = 10f; tShRS = 5f; tElR = -5f; tShLP = 10f; tShLS = -5f; tElL = -5f; tLean = 18f; tDrop = 0.1f; }

        float k = 1f - Mathf.Exp(-(fast ? strikeSpeed : windupSpeed) * dt);
        shRPitch = Mathf.Lerp(shRPitch, tShRP, k); shRSide = Mathf.Lerp(shRSide, tShRS, k); elRBend = Mathf.Lerp(elRBend, tElR, k);
        shLPitch = Mathf.Lerp(shLPitch, tShLP, k); shLSide = Mathf.Lerp(shLSide, tShLS, k); elLBend = Mathf.Lerp(elLBend, tElL, k);
        twist = Mathf.Lerp(twist, tTwist, k); lean = Mathf.Lerp(lean, tLean, k); drop = Mathf.Lerp(drop, tDrop, k);
        stance = Mathf.Lerp(stance, tStance, k);

        if (humanoid) { HumanoidOverlay(dt, stunned); ApplyRoll(); ApplyDeath(); return; }

        // ---------- rebuild from rest
        foreach (var p in all) p?.Reset();
        Vector3 up = model.up, right = model.right, fwd = model.forward;
        float scale = model.lossyScale.y;
        float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
        float breathe = Mathf.Sin(Time.time * 2f);
        float attackW = CurrentPose != Pose.None || (defense && defense.IsShielding) ? 1f : 0f;
        float walk = moveW * (1f - airW) * (1f - attackW * 0.7f);
        float shake = charge >= 0.99f ? Mathf.Sin(Time.time * 50f) * 0.6f : 0f;

        // hips/torso: bob with each step, twist with the stride, plus attack lean/twist/crouch
        if (hips != null)
        {
            float bob = Mathf.Abs(s) * 0.05f * walk - drop - 0.004f * breathe * (1f - walk);
            Move(hips, up * bob * scale);
            Turn(hips, up, -s * 8f * walk);
        }
        if (torso != null)
        {
            Turn(torso, up, s * 14f * walk + twist + shake);
            Turn(torso, right, lean + 6f * moveW * (1f - attackW) - 12f * flinch + 1.5f * breathe * (1f - walk));
        }
        if (head != null) Turn(head, right, -lean * 0.4f + (stunned ? Mathf.Sin(Time.time * 4f) * 12f : 0f));
        if (head != null && stunned) Turn(head, fwd, Mathf.Cos(Time.time * 4f) * 12f);

        // cape trails behind when moving / falling
        capeLag = Mathf.Lerp(capeLag, Mathf.Clamp01(speed / 8f) * 35f + airW * 25f, 1f - Mathf.Exp(-4f * dt));
        if (cape != null) Turn(cape, right, -(capeLag + Mathf.Sin(Time.time * 3f + phase) * 3f));

        // arms: swing against the legs when walking, attack pose on top
        // side: + moves the arm toward the knight's right, so the right arm uses +, the left arm -
        Arm(shR, elR, shRPitch + s * 22f * walk * 0.6f, shRSide, elRBend);
        Arm(shL, elL, shLPitch - s * 22f * walk, shLSide, elLBend);

        // legs: stride (+ knee bend on the back swing), jump tuck, wide stance while attacking
        float stride = 32f * walk;
        Leg(legR, kneeR, footR, s * stride, Mathf.Max(0f, -c) * 50f * walk + airW * 35f, stance * 10f, airW * -25f);
        Leg(legL, kneeL, footL, -s * stride, Mathf.Max(0f, c) * 50f * walk + airW * 10f, -stance * 10f, airW * 10f);

        // dodge roll: curl into a ball (knees to chest, arms wrapped, head down), then roll
        float rt = RollT;
        if (rt >= 0f && !rollWithClip && ready)
        {
            float tk = Mathf.Clamp01(Mathf.Sin(rt * Mathf.PI) * 1.6f);
            if (torso != null) Turn(torso, right, 35f * tk);
            if (head != null) Turn(head, right, 25f * tk);
            Leg(legR, kneeR, footR, 105f * tk, 125f * tk, 0f, 0f);
            Leg(legL, kneeL, footL, 105f * tk, 125f * tk, 0f, 0f);
            Arm(shR, elR, -55f * tk, -10f * tk, -50f * tk);
            Arm(shL, elL, -55f * tk, 10f * tk, -50f * tk);
            if (cape != null) Turn(cape, right, -30f * tk);
        }
        ApplyKneel(dt);
        ApplyRoll();
        ApplyDeath();
    }

    // Humanoid models: the Animator has already posed the body (idle/walk/run...). Lay the attack/stun poses on top,
    // fading them in only while attacking so normal movement shows the real animation.
    void HumanoidOverlay(float dt, bool stunned)
    {
        if (!swordAligned) AlignSword();
        bool active = CurrentPose != Pose.None || stunned || (defense && defense.IsShielding);
        attackBlend = Mathf.MoveTowards(attackBlend, active ? 1f : 0f, dt * (active ? 12f : 5f));
        float w = attackBlend;
        Vector3 up = model.up, right = model.right, fwd = model.forward;
        float shake = charge >= 0.99f ? Mathf.Sin(Time.time * 50f) * 0.6f : 0f;

        if (torso != null)
        {
            Turn(torso, up, (twist + shake) * w);
            Turn(torso, right, lean * w - 12f * flinch);
        }
        if (hips != null && w > 0f) Move(hips, -up * drop * w * model.lossyScale.y);
        if (head != null && stunned) { Turn(head, right, Mathf.Sin(Time.time * 4f) * 12f); Turn(head, fwd, Mathf.Cos(Time.time * 4f) * 12f); }
        if (w <= 0.001f) return;
        // the animated arms hang roughly down at rest, like the knight's, so the same pose angles apply
        if (shR != null) { Turn(shR, right, shRPitch * w); Turn(shR, fwd, shRSide * w); }
        if (elR != null) Turn(elR, right, elRBend * w);
        if (shL != null) { Turn(shL, right, shLPitch * w); Turn(shL, fwd, shLSide * w); }
        if (elL != null) Turn(elL, right, elLBend * w);
    }

    // once, in the first (standing) frame: point the blade forward, grip in the palm, real-world size
    void AlignSword()
    {
        swordAligned = true;
        if (!handR) return;
        var sword = handR.Find("Sword");
        if (!sword) return;
        float s = model.lossyScale.y;
        sword.rotation = model.rotation * Quaternion.Euler(90f, 0f, 0f);
        sword.position = handR.position - model.up * 0.07f * s + model.forward * 0.02f * s;
        float parent = Mathf.Max(handR.lossyScale.x, 0.0001f);
        sword.localScale = Vector3.one * (s / parent);
    }

    void Arm(Part shoulder, Part elbow, float pitch, float side, float bend)
    {
        if (shoulder == null) return;
        Vector3 right = model.right, fwd = model.forward;
        // pitch about the side axis (negative = forward/up), then lift out sideways
        Turn(shoulder, right, pitch);
        Turn(shoulder, fwd, side);
        if (elbow != null) Turn(elbow, model.right, bend);
    }

    void Leg(Part leg, Part knee, Part foot, float swing, float kneeBend, float spread, float extraLift)
    {
        if (leg == null) return;
        Turn(leg, model.right, -swing + extraLift);     // negative = leg forward
        Turn(leg, model.forward, spread);               // + = toward the knight's right
        if (knee != null) Turn(knee, model.right, kneeBend);
        if (foot != null) Turn(foot, model.right, -kneeBend * 0.3f);
    }

    static void Move(Part p, Vector3 offset) => p.t.position += offset;
    static void Turn(Part p, Vector3 axis, float deg) => p.t.rotation = Quaternion.AngleAxis(deg, axis) * p.t.rotation;
}
