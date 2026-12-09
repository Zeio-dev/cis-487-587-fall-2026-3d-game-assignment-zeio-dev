using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// The player's SHADOW DOUBLE, made by the Abyss Drake: the player's own model in pitch black with glowing red eyes,
/// with the player's own stats and moveset (read from the player's components when it rises):
///   - same max health, run / sprint speed, flash step distance, sword / fireball / ability damage
///   - sword combo (the player's own swing poses, up to 4 hits) and heavy slam, fireball, flash step ("shadow step").
///     It never blocks, and after every attack it takes a breather (backs off, open to a counter); each move has a cooldown
///   - its own LIMIT gauge (same size as the player's ultimate): fills as it fights; spends it on THUNDER and
///     FIRE BOLT like the player does, and when full unleashes its LIMIT: faster, harder hits and ONE 3x ultimate
///     ability (thunder storm or fire bolt rush), which ends it. It never uses Ice Mirror.
///   - copies the player: when the player uses an ability it answers with the same one; when the player dodges it
///     shadow-steps too; when the player unleashes their ultimate it unleashes its limit if it can
///   - ABSORBS Rocklings to heal (kneels and drains them) at 75% / 25% / 5% health
///   - the Abyss Drake's orbs and meteors don't touch it
/// Uses the player's idle / walk / run / sprint / kneel animations (from Humanoid Locomotion), blended by speed
/// the same way, with the player's Knight Rig attack poses on top.
/// </summary>
[AddComponentMenu("")]
public class ShadowDouble : MonoBehaviour
{
    public static readonly Color EyeRed = new Color(1f, 0.05f, 0.03f);
    public static readonly Color Dark = new Color(0.35f, 0.05f, 0.5f);
    public static readonly List<ShadowDouble> All = new List<ShadowDouble>();
    static Material shadowMat;

    // ---------------------------------------------------------------- copied from the player
    float walkSpeed = 7f, sprintSpeed = 10f, stepDistance = 5f;
    int comboLength = 7;
    float lightDamage = 8f, lastHitMultiplier = 1.6f, lightRange = 2.1f, lightKnockback = 3f;
    float heavyDamage = 18f, heavyRange = 2.4f, heavyKnockback = 7f;
    float fireballDamage = 10f, fireballSpeed = 18f;
    float thunderRadius = 7f, thunderUltRadius = 30f, thunderDuration = 3f, thunderUltDuration = 4.5f, thunderPulse = 0.6f, thunderDamage = 6f;
    float fireBoltDamage = 30f, fireBoltStun = 3f, fireBoltSpeed = 24f, rushSpeed = 34f, rushRadius = 8f;
    float ultMultiplier = 3f, thunderCost = 15f, fireBoltCost = 25f, gaugeMax = 50f, limitSeconds = 15f;

    // ---------------------------------------------------------------- tuning of its own
    [Tooltip("Wind-up before each sword swing (so the player can react).")]
    public float minSwingWindup = 0.32f;
    [Tooltip("Most sword swings in one combo (it also never goes past the player's own combo length).")]
    public int maxComboHits = 4;
    [Header("Breathers after attacking (seconds) - it backs off and can be punished")]
    public Vector2 recoverAfterCombo = new Vector2(1.3f, 1.9f);
    public float recoverAfterHeavy = 1.7f, recoverAfterMagic = 1.5f;
    [Header("Cooldowns (seconds) before a move can be used again")]
    public float heavyCooldown = 6f, fireballCooldown = 5f, fireBoltCooldown = 10f, thunderCooldown = 12f, stepCooldown = 3f;
    [Tooltip("Heals this fraction of its max health per Rockling absorbed.")]
    public float absorbHeal = 0.25f;
    [Tooltip("It may absorb a Rockling only once at each of these health levels (fraction of max), in order. " +
             "Hitting it mid-drain wastes that heal.")]
    public float[] healAt = { 0.75f, 0.25f, 0.05f };
    public float gaugePerHitDealt = 2.5f, gaugePerHitTaken = 1.5f, gaugePerSecond = 0.8f;

    int healsUsed;

    /// <summary>True when its health has dropped to the next heal level and that heal hasn't been used yet.</summary>
    public bool Hungry => health && !health.IsDead && healsUsed < healAt.Length && health.Normalized <= healAt[healsUsed];
    public Health Health => health;
    public float Gauge { get; private set; }
    public bool LimitOn => Time.time < limitUntil;

    Health health;
    Transform player;
    Health playerHealth;
    Rigidbody playerRb;
    KnightCombat playerCombat;
    PlayerAbilities playerAbilities;
    PlayerDefense playerDefense;
    PlayerUltimate playerUltimate;
    Vector3 arenaCentre;
    float arenaRadius;

    Transform model;
    Animator anim;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable[] clips;                 // idle, walk, run, sprint, kneel
    AnimationClip kneelClip;
    float clipWalkSpeed = 1.6f, clipRunSpeed = 5f, clipSprintSpeed = 8.5f;
    bool hasGraph;
    float speedSmoothed, kneelW;

    // attack poses laid over the animation, the same ones the player's Knight Rig uses
    enum Pose { None, LightWindup, LightStrike, HeavyWindup, HeavyStrike, SwordRush, MagicCharge, MagicRelease, Kneel }
    Pose pose;
    int lightVariant;
    Transform hipsBone, chestBone, shR, elR, shL, elL;
    float shRPitch, shRSide, elRBend, shLPitch, shLSide, elLBend, twist, lean, drop, poseBlend;
    Vector3 lastPos;
    readonly List<Mesh> baked = new List<Mesh>();

    Coroutine brain;
    bool rising = true, dying;
    float limitUntil = -1f, nextReact, nextFireball, nextFireBolt, nextThunder, nextHeavy, nextStep;
    bool limitUltUsed;
    int mimicAbility = -1;
    bool mimicStep, mimicLimit;
    Rockling absorbing;
    ArcCrackle limitAura;

