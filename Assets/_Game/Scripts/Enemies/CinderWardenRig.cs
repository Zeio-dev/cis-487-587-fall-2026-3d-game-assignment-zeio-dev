using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Animates the Cinder Warden model in code (no Animator needed).
/// The idle is the same 8-second loop from build_warden.py (body bob, spinning crown, furnace ring,
/// pulsing core, orbiting rubble, swaying arms), rewritten in C#, plus attack poses the AI switches between:
/// fist pull-back/punch (light), arms overhead/slam (heavy), core charge/fire (ranged), flinch and death.
/// Works on the model's part names (Body, Head, Crown, FurnaceRing, Core, UpperArm_L/R, Fist_L/R, Rubble...),
/// so it works whatever axes the FBX came in with.
/// </summary>
[AddComponentMenu("Enemies/Cinder Warden Rig")]
public class CinderWardenRig : MonoBehaviour
{
    public enum Pose { Idle, LightWindup, LightStrike, HeavyWindup, HeavyStrike, RangedCharge, RangedFire, Throw, Dead }

    [Tooltip("The imported model. Left empty = first child.")]
    public Transform model;

    [Header("Idle")]
    [Tooltip("Seconds for one idle loop (8 in Blender).")]
    [Min(0.5f)] public float loopSeconds = 8f;
    [Range(0f, 2f)] public float idleStrength = 1f;

    [Header("Poses")]
    [Tooltip("How fast it moves into windup poses.")]
    [Min(0.5f)] public float windupSpeed = 7f;
    [Tooltip("How fast it moves into strike poses (snappy).")]
    [Min(0.5f)] public float strikeSpeed = 22f;

    public Pose CurrentPose { get; private set; }
    /// <summary>World position of the molten core (where fireballs come from).</summary>
    public Vector3 CorePosition => core != null ? core.t.position : transform.position + Vector3.up * 2.5f;
    public Transform Fist(int arm) => arm == 0 ? fistL?.t : fistR?.t;
    /// <summary>+1 or -1: which side of the body (along transform.right) each arm is on.</summary>
    public float ArmSide(int arm) => arm == 0 ? sideL : sideR;

    class Part
    {
        public Transform t;
        public Vector3 pos, scale;
        public Quaternion rot;
        public Part(Transform t) { this.t = t; pos = t.localPosition; rot = t.localRotation; scale = t.localScale; }
        public void Reset() { t.localPosition = pos; t.localRotation = rot; t.localScale = scale; }
    }

    Part body, head, crown, ring, core, rubble, upperL, upperR, fistL, fistR, shoulderL, shoulderR;
    readonly List<Part> rocks = new List<Part>();
    readonly List<Part> all = new List<Part>();
    Vector3 restArmDirL, restArmDirR;   // rest direction shoulder -> fist, in this object's space
    float sideL = 1f, sideR = -1f;
    bool ready;

    // smoothed pose values
    Vector3 armDirL, armDirR; float armWL, armWR;
    float lean, twist, dip, charge, ringSpeed = 1f, idleW = 1f;
    Pose target; int lightArm;
    float ringAngle, shake, flare;

    private void Awake() => Init();

    void Init()
    {
        if (ready) return;
        if (!model && transform.childCount > 0) model = transform.GetChild(0);
        if (!model) { Debug.LogWarning("[Cinder Warden Rig] No model found.", this); return; }

        var map = new Dictionary<string, Transform>();
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (!map.ContainsKey(t.name)) map[t.name] = t;

        Part Get(string n)
        {
            if (!map.TryGetValue(n, out var t)) return null;
            var p = new Part(t);
            all.Add(p);
            return p;
        }

        body = Get("Body"); head = Get("Head"); crown = Get("Crown"); ring = Get("FurnaceRing");
        core = Get("Core"); rubble = Get("Rubble");
        shoulderL = Get("Shoulder_L"); shoulderR = Get("Shoulder_R");
        upperL = Get("UpperArm_L"); upperR = Get("UpperArm_R");
        fistL = Get("Fist_L"); fistR = Get("Fist_R");
        for (int i = 0; i < 10; i++) { var r = Get($"RubbleRock_{i}"); if (r != null) rocks.Add(r); }

        if (body == null) Debug.LogWarning("[Cinder Warden Rig] Couldn't find 'Body' in the model; idle animation will be partial.", this);

        if (upperL != null && fistL != null)
        {
            restArmDirL = transform.InverseTransformDirection(fistL.t.position - upperL.t.position).normalized;
            sideL = Mathf.Sign(transform.InverseTransformPoint(upperL.t.position).x);
        }
        if (upperR != null && fistR != null)
        {
            restArmDirR = transform.InverseTransformDirection(fistR.t.position - upperR.t.position).normalized;
            sideR = Mathf.Sign(transform.InverseTransformPoint(upperR.t.position).x);
        }
        armDirL = restArmDirL; armDirR = restArmDirR;
        ready = true;
    }

