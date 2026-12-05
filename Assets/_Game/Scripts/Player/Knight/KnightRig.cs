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
    public enum Pose { None, HeavyWindup, HeavyStrike, SwordCharge, SwordRelease, MagicCharge, MagicRelease }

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
    Rigidbody rb;
    PlayerMovement movement;
    PlayerStun stun;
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
        hips = Get("Hips"); torso = Get("Torso"); head = Get("Head"); cape = Get("Cape");
        shR = Get("Shoulder_R"); shL = Get("Shoulder_L"); elR = Get("Elbow_R"); elL = Get("Elbow_L");
        legR = Get("Leg_R"); legL = Get("Leg_L"); kneeR = Get("Knee_R"); kneeL = Get("Knee_L");
        footR = Get("Foot_R"); footL = Get("Foot_L");
        all = new[] { hips, torso, head, cape, shR, shL, elR, elL, legR, legL, kneeR, kneeL, footR, footL };
        rb = GetComponentInParent<Rigidbody>();
        movement = GetComponentInParent<PlayerMovement>();
        stun = GetComponentInParent<PlayerStun>();
        var h = GetComponentInParent<Health>();
        if (h) h.Damaged += _ => flinch = 1f;
        lastFacing = model.forward;
        ready = true;
    }

    public void SetPose(Pose p) => CurrentPose = p;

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
        if (want.sqrMagnitude > 0.0001f && !stunned)
        {
            lastFacing = want.normalized;
            float sharp = CurrentPose != Pose.None ? turnSharpness * 2f : turnSharpness;
            model.rotation = Quaternion.Slerp(model.rotation, Quaternion.LookRotation(lastFacing), 1f - Mathf.Exp(-sharp * dt));
        }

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
        }
        if (stunned) { tShRP = 10f; tShRS = 5f; tElR = -5f; tShLP = 10f; tShLS = -5f; tElL = -5f; tLean = 18f; tDrop = 0.1f; }

        float k = 1f - Mathf.Exp(-(fast ? strikeSpeed : windupSpeed) * dt);
        shRPitch = Mathf.Lerp(shRPitch, tShRP, k); shRSide = Mathf.Lerp(shRSide, tShRS, k); elRBend = Mathf.Lerp(elRBend, tElR, k);
        shLPitch = Mathf.Lerp(shLPitch, tShLP, k); shLSide = Mathf.Lerp(shLSide, tShLS, k); elLBend = Mathf.Lerp(elLBend, tElL, k);
        twist = Mathf.Lerp(twist, tTwist, k); lean = Mathf.Lerp(lean, tLean, k); drop = Mathf.Lerp(drop, tDrop, k);
        stance = Mathf.Lerp(stance, tStance, k);

        // ---------- rebuild from rest
        foreach (var p in all) p?.Reset();
        Vector3 up = model.up, right = model.right, fwd = model.forward;
        float scale = model.lossyScale.y;
        float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
        float breathe = Mathf.Sin(Time.time * 2f);
        float attackW = CurrentPose != Pose.None ? 1f : 0f;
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
