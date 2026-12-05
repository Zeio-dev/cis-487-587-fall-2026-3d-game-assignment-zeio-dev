using UnityEngine;

/// <summary>
/// Animates the Rockling in code by turning its bones (Body, Jaw, LegFL/FR/BL/BR) - no Animator needed.
/// Idle breathing + jaw grind, a waddling diagonal trot that speeds up with movement, rearing back before a
/// headbutt, the headbutt itself, a flinch when hit, and toppling onto its side when it dies.
/// Based on the actions in build_rockling.py; works whatever axes the FBX came in with.
/// </summary>
[AddComponentMenu("Enemies/Rockling Rig")]
public class RocklingRig : MonoBehaviour
{
    public enum Pose { Idle, Windup, Headbutt, Recover, Dead }

    [Tooltip("The imported model. Left empty = the child called Model.")]
    public Transform model;

    [Header("Walk")]
    [Tooltip("Steps per second at full speed.")]
    [Min(0.1f)] public float stepRate = 2.2f;
    [Tooltip("How far the legs swing (degrees).")]
    [Range(0f, 60f)] public float legSwing = 28f;

    [Header("Poses")]
    [Min(0.5f)] public float poseSpeed = 12f;

    /// <summary>0 = standing still, 1 = walking at full speed. Set by the Rockling every frame.</summary>
    [HideInInspector] public float moveAmount;

    public Vector3 HeadPosition => jaw != null ? jaw.t.position : transform.position + transform.forward * 0.4f + Vector3.up * 0.3f;

    class Part
    {
        public Transform t; public Vector3 pos; public Quaternion rot;
        public Part(Transform t) { this.t = t; pos = t.localPosition; rot = t.localRotation; }
        public void Reset() { t.localPosition = pos; t.localRotation = rot; }
    }

    Part body, jaw, fl, fr, bl, br;
    Part[] all;
    float unit = 1f;           // model size compared with the 0.6 m original
    bool ready;
    Pose target;

    // smoothed pose values
    float pitch, jawOpen, frontLegs, backLegs, push, roll, drop, splay, walkW, phase, flinch;

    private void Awake() => Init();

    void Init()
    {
        if (ready) return;
        if (!model) model = transform.Find("Model");
        if (!model && transform.childCount > 0) model = transform.GetChild(0);
        if (!model) return;

        Part Get(string n)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
                if (t.name == n) return new Part(t);
            return null;
        }
        body = Get("Body"); jaw = Get("Jaw");
        fl = Get("LegFL"); fr = Get("LegFR"); bl = Get("LegBL"); br = Get("LegBR");
        all = new[] { body, jaw, fl, fr, bl, br };
        if (body == null) Debug.LogWarning("[Rockling Rig] Couldn't find the 'Body' bone in the model.", this);

        float h = 0f;
        foreach (var r in model.GetComponentsInChildren<Renderer>()) h = Mathf.Max(h, r.bounds.size.y);
        unit = h > 0f ? h / 0.6f : 1f;
        phase = Random.value * 10f;
        ready = true;
    }

    public void SetPose(Pose p) => target = p;
    public void Flinch() => flinch = 1f;

    private void LateUpdate()
    {
        if (!ready) { Init(); if (!ready) return; }
        float dt = Time.deltaTime;

        // ---------- targets for this pose (degrees / metres at original size)
        float tPitch = 0f, tJaw = 0f, tFront = 0f, tBack = 0f, tPush = 0f, tRoll = 0f, tDrop = 0f, tSplay = 0f;
        float speed = poseSpeed;
        switch (target)
        {
            case Pose.Windup:     // rear back, mouth open, front feet lift
                tPitch = -20f; tJaw = 25f; tFront = -18f; tBack = -10f; tPush = -0.07f; tDrop = -0.02f;
                speed = poseSpeed * 0.7f;
                break;
            case Pose.Headbutt:   // slam the brow forward and down
                tPitch = 28f; tJaw = -2f; tFront = 22f; tBack = 28f;  tPush = 0.14f; tDrop = 0.03f;
                speed = poseSpeed * 2.5f;
                break;
            case Pose.Recover:
                tPitch = 8f; tJaw = 6f; tFront = 8f; tBack = 6f;
                break;
            case Pose.Dead:       // topple onto its side, legs splayed
                tRoll = 90f; tJaw = 32f; tSplay = 45f; tDrop = 0.08f;
                speed = poseSpeed * 0.6f;
                break;
        }

        float k = 1f - Mathf.Exp(-speed * dt);
        pitch = Mathf.Lerp(pitch, tPitch, k); jawOpen = Mathf.Lerp(jawOpen, tJaw, k);
        frontLegs = Mathf.Lerp(frontLegs, tFront, k); backLegs = Mathf.Lerp(backLegs, tBack, k);
        push = Mathf.Lerp(push, tPush, k); roll = Mathf.Lerp(roll, tRoll, k);
        drop = Mathf.Lerp(drop, tDrop, k); splay = Mathf.Lerp(splay, tSplay, k);
        bool canWalk = target == Pose.Idle || target == Pose.Recover;
        walkW = Mathf.MoveTowards(walkW, canWalk ? Mathf.Clamp01(moveAmount) : 0f, dt * 6f);
        flinch = Mathf.MoveTowards(flinch, 0f, dt * 5f);
        phase += dt * stepRate * Mathf.PI * 2f * Mathf.Max(walkW, 0.15f);

        // ---------- rebuild the pose from rest every frame
        foreach (var p in all) p?.Reset();
        Vector3 up = transform.up, right = transform.right, fwd = transform.forward;
        float t = Time.time;
        float s = Mathf.Sin(phase);
        float idleW = 1f - walkW;

        if (body != null)
        {
            // idle breathing + walk waddle/bounce
            float breathe = Mathf.Sin(t * 2.6f);
            Move(body, up * (0.008f * breathe * idleW + 0.02f * Mathf.Abs(s) * walkW - drop * 0.6f) * unit
                       + fwd * push * unit);
            Turn(body, right, -2f * breathe * idleW - 3f * walkW + pitch - 14f * flinch);
            Turn(body, fwd, 6f * s * walkW + roll);
            if (flinch > 0f) Move(body, right * Mathf.Sin(t * 60f) * 0.03f * flinch * unit);
        }
        if (jaw != null)
            Turn(jaw, right, (4f + 4f * Mathf.Sin(t * 5.2f)) * idleW + 3f * walkW + jawOpen);   // + = mouth opens

        // legs: diagonal pairs swing together (FL+BR, FR+BL)
        float sw = legSwing * s * walkW;
        Leg(fl, -sw + frontLegs, -splay);
        Leg(br, -sw + backLegs, splay);
        Leg(fr, sw + frontLegs, splay);
        Leg(bl, sw + backLegs, -splay);
    }

    void Leg(Part p, float swing, float sideways)
    {
        if (p == null) return;
        Turn(p, transform.right, swing);
        if (sideways != 0f) Turn(p, transform.forward, sideways);
    }

    static void Move(Part p, Vector3 worldOffset) => p.t.position += worldOffset;
    static void Turn(Part p, Vector3 axis, float deg) => p.t.rotation = Quaternion.AngleAxis(deg, axis) * p.t.rotation;
}