    /// <summary>Switch pose. For light attacks, arm = 0 (L) or 1 (R) chooses which fist punches.</summary>
    public void SetPose(Pose pose, int arm = 0)
    {
        target = pose;
        lightArm = arm;
        CurrentPose = pose;
    }

    /// <summary>Little shake + core flare when hit.</summary>
    public void Flinch() { shake = 1f; flare = 1f; }

    private void LateUpdate()
    {
        if (!ready) { Init(); if (!ready) return; }
        float dt = Time.deltaTime;

        // ---------- where the pose wants everything
        Vector3 dL = restArmDirL, dR = restArmDirR;
        float wL = 0f, wR = 0f, tLean = 0f, tTwist = 0f, tDip = 0f, tCharge = 0f, tRing = 1f, tIdle = 1f;
        float sL = sideL, sR = sideR;
        bool strike = false;

        switch (target)
        {
            case Pose.LightWindup:
                if (lightArm == 0) { dL = new Vector3(sL * 0.5f, 0.1f, -1f); wL = 0.9f; tTwist = -sL * 18f; }
                else { dR = new Vector3(sR * 0.5f, 0.1f, -1f); wR = 0.9f; tTwist = -sR * 18f; }
                tLean = -4f;
                break;
            case Pose.LightStrike:
                if (lightArm == 0) { dL = new Vector3(-sL * 0.1f, -0.15f, 1f); wL = 1f; tTwist = sL * 14f; }
                else { dR = new Vector3(-sR * 0.1f, -0.15f, 1f); wR = 1f; tTwist = sR * 14f; }
                tLean = 10f; strike = true;
                break;
            case Pose.HeavyWindup:
                dL = new Vector3(sL * 0.25f, 1f, -0.25f); dR = new Vector3(sR * 0.25f, 1f, -0.25f);
                wL = wR = 1f; tLean = -12f; tDip = 0.35f; tCharge = 0.4f;
                break;
            case Pose.HeavyStrike:
                dL = new Vector3(sL * 0.1f, -0.75f, 1f); dR = new Vector3(sR * 0.1f, -0.75f, 1f);
                wL = wR = 1f; tLean = 20f; tDip = -0.6f; strike = true;
                break;
            case Pose.RangedCharge:
                dL = new Vector3(sL, -0.2f, 0.35f); dR = new Vector3(sR, -0.2f, 0.35f);
                wL = wR = 0.7f; tLean = -8f; tCharge = 1f; tRing = 5f;
                break;
            case Pose.RangedFire:
                dL = new Vector3(sL * 0.45f, -0.1f, 1f); dR = new Vector3(sR * 0.45f, -0.1f, 1f);
                wL = wR = 0.8f; tLean = 6f; tCharge = 0.25f; tRing = 3f; strike = true;
                break;
            case Pose.Throw:   // one arm flings forward and up, the other stays braced
                if (lightArm == 0) { dL = new Vector3(-sL * 0.15f, 0.35f, 1f); wL = 1f; dR = new Vector3(sR, -0.2f, 0.2f); wR = 0.5f; tTwist = sL * 12f; }
                else { dR = new Vector3(-sR * 0.15f, 0.35f, 1f); wR = 1f; dL = new Vector3(sL, -0.2f, 0.2f); wL = 0.5f; tTwist = sR * 12f; }
                tLean = 6f; tCharge = 0.5f; tRing = 3f; strike = true;
                break;
            case Pose.Dead:
                tLean = 30f; tDip = -1.2f; tIdle = 0.15f; tRing = 0f;
                break;
        }

        float k = 1f - Mathf.Exp(-(strike ? strikeSpeed : windupSpeed) * dt);
        armDirL = Vector3.Slerp(armDirL, dL.normalized, k); armWL = Mathf.Lerp(armWL, wL, k);
        armDirR = Vector3.Slerp(armDirR, dR.normalized, k); armWR = Mathf.Lerp(armWR, wR, k);
        lean = Mathf.Lerp(lean, tLean, k); twist = Mathf.Lerp(twist, tTwist, k); dip = Mathf.Lerp(dip, tDip, k);
        charge = Mathf.Lerp(charge, tCharge, k); ringSpeed = Mathf.Lerp(ringSpeed, tRing, k);
        idleW = Mathf.Lerp(idleW, tIdle, 1f - Mathf.Exp(-2f * dt));
        shake = Mathf.MoveTowards(shake, 0f, dt * 5f);
        flare = Mathf.MoveTowards(flare, 0f, dt * 3f);

        // ---------- start from the rest pose every frame (so nothing drifts), then layer idle + pose
        foreach (var p in all) p.Reset();

        const float TAU = Mathf.PI * 2f;
        float t = Time.time / loopSeconds;
        float idle = idleStrength * idleW;
        float s = transform.lossyScale.y;
        Vector3 up = transform.up, right = transform.right, fwd = transform.forward;
        ringAngle += dt * 360f / loopSeconds * ringSpeed;

        if (body != null)
        {
            Move(body, up * (0.09f * Mathf.Sin(TAU * 2f * t) * idle + dip) * s);
            Turn(body, fwd, 1.2f * Mathf.Sin(TAU * t) * idle);
            Turn(body, up, 3f * Mathf.Sin(TAU * t) * idle + twist);
            Turn(body, right, lean);
            if (shake > 0f)
                Move(body, (right * Mathf.Sin(Time.time * 70f) + fwd * Mathf.Cos(Time.time * 53f)) * 0.08f * shake * s);
        }
        if (head != null)
        {
            Turn(head, right, 4f * Mathf.Sin(TAU * 2f * t + 1f) * idle);
            Turn(head, up, 6f * Mathf.Sin(TAU * t + 0.5f) * idle);
        }
        if (crown != null)
        {
            Turn(crown, up, 360f * t);
            Move(crown, up * 0.04f * Mathf.Sin(TAU * 4f * t) * idle * s);
        }
        if (ring != null) Turn(ring, fwd, -ringAngle);
        if (core != null)
            core.t.localScale = core.scale * (1f + 0.1f * Mathf.Sin(TAU * 4f * t) * idle + 0.7f * charge + 0.4f * flare);
        if (rubble != null) Turn(rubble, up, -360f * t);
        for (int i = 0; i < rocks.Count; i++)
        {
            float ph = i * 1.3f;
            Move(rocks[i], up * 0.07f * Mathf.Sin(TAU * 2f * t + ph) * idle * s);
            Turn(rocks[i], new Vector3(Mathf.Sin(ph), 1f, Mathf.Cos(ph)).normalized, 360f * t * (i % 2 == 0 ? -1f : 1f));
        }
        if (shoulderL != null) Move(shoulderL, up * 0.05f * Mathf.Sin(TAU * 2f * t + 0.6f) * idle * s);
        if (shoulderR != null) Move(shoulderR, up * 0.05f * Mathf.Sin(TAU * 2f * t + Mathf.PI + 0.6f) * idle * s);
        if (upperL != null) Turn(upperL, right, 7f * Mathf.Sin(TAU * t) * idle);
        if (upperR != null) Turn(upperR, right, 7f * Mathf.Sin(TAU * t + Mathf.PI) * idle);

        // arms: rotate each whole arm from its rest direction toward the pose direction
        AimArm(upperL, restArmDirL, armDirL, armWL);
        AimArm(upperR, restArmDirR, armDirR, armWR);
    }

    void AimArm(Part upper, Vector3 restDir, Vector3 dir, float w)
    {
        if (upper == null || w <= 0.001f) return;
        Quaternion local = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(restDir, dir), w);
        Quaternion world = transform.rotation * local * Quaternion.Inverse(transform.rotation);
        upper.t.rotation = world * upper.t.rotation;
    }

    static void Move(Part p, Vector3 worldOffset) => p.t.position += worldOffset;
    static void Turn(Part p, Vector3 worldAxis, float degrees) => p.t.rotation = Quaternion.AngleAxis(degrees, worldAxis) * p.t.rotation;

    private void OnDrawGizmosSelected()
    {
        // which way the Warden faces
        Gizmos.color = new Color(1f, 0.5f, 0.1f);
        Vector3 a = transform.position + Vector3.up * 0.2f;
        Gizmos.DrawLine(a, a + transform.forward * 3f);
        Gizmos.DrawWireSphere(a + transform.forward * 3f, 0.2f);
    }
}