    // ===================================================================== spawning
    public static ShadowDouble Spawn(GameObject player, Vector3 at, float hp, Vector3 arenaCentre, float arenaRadius)
    {
        Vector3 face = player.transform.position - at; face.y = 0f;
        var root = new GameObject("Shadow Double");
        root.transform.SetPositionAndRotation(at, face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : player.transform.rotation);
        var d = root.AddComponent<ShadowDouble>();
        d.player = player.transform;
        d.arenaCentre = arenaCentre; d.arenaRadius = arenaRadius;
        d.CopyPlayer(player);

        d.health = root.AddComponent<Health>();
        var ph = player.GetComponent<Health>();
        d.health.SetMaxHealth(hp > 0f ? hp : (ph ? ph.Max : 50f));
        d.health.Damaged += d.OnDamaged;
        d.health.Died += _ => d.Dissolve();
        var cap = root.AddComponent<CapsuleCollider>();
        cap.height = 1.8f; cap.radius = 0.4f; cap.center = Vector3.up * 0.9f;

        var bar = root.AddComponent<EnemyHealthBar>();
        bar.health = d.health;
        bar.displayName = "Shadow";
        bar.showBossBar = false;
        bar.alwaysShow = true;
        bar.overheadHeight = 2.4f;
        bar.overheadSize = new Vector2(110f, 10f);
        bar.barColors = new[] { new Color(0.45f, 0.1f, 0.6f) };

        d.BuildBody(player);
        d.AddEyes();
        d.brain = d.StartCoroutine(d.Brain());
        return d;
    }

    void CopyPlayer(GameObject p)
    {
        playerHealth = p.GetComponent<Health>();
        playerRb = p.GetComponent<Rigidbody>();
        if (p.TryGetComponent(out PlayerMovement mv)) { walkSpeed = mv.walkSpeed; sprintSpeed = mv.sprintSpeed; stepDistance = mv.dodgeDistance; }
        if (p.TryGetComponent(out playerCombat))
        {
            comboLength = playerCombat.comboLength; lightDamage = playerCombat.lightDamage; lastHitMultiplier = playerCombat.lastHitMultiplier;
            lightRange = playerCombat.lightRange; lightKnockback = playerCombat.lightKnockback;
            heavyDamage = playerCombat.heavyDamage; heavyRange = playerCombat.heavyRange; heavyKnockback = playerCombat.heavyKnockback;
            fireballDamage = playerCombat.fireballDamage.x;
        }
        if (p.TryGetComponent(out playerAbilities))
        {
            var a = playerAbilities;
            thunderRadius = a.thunderRadius; thunderUltRadius = a.thunderUltimateRadius; thunderDuration = a.thunderDuration;
            thunderUltDuration = a.thunderUltimateDuration; thunderPulse = a.thunderPulse; thunderDamage = a.thunderDamage;
            fireBoltDamage = a.fireBoltDamage; fireBoltStun = a.fireBoltStunSeconds; fireBoltSpeed = a.fireBoltSpeed;
            rushSpeed = a.rushSpeed; rushRadius = a.rushExplosionRadius; ultMultiplier = a.ultimateMultiplier;
            if (a.abilities != null && a.abilities.Length >= 2) { thunderCost = a.abilities[0].ultimateCost; fireBoltCost = a.abilities[1].ultimateCost; }
            playerAbilities.Used += OnPlayerAbility;
        }
        if (p.TryGetComponent(out playerUltimate))
        {
            gaugeMax = playerUltimate.Max; limitSeconds = playerUltimate.duration;
            playerUltimate.ActiveChanged += OnPlayerUltimate;
        }
        if (p.TryGetComponent(out playerDefense)) playerDefense.onDodge.AddListener(OnPlayerDodge);
    }

    // copying the player's moves
    void OnPlayerAbility(int slot, bool ult) { if (slot == 0 || slot == 1) mimicAbility = slot; }   // never Ice Mirror
    void OnPlayerDodge() => mimicStep = true;
    void OnPlayerUltimate(bool on) { if (on) mimicLimit = true; }

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    // ===================================================================== body
    void BuildBody(GameObject player)
    {
        var loco = player.GetComponentInChildren<HumanoidLocomotion>();
        Animator src = loco && loco.animator ? loco.animator : player.GetComponentInChildren<Animator>();
        model = new GameObject("Model").transform;
        model.SetParent(transform, false);
        // the shadow's root sits on the floor, so measure the player's body from the floor under their feet
        // (not from their root, which may be higher up), so it stands exactly as the player does
        Vector3 pp = player.transform.position;
        Vector3 feet = new Vector3(pp.x, EnemyFinder.Ground(pp, 0.5f, 3f).y, pp.z);
        Quaternion invRot = Quaternion.Inverse(player.transform.rotation);

        if (src && src.isHuman)
        {
            // copy the player's model while switched off (so none of its scripts wake up), strip it to just the looks
            var holder = new GameObject("holder"); holder.SetActive(false);
            var copy = Instantiate(src.gameObject, holder.transform);
            foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(mb);
            foreach (var c in copy.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var j in copy.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
            foreach (var r in copy.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(r);
            foreach (var l in copy.GetComponentsInChildren<Light>(true)) DestroyImmediate(l);
            foreach (var a in copy.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(a);
            foreach (var tr in copy.GetComponentsInChildren<TrailRenderer>(true)) DestroyImmediate(tr);
            foreach (var lr in copy.GetComponentsInChildren<LineRenderer>(true)) DestroyImmediate(lr);
            foreach (var pr in copy.GetComponentsInChildren<ParticleSystemRenderer>(true)) DestroyImmediate(pr);
            foreach (var ps in copy.GetComponentsInChildren<ParticleSystem>(true)) DestroyImmediate(ps);

            Transform p = player.transform;
            copy.transform.SetParent(model, false);
            copy.transform.localPosition = Divide(invRot * (src.transform.position - feet), p.lossyScale);
            copy.transform.localRotation = Quaternion.Inverse(p.rotation) * src.transform.rotation;
            copy.transform.localScale = Divide(src.transform.lossyScale, p.lossyScale);
            Destroy(holder);

            Paint(copy.transform);
            anim = copy.GetComponent<Animator>();
            if (anim && loco && loco.idle)
            {
                // the same clips and the same speed blend as the player's Humanoid Locomotion
                anim.runtimeAnimatorController = null;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                kneelClip = loco.kneel;
                clipWalkSpeed = loco.walkSpeed; clipRunSpeed = loco.runSpeed; clipSprintSpeed = loco.sprintSpeed;
                graph = PlayableGraph.Create("Shadow Double");
                graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
                var walk = loco.walk ? loco.walk : loco.idle;
                var run = loco.run ? loco.run : walk;
                var list = new[] { loco.idle, walk, run, loco.sprint ? loco.sprint : run, loco.kneel ? loco.kneel : loco.idle };
                mixer = AnimationMixerPlayable.Create(graph, list.Length);
                clips = new AnimationClipPlayable[list.Length];
                for (int i = 0; i < list.Length; i++)
                {
                    clips[i] = AnimationClipPlayable.Create(graph, list[i]);
                    clips[i].SetApplyFootIK(true);
                    graph.Connect(clips[i], 0, mixer, i);
                }
                mixer.SetInputWeight(0, 1f);
                var output = AnimationPlayableOutput.Create(graph, "Shadow", anim);
                output.SetSourcePlayable(mixer);
                graph.Play();
                hasGraph = true;
            }
            if (anim && anim.isHuman)
            {
                hipsBone = anim.GetBoneTransform(HumanBodyBones.Hips);
                chestBone = anim.GetBoneTransform(HumanBodyBones.Chest);
                if (!chestBone) chestBone = anim.GetBoneTransform(HumanBodyBones.Spine);
                shR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); elR = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                shL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); elL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            }
            return;
        }

        // no humanoid: a still copy of the player's meshes, as they stand right now
        Quaternion inv = Quaternion.Inverse(player.transform.rotation);
        foreach (var r in player.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            Mesh mesh; Vector3 scale;
            if (r is SkinnedMeshRenderer smr) { mesh = new Mesh(); smr.BakeMesh(mesh, true); baked.Add(mesh); scale = Vector3.one; }
            else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh) { mesh = mf.sharedMesh; scale = r.transform.lossyScale; }
            else continue;
            var part = new GameObject(r.name);
            part.transform.SetParent(model, false);
            part.transform.localPosition = inv * (r.transform.position - feet);
            part.transform.localRotation = inv * r.transform.rotation;
            part.transform.localScale = scale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>();
        }
        Paint(model);
    }

    public static Material ShadowMaterial
    {
        get
        {
            if (shadowMat) return shadowMat;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            shadowMat = new Material(shader) { name = "Shadow Double (generated)" };
            var c = new Color(0.01f, 0.01f, 0.015f);
            if (shadowMat.HasProperty("_BaseColor")) shadowMat.SetColor("_BaseColor", c);
            shadowMat.color = c;
            if (shadowMat.HasProperty("_Smoothness")) shadowMat.SetFloat("_Smoothness", 0.15f);   // matte: stays black in bright rooms
            shadowMat.EnableKeyword("_EMISSION");
            if (shadowMat.HasProperty("_EmissionColor")) shadowMat.SetColor("_EmissionColor", new Color(0.03f, 0f, 0.05f));
            return shadowMat;
        }
    }

    static Vector3 Divide(Vector3 a, Vector3 b) =>
        new Vector3(b.x != 0f ? a.x / b.x : a.x, b.y != 0f ? a.y / b.y : a.y, b.z != 0f ? a.z / b.z : a.z);

    static void Paint(Transform t)
    {
        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
        {
            var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++) mats[i] = ShadowMaterial;
            r.sharedMaterials = mats;
        }
    }

    void AddEyes()
    {
        Transform headBone = anim ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        float s = anim ? Mathf.Max(0.5f, anim.transform.lossyScale.y) : 1f;
        Vector3 headPos = headBone ? headBone.position : transform.position + Vector3.up * 1.6f;
        Transform parent = headBone ? headBone : transform;
        Vector3 fwd = transform.forward, right = transform.right;
        var eyeMat = FxUtil.Glowing(EyeRed, 8f);
        foreach (float side in new[] { -1f, 1f })
        {
            var eye = FxUtil.Shape(PrimitiveType.Sphere, "Eye", null, eyeMat).transform;
            eye.position = headPos + Vector3.up * 0.08f * s + fwd * 0.1f * s + right * side * 0.035f * s;
            eye.localScale = new Vector3(0.035f, 0.022f, 0.02f) * s;
            eye.rotation = transform.rotation;
            eye.SetParent(parent, true);
        }
        // (no eye light: it lit the black body up red)
    }

    // ===================================================================== the brain
    IEnumerator Brain()
    {
        yield return Rise();
        while (true)
        {
            if (!player || !playerHealth || playerHealth.IsDead) { yield return null; continue; }

            // copy what the player just did
            if (mimicStep) { mimicStep = false; if (Time.time >= nextStep) { nextStep = Time.time + stepCooldown; yield return FlankStep(); } }
            if (mimicLimit) { mimicLimit = false; if (Gauge >= gaugeMax && !LimitOn) yield return Limit(); }
            if (mimicAbility >= 0)
            {
                int slot = mimicAbility; mimicAbility = -1;
                if (slot == 0 && Gauge >= thunderCost && Time.time >= nextThunder)
                { Gauge -= thunderCost; nextThunder = Time.time + thunderCooldown; yield return Thunder(false); yield return Recover(recoverAfterMagic); }
                else if (slot == 1 && Gauge >= fireBoltCost && Time.time >= nextFireBolt)
                { Gauge -= fireBoltCost; nextFireBolt = Time.time + fireBoltCooldown; yield return FireBolt(false); yield return Recover(recoverAfterMagic); }
            }

            // hungry: go eat a Rockling
            if (Hungry && FindRockling(out Rockling food)) { yield return Absorb(food); continue; }

            // a full gauge: LIMIT
            if (!LimitOn && Gauge >= gaugeMax) { yield return Limit(); continue; }
            // in the limit: one 3x ability ends it
            if (LimitOn && !limitUltUsed && Time.time > limitUntil - limitSeconds + 3f)
            {
                limitUltUsed = true;
                if (Random.value < 0.5f) yield return Thunder(true); else yield return FireBolt(true);
                EndLimit();
                yield return Recover(recoverAfterMagic * 1.5f);         // spent: a long opening
                continue;
            }

            float dist = FlatDist();
            float r = Random.value;
            float now = Time.time;
            if (!LimitOn && Gauge >= fireBoltCost && now >= nextFireBolt && dist > 6f && r < 0.25f)
            {
                Gauge -= fireBoltCost; nextFireBolt = now + fireBoltCooldown;
                yield return FireBolt(false);
                yield return Recover(recoverAfterMagic);
            }
            else if (!LimitOn && Gauge >= thunderCost && now >= nextThunder && dist < thunderRadius && r < 0.2f)
            {
                Gauge -= thunderCost; nextThunder = now + thunderCooldown;
                yield return Thunder(false);
                yield return Recover(recoverAfterMagic);
            }
            else if (dist > 8f && now >= nextFireball && r < 0.45f)
            {
                yield return Fireball();
                yield return Recover(recoverAfterMagic * 0.6f);
            }
            else if (dist > lightRange + 0.3f)
            {
                if (dist > 6f && r < 0.4f && now >= nextStep) { nextStep = now + stepCooldown; yield return StepTo(player.position - FlatDir() * (lightRange * 0.8f)); }
                else yield return Chase(0.8f);
            }
            else if (r < 0.25f && now >= nextHeavy)
            {
                nextHeavy = now + heavyCooldown;
                yield return Heavy();
                yield return Recover(recoverAfterHeavy);
            }
            else
            {
                yield return Combo();
                yield return Recover(Random.Range(recoverAfterCombo.x, recoverAfterCombo.y));
            }

            yield return new WaitForSeconds(Random.Range(0.25f, 0.5f));
        }
    }

    /// <summary>
    /// The breather after an attack: it stays facing the player and drifts back at a walk, open to a counter.
    /// (Shorter during its limit.)
    /// </summary>
    IEnumerator Recover(float seconds)
    {
        pose = Pose.None;
        seconds *= LimitOn ? 0.6f : 1f;
        float side = Random.value < 0.5f ? 1f : -1f;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (!player) yield break;
            Face(player.position, 360f);
            Vector3 away = -FlatDir(), strafe = Vector3.Cross(Vector3.up, FlatDir()) * side;
            Vector3 drift = (FlatDist() < 3.5f ? away * 0.8f : Vector3.zero) + strafe * 0.5f;
            Move(drift.normalized * clipWalkSpeed * 0.8f * Time.deltaTime);
            yield return null;
        }
    }

    IEnumerator Rise()
    {
        rising = true;
        health.Invulnerable = true;
        var pool = FxUtil.Shape(PrimitiveType.Cylinder, "Shadow Pool", null, FxUtil.Unlit(new Color(0f, 0f, 0f, 0.85f), true)).transform;
        pool.position = transform.position + Vector3.up * 0.03f;
        const float seconds = 1.4f;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = t / seconds;
            pool.localScale = new Vector3(1.8f, 0.01f, 1.8f) * Mathf.Min(1f, k * 3f);
            model.localPosition = Vector3.down * 1.9f * (1f - Mathf.SmoothStep(0f, 1f, k));
            if (Random.value < 0.25f) PlaceholderSparkle.Spawn(transform.position + Vector3.up * 0.3f, new Vector3(1.2f, 0.4f, 1.2f), AbyssDrakeAI.Purple, Color.black, 4);
            yield return null;
        }
        model.localPosition = Vector3.zero;
        health.Invulnerable = false;
        rising = false;
        lastPos = transform.position;
        Destroy(pool.gameObject, 0.5f);
        yield return new WaitForSeconds(0.4f);
    }

    // ===================================================================== update: animation, gauge, reactions
    private void Update()
    {
        if (dying || !player) return;
        float dt = Time.deltaTime;

        Gauge = Mathf.Min(gaugeMax, Gauge + gaugePerSecond * dt);

        // the player swings at it up close while it's not attacking: now and then it side-steps (it never blocks)
        if (!rising && pose == Pose.None && !absorbing && Time.time >= nextReact && Time.time >= nextStep &&
            playerCombat && playerCombat.IsAttacking && FlatDist() < 3.2f)
        {
            nextReact = Time.time + 2.5f;
            if (Random.value < 0.2f) { nextStep = Time.time + stepCooldown; Interrupt(); StartCoroutine(Restart(FlankStep())); }
        }

        // animation: the player's own idle / walk / run / sprint blend, from how fast it actually moved
        float speed = dt > 0f ? new Vector2(transform.position.x - lastPos.x, transform.position.z - lastPos.z).magnitude / dt : 0f;
        lastPos = transform.position;
        if (speed > sprintSpeed * 2.5f) speed = speedSmoothed;            // a blink isn't running
        speedSmoothed = Mathf.Lerp(speedSmoothed, speed, 1f - Mathf.Exp(-8f * dt));
        if (hasGraph)
        {
            float s = speedSmoothed;
            float wIdle = 0f, wWalk = 0f, wRun = 0f, wSprint = 0f;
            if (s <= clipWalkSpeed) { float t = s / clipWalkSpeed; wIdle = 1f - t; wWalk = t; }
            else if (s <= clipRunSpeed) { float t = (s - clipWalkSpeed) / (clipRunSpeed - clipWalkSpeed); wWalk = 1f - t; wRun = t; }
            else { float t = Mathf.Clamp01((s - clipRunSpeed) / Mathf.Max(0.1f, clipSprintSpeed - clipRunSpeed)); wRun = 1f - t; wSprint = t; }

            if (kneelClip && kneelW > 0f && clips[4].GetTime() >= kneelClip.length) { clips[4].SetTime(kneelClip.length); clips[4].SetSpeed(0); }
            float rest = 1f - kneelW;
            mixer.SetInputWeight(0, wIdle * rest);
            mixer.SetInputWeight(1, wWalk * rest);
            mixer.SetInputWeight(2, wRun * rest);
            mixer.SetInputWeight(3, wSprint * rest);
            mixer.SetInputWeight(4, kneelW);

            // play the moving clips faster/slower so the feet match the ground (no sliding)
            float rate = 1f;
            if (s > 0.2f)
            {
                float clipSpeed = s <= clipWalkSpeed ? clipWalkSpeed
                                : s <= clipRunSpeed ? Mathf.Lerp(clipWalkSpeed, clipRunSpeed, wRun)
                                : Mathf.Lerp(clipRunSpeed, clipSprintSpeed, wSprint);
                rate = Mathf.Clamp(s / Mathf.Max(clipSpeed, 0.1f), 0.7f, 1.5f);
            }
            for (int i = 1; i <= 3; i++) clips[i].SetSpeed(rate);
        }

        if (limitAura && !LimitOn) EndLimit();
    }

    // ===================================================================== attack poses (the player's Knight Rig poses)
    private void LateUpdate()
    {
        if (dying || !anim || shR == null) return;
        float dt = Time.deltaTime;

        float tShRP = 0f, tShRS = 10f, tElR = -20f, tShLP = 0f, tShLS = -10f, tElL = -15f, tTwist = 0f, tLean = 0f, tDrop = 0f;
        bool fast = false;
        switch (pose)
        {
            case Pose.HeavyWindup:  tShRP = -165f; tShRS = 15f; tElR = -35f; tShLP = -40f; tShLS = -15f; tElL = -30f; tTwist = -12f; tLean = -10f; tDrop = 0.03f; break;
            case Pose.HeavyStrike:  tShRP = -40f; tShRS = 5f; tElR = -5f; tShLP = 15f; tShLS = -20f; tElL = -20f; tTwist = 10f; tLean = 24f; tDrop = 0.14f; fast = true; break;
            case Pose.SwordRush:    tShRP = -75f; tShRS = 25f; tElR = -5f; tShLP = 10f; tShLS = -30f; tElL = -20f; tTwist = -50f; tLean = 14f; tDrop = 0.08f; fast = true; break;
            case Pose.MagicCharge:  tShRP = 20f; tShRS = 15f; tElR = -10f; tShLP = -80f; tShLS = -8f; tElL = -12f; tTwist = 18f; tLean = -3f; tDrop = 0.04f; break;
            case Pose.MagicRelease: tShRP = 25f; tShRS = 20f; tElR = -10f; tShLP = -95f; tShLS = -2f; tElL = 0f; tTwist = 28f; tLean = 9f; tDrop = 0.02f; fast = true; break;
            case Pose.Kneel:        tShRP = -40f; tShRS = 10f; tElR = -60f; tShLP = -55f; tShLS = -10f; tElL = -20f; tLean = 10f; break;   // drains with an outstretched hand
            case Pose.LightWindup:
            case Pose.LightStrike:
            {
                int v = Mathf.Clamp(lightVariant, 0, 6);
                var t = pose == Pose.LightWindup ? KnightRig.LightWind : KnightRig.LightHit;
                tShRP = t[v, 0]; tShRS = t[v, 1]; tElR = t[v, 2]; tTwist = t[v, 3]; tLean = t[v, 4]; tDrop = t[v, 5];
                tShLP = v == 6 ? tShRP : -30f; tShLS = v == 6 ? -tShRS : -25f; tElL = v == 6 ? tElR : -40f;
                fast = pose == Pose.LightStrike;
                break;
            }
        }
        float k = 1f - Mathf.Exp(-(fast ? 30f : 12f) * dt);
        shRPitch = Mathf.Lerp(shRPitch, tShRP, k); shRSide = Mathf.Lerp(shRSide, tShRS, k); elRBend = Mathf.Lerp(elRBend, tElR, k);
        shLPitch = Mathf.Lerp(shLPitch, tShLP, k); shLSide = Mathf.Lerp(shLSide, tShLS, k); elLBend = Mathf.Lerp(elLBend, tElL, k);
        twist = Mathf.Lerp(twist, tTwist, k); lean = Mathf.Lerp(lean, tLean, k); drop = Mathf.Lerp(drop, tDrop, k);
        poseBlend = Mathf.MoveTowards(poseBlend, pose != Pose.None ? 1f : 0f, dt * (pose != Pose.None ? 12f : 5f));

        float w = poseBlend;
        if (w <= 0.001f) return;
        Transform m = anim.transform;
        Vector3 up = m.up, right = m.right, fwd = m.forward;
        if (chestBone) { Turn(chestBone, up, twist * w); Turn(chestBone, right, lean * w); }
        if (hipsBone) hipsBone.position -= up * drop * w * m.lossyScale.y;
        Turn(shR, right, shRPitch * w); Turn(shR, fwd, shRSide * w);
        if (elR) Turn(elR, right, elRBend * w);
        if (shL) { Turn(shL, right, shLPitch * w); Turn(shL, fwd, shLSide * w); }
        if (elL) Turn(elL, right, elLBend * w);
    }

    static void Turn(Transform t, Vector3 axis, float deg) => t.rotation = Quaternion.AngleAxis(deg, axis) * t.rotation;

    IEnumerator Restart(IEnumerator first)
    {
        yield return first;
        if (!dying && brain == null) brain = StartCoroutine(Brain());
    }

    /// <summary>Stops whatever it's doing (the brain restarts after the interrupting move).</summary>
    void Interrupt()
    {
        if (brain != null) StopCoroutine(brain);
        brain = null;
        pose = Pose.None; kneelW = 0f;
        ReleaseFood();
    }

    // ===================================================================== movement
    IEnumerator Chase(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float d = FlatDist();
            if (d <= lightRange * 0.9f) yield break;
            Face(player.position, 720f);
            float speed = (d > 6f ? sprintSpeed : walkSpeed) * (LimitOn ? 1.25f : 1f);
            Move(FlatDir() * Mathf.Min(speed * Time.deltaTime, d - lightRange * 0.8f));
            yield return null;
        }
    }

    /// <summary>The flash step, shadow style: instant, with a dark afterimage and streak.</summary>
    void Blink(Vector3 to)
    {
        Vector3 from = transform.position;
        FlashStepFx.Afterimage(transform, Dark, 0.35f);
        to = EnemyFinder.Ground(ClampToArena(to, 1f) + Vector3.up * 1.5f, 0.5f, 4f);
        if (Mathf.Abs(to.y - from.y) > 2f) to.y = from.y;
        transform.position = to;
        lastPos = to;
        FlashStepFx.Streak(from + Vector3.up, to + Vector3.up, Dark);
        PlaceholderSparkle.Spawn(to + Vector3.up * 0.8f, new Vector3(0.8f, 1.4f, 0.8f), Dark, Color.black, 16);
        Face(player ? player.position : to + transform.forward, 9999f);
    }

    IEnumerator StepTo(Vector3 to)
    {
        Vector3 d = Flat(to - transform.position);
        if (d.magnitude > stepDistance) to = transform.position + d.normalized * stepDistance;
        Blink(to);
        yield return new WaitForSeconds(0.1f);
    }

    IEnumerator FlankStep()
    {
        Vector3 side = Vector3.Cross(Vector3.up, FlatDir()) * (Random.value < 0.5f ? 1f : -1f);
        yield return StepTo(player.position + side * 2.2f - FlatDir() * 0.5f);
    }

    void Move(Vector3 step)
    {
        Vector3 p = ClampToArena(transform.position + step, 1f);
        Vector3 g = EnemyFinder.Ground(p, 1.2f, 3f);
        if (Mathf.Abs(g.y - p.y) < 1.2f) p.y = g.y;
        transform.position = p;
    }

    void Face(Vector3 at, float degreesPerSecond)
    {
        Vector3 to = Flat(at - transform.position);
        if (to.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), degreesPerSecond * Time.deltaTime);
    }

    // ===================================================================== sword
    IEnumerator Combo()
    {
        int most = Mathf.Clamp(Mathf.Min(maxComboHits, comboLength), 1, 7);
        int hits = Random.Range(Mathf.Min(2, most), most + 1);
        for (int i = 0; i < hits; i++)
        {
            bool last = i == hits - 1;
            // the player's own combo swings, in order (the last one is the big finisher if it gets that far)
            lightVariant = last && hits >= 4 ? 6 : i % 6;
            float windup = Mathf.Max(minSwingWindup, 0.1f) * (LimitOn ? 0.8f : 1f) * (i == 0 ? 1.3f : 1f);
            pose = Pose.LightWindup;
            for (float t = 0f; t < windup; t += Time.deltaTime) { Face(player.position, 540f); yield return null; }
            if (FlatDist() > lightRange) Move(FlatDir() * Mathf.Min(1.2f, FlatDist() - lightRange * 0.7f));   // step into the swing
            pose = Pose.LightStrike;
            float dmg = lightDamage * (last ? lastHitMultiplier : 1f) * (LimitOn ? 1.25f : 1f);
            Swing(lightRange, 130f, dmg, lightKnockback * (last ? 2f : 1f), lightVariant % 2 == 0 ? -15f : 165f);
            yield return new WaitForSeconds(0.22f);
            if (FlatDist() > lightRange + 2.5f) break;                          // the player got away
        }
        pose = Pose.None;
        yield return new WaitForSeconds(0.2f);
    }

    IEnumerator Heavy()
    {
        pose = Pose.HeavyWindup;
        for (float t = 0f; t < 0.55f; t += Time.deltaTime) { Face(player.position, 360f); yield return null; }   // a readable wind-up
        pose = Pose.HeavyStrike;
        yield return new WaitForSeconds(0.06f);
        Swing(heavyRange, 150f, heavyDamage * (LimitOn ? 1.25f : 1f), heavyKnockback, 80f);
        ShockwaveRing.Spawn(transform.position + transform.forward * 1.2f + Vector3.up * 0.05f, heavyRange, Dark, 0.35f);
        yield return new WaitForSeconds(0.45f);                             // stuck in the follow-through
        pose = Pose.None;
    }

    void Swing(float range, float arc, float damage, float push, float tilt)
    {
        Vector3 chest = transform.position + Vector3.up * 1.1f;
        SwordFx.Slash(chest + transform.forward * 0.3f, transform.rotation * Quaternion.Euler(0f, 0f, tilt), range, arc, 0.45f,
                      LimitOn ? new Color(0.7f, 0.05f, 0.1f) : Dark, 0.2f);
        Vector3 d = Flat(player.position - transform.position);
        if (d.magnitude <= range + 0.5f && Vector3.Angle(transform.forward, d) < arc * 0.5f + 10f) HitPlayer(damage, push);
    }

    bool HitPlayer(float damage, float push)
    {
        bool landed = AbyssDrakeAI.HitPlayer(player.gameObject, damage, transform.position, gameObject, out _);
        if (landed)
        {
            Gauge = Mathf.Min(gaugeMax, Gauge + gaugePerHitDealt);
            if (push > 0f && playerRb && !playerRb.isKinematic)
                playerRb.AddForce(FlatDir() * push + Vector3.up * push * 0.25f, ForceMode.VelocityChange);
        }
        return landed;
    }

    // ===================================================================== magic
    Vector3 Hand => transform.position + Vector3.up * 1.3f + transform.forward * 0.6f + transform.right * 0.25f;

    IEnumerator Cast(float seconds)
    {
        pose = Pose.MagicCharge;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            Face(player.position, 540f);
            if (Random.value < 0.3f) PlaceholderSparkle.Spawn(Hand, Vector3.one * 0.3f, Dark, Color.black, 3);
            yield return null;
        }
    }

    IEnumerator Fireball()
    {
        nextFireball = Time.time + fireballCooldown;
        yield return Cast(0.45f);
        pose = Pose.MagicRelease;
        var orb = MagicBolt.CreateOrb(Hand, Dark);
        orb.SetSize(0.45f);
        if (playerHealth) orb.SetHoming(playerHealth, Vector3.up, 90f);
        orb.Fire(player.position + Vector3.up - Hand, fireballSpeed, fireballDamage, 4f, 0.35f, 0f, 3f, gameObject);
        orb.onExplode = (h, at) => { if (h && h == playerHealth) Gauge = Mathf.Min(gaugeMax, Gauge + gaugePerHitDealt); };
        yield return new WaitForSeconds(0.3f);
        pose = Pose.None;
    }

    IEnumerator FireBolt(bool ult)
    {
        if (!ult)
        {
            // a fast dark bolt: big damage and a stun, like the player's
            yield return Cast(0.6f);
            pose = Pose.MagicRelease;
            var bolt = MagicBolt.CreateOrb(Hand, new Color(0.6f, 0.05f, 0.15f));
            bolt.SetSize(0.7f);
            if (playerHealth) bolt.SetHoming(playerHealth, Vector3.up, 60f);
            bolt.Fire(player.position + Vector3.up - Hand, fireBoltSpeed, fireBoltDamage, 6f, 0.45f, 0f, 3f, gameObject);
            bolt.onExplode = (h, at) =>
            {
                if (h && h == playerHealth && !h.IsDead) { PlayerStun.On(h.gameObject).Stun(fireBoltStun); Gauge = Mathf.Min(gaugeMax, Gauge + gaugePerHitDealt); }
            };
            yield return new WaitForSeconds(0.35f);
            pose = Pose.None;
            yield break;
        }

        // 3x: the RUSH - a red line shows the path, then it tears through it and explodes at the end
        Vector3 start = transform.position, dir = FlatDir();
        float length = Mathf.Min(25f, FlatDist() + 3f);
        foreach (var h in Physics.SphereCastAll(start + Vector3.up, 0.4f, dir, length, ~0, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && !h.collider.GetComponentInParent<Health>() && h.distance > 0f)
                length = Mathf.Min(length, h.distance - 0.5f);
        Vector3 end = ClampToArena(start + dir * Mathf.Max(1f, length), 1f);
        var line = Lightning.NewLine(null, 0.6f, 2);
        line.SetPosition(0, start + Vector3.up * 0.05f); line.SetPosition(1, end + Vector3.up * 0.05f);
        Lightning.SetColor(line, new Color(1f, 0.1f, 0.1f), 0.5f);
        pose = Pose.HeavyWindup;
        for (float t = 0f; t < 0.9f; t += Time.deltaTime) yield return null;
        Destroy(line.gameObject);
        pose = Pose.SwordRush;

        float seconds = Vector3.Distance(start, end) / rushSpeed;
        bool hitOnWay = false;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            transform.position = Vector3.Lerp(start, end, t / seconds);
            if (Random.value < 0.5f) FlashStepFx.Afterimage(transform, new Color(0.7f, 0.05f, 0.1f), 0.25f);
            if (!hitOnWay && Flat(player.position - transform.position).magnitude < 1.4f) { hitOnWay = true; HitPlayer(fireBoltDamage, 8f); }
            yield return null;
        }
        transform.position = end; lastPos = end;
        PlaceholderSparkle.Spawn(end + Vector3.up, Vector3.one * rushRadius, new Color(0.7f, 0.05f, 0.1f), Color.black, 150);
        ShockwaveRing.Spawn(end + Vector3.up * 0.05f, rushRadius, new Color(0.7f, 0.05f, 0.1f), 0.5f);
        CameraShake.Shake(0.4f, 0.5f);
        if (Flat(player.position - end).magnitude <= rushRadius && HitPlayer(fireBoltDamage * ultMultiplier * 0.5f, 0f) && !playerHealth.IsDead)
            PlayerLaunch.Launch(player.gameObject, end, 6f, fireBoltStun, arenaCentre, arenaRadius);
        yield return new WaitForSeconds(0.5f);
        pose = Pose.None;
    }

    IEnumerator Thunder(bool ult)
    {
        yield return Cast(0.6f);
        pose = Pose.HeavyWindup;                        // sword raised to the sky
        StartCoroutine(Storm(ult));                     // the storm runs on while it keeps fighting
        yield return new WaitForSeconds(0.45f);
        pose = Pose.None;
    }

    IEnumerator Storm(bool ult)
    {
        float radius = ult ? thunderUltRadius : thunderRadius;
        float duration = ult ? thunderUltDuration : thunderDuration;
        float damage = thunderDamage * (ult ? ultMultiplier : 1f);
        var crackle = ArcCrackle.Add(transform, Vector3.up * 1f, 1.2f, Dark, duration, 5);
        for (float t = 0f; t < duration && !dying; t += thunderPulse)
        {
            // strikes land where the player stands - a red circle first, so they can be dodged
            var targets = new List<Vector3>();
            if (player && Flat(player.position - transform.position).magnitude <= radius) targets.Add(player.position);
            int extra = ult ? 2 : 1;
            for (int i = 0; i < extra; i++)
            {
                Vector2 o = Random.insideUnitCircle * Mathf.Min(radius, 8f);
                targets.Add(ClampToArena((player ? player.position : transform.position) + new Vector3(o.x, 0f, o.y), 1f));
            }
            foreach (var p in targets) StartCoroutine(Strike(EnemyFinder.Ground(p + Vector3.up, 1f, 4f), damage));
            yield return new WaitForSeconds(thunderPulse);
        }
        if (crackle) Destroy(crackle);
    }

    IEnumerator Strike(Vector3 at, float damage)
    {
        var warn = FxUtil.Shape(PrimitiveType.Cylinder, "Strike Warning", null, FxUtil.Unlit(new Color(0.7f, 0.05f, 0.2f, 0.35f), true)).transform;
        warn.position = at + Vector3.up * 0.04f;
        for (float t = 0f; t < 0.45f; t += Time.deltaTime) { warn.localScale = new Vector3(3f, 0.01f, 3f) * (t / 0.45f); yield return null; }
        Destroy(warn.gameObject);
        Lightning.FromSky(at, new Color(0.55f, 0.1f, 0.9f), 12f, 0.16f);
        if (!dying && player && Flat(player.position - at).magnitude < 1.6f && Mathf.Abs(player.position.y - at.y) < 3f)
            HitPlayer(damage, 2f);
    }

    // ===================================================================== limit
    IEnumerator Limit()
    {
        limitUntil = Time.time + limitSeconds;
        limitUltUsed = false;
        Gauge = 0f;
        PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(2f, 2.5f, 2f), new Color(0.7f, 0.05f, 0.1f), Color.black, 120);
        ShockwaveRing.Spawn(transform.position + Vector3.up * 0.05f, 5f, new Color(0.7f, 0.05f, 0.1f), 0.6f);
        CameraShake.Shake(0.3f, 0.5f);
        limitAura = ArcCrackle.Add(transform, Vector3.up * 1f, 0.9f, new Color(0.8f, 0.05f, 0.1f), limitSeconds, 4);
        yield return new WaitForSeconds(0.4f);
    }

    void EndLimit()
    {
        limitUntil = -1f;
        if (limitAura) Destroy(limitAura);
        limitAura = null;
    }

    void OnDamaged(HitInfo hit)
    {
        if (dying || health.IsDead) return;
        Gauge = Mathf.Min(gaugeMax, Gauge + gaugePerHitTaken);
        PlaceholderSparkle.Spawn(hit.point, Vector3.one * 0.5f, AbyssDrakeAI.Purple, Color.black, 8);
        if (absorbing) { Interrupt(); brain = StartCoroutine(Brain()); }      // hit while eating: it lets go
    }

    // ===================================================================== absorbing Rocklings
    bool FindRockling(out Rockling food)
    {
        food = null; float best = 30f;
        foreach (var r in Rockling.All)
        {
            if (!r || !r.isActiveAndEnabled || !r.Health || r.Health.IsDead) continue;
            if (Flat(r.transform.position - arenaCentre).magnitude > arenaRadius + 1f) continue;
            float d = Flat(r.transform.position - transform.position).magnitude;
            if (d < best) { best = d; food = r; }
        }
        return food;
    }

    IEnumerator Absorb(Rockling food)
    {
        // spend the heal now: every level it has already dropped past goes with it (no saving them up),
        // and if it's interrupted the heal is lost
        while (healsUsed < healAt.Length && health.Normalized <= healAt[healsUsed]) healsUsed++;
        Vector3 away = Flat(transform.position - food.transform.position);
        if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
        Blink(food.transform.position + away.normalized * 1.3f);
        Face(food.transform.position, 9999f);
        absorbing = food;
        food.enabled = false;                           // held in place
        Vector3 size = food.transform.localScale;
        foodScale = size;
        if (hasGraph) { clips[4].SetTime(0); clips[4].SetSpeed(1); }       // the player's healing kneel
        pose = Pose.Kneel;

        const float seconds = 1.6f;
        float healed = 0f, total = health.Max * absorbHeal;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (!food || !food.Health || food.Health.IsDead) break;
            kneelW = Mathf.MoveTowards(kneelW, 1f, Time.deltaTime * 6f);
            float k = t / seconds;
            food.transform.localScale = size * Mathf.Lerp(1f, 0.2f, k);
            if (Random.value < 0.5f)
                Lightning.Strike(Hand, food.transform.position + Vector3.up * 0.5f * food.transform.localScale.y, Dark, 0.07f, 0.1f, 1, false);
            float step = total * Time.deltaTime / seconds;
            healed += step;
            health.Heal(step);
            yield return null;
        }
        if (food)
        {
            PlaceholderSparkle.Spawn(food.transform.position + Vector3.up * 0.4f, Vector3.one, Dark, Color.black, 40);
            food.gameObject.SetActive(false);           // swallowed (no loot, no gauge for the player)
        }
        absorbing = null;
        pose = Pose.None;
        PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(1f, 2f, 1f), AbyssDrakeAI.Purple, Color.black, 30);
        for (float t = 0f; t < 0.4f; t += Time.deltaTime) { kneelW = 1f - t / 0.4f; yield return null; }
        kneelW = 0f;
    }

    Vector3 foodScale = Vector3.one;

    void ReleaseFood()
    {
        if (absorbing) { absorbing.enabled = true; absorbing.transform.localScale = foodScale; }
        absorbing = null;
    }

    // ===================================================================== helpers
    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    float FlatDist() => player ? Flat(player.position - transform.position).magnitude : 99f;
    Vector3 FlatDir()
    {
        Vector3 d = player ? Flat(player.position - transform.position) : transform.forward;
        return d.sqrMagnitude > 0.001f ? d.normalized : transform.forward;
    }

    Vector3 ClampToArena(Vector3 p, float margin)
    {
        if (arenaRadius <= 0f) return p;
        Vector3 d = Flat(p - arenaCentre);
        float max = arenaRadius - margin;
        if (d.magnitude > max) d = d.normalized * max;
        return new Vector3(arenaCentre.x + d.x, p.y, arenaCentre.z + d.z);
    }

    /// <summary>Melts back into a black puddle and disappears.</summary>
    public void Dissolve()
    {
        if (dying) return;
        dying = true;
        Destroy(gameObject, 3f);                        // failsafe: it always goes, even if the melt below is cut short
        try { ReleaseFood(); } catch (System.Exception e) { Debug.LogException(e, this); }
        StopAllCoroutines();
        try { EndLimit(); } catch (System.Exception e) { Debug.LogException(e, this); }
        foreach (var c in GetComponents<Collider>()) c.enabled = false;
        StartCoroutine(Melt());
    }

    IEnumerator Melt()
    {
        PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(1f, 2f, 1f), AbyssDrakeAI.Purple, Color.black, 70);
        if (health && health.IsDead) LootCrystal.Roll(transform.position + Vector3.up, 1f, 2);
        Vector3 from = model ? model.localPosition : Vector3.zero;
        for (float t = 0f; t < 0.9f; t += Time.deltaTime)
        {
            if (model) model.localPosition = from + Vector3.down * 1.9f * (t / 0.9f) * (t / 0.9f);
            yield return null;
        }
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (playerAbilities) playerAbilities.Used -= OnPlayerAbility;
        if (playerUltimate) playerUltimate.ActiveChanged -= OnPlayerUltimate;
        if (playerDefense) playerDefense.onDodge.RemoveListener(OnPlayerDodge);
        if (hasGraph && graph.IsValid()) graph.Destroy();
        foreach (var m in baked) if (m) Destroy(m);
    }
}
