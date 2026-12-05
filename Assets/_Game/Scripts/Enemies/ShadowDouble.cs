using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Random = UnityEngine.Random;

/// <summary>
/// A shadow copy of the player made by the Abyss Drake: the player's own model, pitch black, with glowing red eyes.
/// It rises out of a black pool, then hunts the player with sword slashes, dodging back now and then when hit.
/// Uses the player's idle / run / roll animations (from Humanoid Locomotion); without them it's a still copy.
/// </summary>
[AddComponentMenu("")]
public class ShadowDouble : MonoBehaviour
{
    public static readonly Color EyeRed = new Color(1f, 0.05f, 0.03f);
    static Material shadowMat;

    // settings (set by Spawn)
    float damage, arenaRadius;
    Vector3 arenaCentre;
    public float moveSpeed = 5f;
    public float attackRange = 2.1f;
    public float windup = 0.35f;
    public float cooldown = 1.1f;
    [Range(0f, 1f)] public float dodgeChance = 0.3f;

    Health health;
    Transform player, model, rightArm;
    Animator anim;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClip rollClip;
    bool hasGraph;
    float speedSmoothed, nextAttack, armAngle, flinchUntil, rollW;
    bool busy, dying;
    Vector3 lastPos;
    readonly List<Mesh> baked = new List<Mesh>();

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
            if (shadowMat.HasProperty("_Smoothness")) shadowMat.SetFloat("_Smoothness", 0.55f);
            shadowMat.EnableKeyword("_EMISSION");
            if (shadowMat.HasProperty("_EmissionColor")) shadowMat.SetColor("_EmissionColor", new Color(0.03f, 0f, 0.05f));
            return shadowMat;
        }
    }

    public static ShadowDouble Spawn(GameObject player, Vector3 at, float hp, float damage, Vector3 arenaCentre, float arenaRadius)
    {
        Vector3 face = player.transform.position - at; face.y = 0f;
        var root = new GameObject("Shadow Double");
        root.transform.SetPositionAndRotation(at, face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : player.transform.rotation);
        var d = root.AddComponent<ShadowDouble>();
        d.player = player.transform;
        d.damage = damage; d.arenaCentre = arenaCentre; d.arenaRadius = arenaRadius;

        d.health = root.AddComponent<Health>();
        d.health.SetMaxHealth(hp);
        d.health.Damaged += d.OnDamaged;
        d.health.Died += _ => d.Dissolve();
        var cap = root.AddComponent<CapsuleCollider>();
        cap.height = 1.8f; cap.radius = 0.4f; cap.center = Vector3.up * 0.9f;

        d.BuildBody(player);
        d.AddEyes();
        d.StartCoroutine(d.Rise());
        return d;
    }

    // ===================================================================== body
    void BuildBody(GameObject player)
    {
        var loco = player.GetComponentInChildren<HumanoidLocomotion>();
        Animator src = loco && loco.animator ? loco.animator : player.GetComponentInChildren<Animator>();
        model = new GameObject("Model").transform;
        model.SetParent(transform, false);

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

            // same offset from its root as the player's model has from the player
            Transform p = player.transform;
            copy.transform.SetParent(model, false);
            copy.transform.localPosition = p.InverseTransformPoint(src.transform.position);
            copy.transform.localRotation = Quaternion.Inverse(p.rotation) * src.transform.rotation;
            copy.transform.localScale = Divide(src.transform.lossyScale, p.lossyScale);
            Destroy(holder);

            Paint(copy.transform);
            anim = copy.GetComponent<Animator>();
            if (anim && loco && loco.idle)
            {
                anim.runtimeAnimatorController = null;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rollClip = loco.roll;
                graph = PlayableGraph.Create("Shadow Double");
                graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
                var list = new[] { loco.idle, loco.run ? loco.run : (loco.walk ? loco.walk : loco.idle), loco.roll ? loco.roll : loco.idle };
                mixer = AnimationMixerPlayable.Create(graph, list.Length);
                for (int i = 0; i < list.Length; i++)
                {
                    var cp = AnimationClipPlayable.Create(graph, list[i]);
                    cp.SetApplyFootIK(true);
                    graph.Connect(cp, 0, mixer, i);
                }
                mixer.SetInputWeight(0, 1f);
                var output = AnimationPlayableOutput.Create(graph, "Shadow", anim);
                output.SetSourcePlayable(mixer);
                graph.Play();
                hasGraph = true;
            }
            if (anim) rightArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            return;
        }

        // no humanoid: a still copy of the player's meshes, as they stand right now
        Quaternion inv = Quaternion.Inverse(player.transform.rotation);
        foreach (var r in player.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            Mesh mesh; Vector3 scale;
            if (r is SkinnedMeshRenderer smr) { mesh = new Mesh(); smr.BakeMesh(mesh, true); baked.Add(mesh); scale = Vector3.one; }
            else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh) { mesh = mf.sharedMesh; scale = r.transform.lossyScale; }
            else continue;
            var part = new GameObject(r.name);
            part.transform.SetParent(model, false);
            part.transform.localPosition = inv * (r.transform.position - player.transform.position);
            part.transform.localRotation = inv * r.transform.rotation;
            part.transform.localScale = scale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>();
        }
        Paint(model);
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
        var l = FxUtil.PointLight(parent, EyeRed, 1.6f, 2.5f);
        l.transform.position = headPos + Vector3.up * 0.08f * s + fwd * 0.2f * s;
        l.name = "Eye Glow";
    }

    // ===================================================================== behaviour
    IEnumerator Rise()
    {
        busy = true;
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
        busy = false;
        nextAttack = Time.time + 0.6f;
        lastPos = transform.position;
        for (float t = 0f; t < 0.6f; t += Time.deltaTime) { pool.localScale = new Vector3(1.8f, 0.01f, 1.8f) * (1f - t / 0.6f); yield return null; }
        Destroy(pool.gameObject);
    }

    private void Update()
    {
        if (dying || !player) return;
        float dt = Time.deltaTime;
        Vector3 to = player.position - transform.position; to.y = 0f;
        float dist = to.magnitude;

        if (!busy && Time.time >= flinchUntil)
        {
            if (to.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 540f * dt);
            var ph = player.GetComponent<Health>();
            bool playerDown = ph && ph.IsDead;
            if (!playerDown && dist > attackRange * 0.8f)
                Move(to.normalized * Mathf.Min(moveSpeed * dt, dist - attackRange * 0.75f));
            if (!playerDown && dist <= attackRange && Time.time >= nextAttack) StartCoroutine(Attack());
        }

        // animation blend from how fast it actually moved
        float speed = dt > 0f ? new Vector2(transform.position.x - lastPos.x, transform.position.z - lastPos.z).magnitude / dt : 0f;
        lastPos = transform.position;
        speedSmoothed = Mathf.Lerp(speedSmoothed, speed, 1f - Mathf.Exp(-10f * dt));
        if (hasGraph)
        {
            float run = Mathf.Clamp01(speedSmoothed / moveSpeed) * (1f - rollW);
            mixer.SetInputWeight(0, (1f - run) * (1f - rollW));
            mixer.SetInputWeight(1, run);
            mixer.SetInputWeight(2, rollW);
        }
    }

    void Move(Vector3 step)
    {
        Vector3 p = transform.position + step;
        Vector3 d = p - arenaCentre; d.y = 0f;
        float max = arenaRadius - 1f;
        if (arenaRadius > 0f && d.magnitude > max) p = new Vector3(arenaCentre.x, p.y, arenaCentre.z) + d.normalized * max;
        Vector3 g = EnemyFinder.Ground(p, 1.2f, 3f);
        if (Mathf.Abs(g.y - p.y) < 1.2f) p.y = g.y;
        transform.position = p;
    }

    IEnumerator Attack()
    {
        busy = true;
        // wind up: sword arm raised, eyes flare
        for (float t = 0f; t < windup; t += Time.deltaTime)
        {
            armAngle = Mathf.Lerp(0f, -120f, t / windup);
            Vector3 to = player.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 360f * Time.deltaTime);
            yield return null;
        }
        // slash
        Vector3 chest = transform.position + Vector3.up * 1.1f;
        SwordFx.Slash(chest + transform.forward * 0.3f, transform.rotation * Quaternion.Euler(0f, 0f, -15f), 2f, 150f, 0.45f,
                      new Color(0.25f, 0f, 0.35f), 0.22f);
        Vector3 d = player.position - transform.position; d.y = 0f;
        if (d.magnitude <= attackRange + 0.5f && Vector3.Angle(transform.forward, d) < 80f &&
            AbyssDrakeAI.HitPlayer(player.gameObject, damage, transform.position, gameObject, out _) &&
            player.TryGetComponent(out Rigidbody rb) && !rb.isKinematic)
            rb.AddForce(d.normalized * 4f + Vector3.up * 1.5f, ForceMode.VelocityChange);
        for (float t = 0f; t < 0.15f; t += Time.deltaTime) { armAngle = Mathf.Lerp(-120f, 40f, t / 0.15f); yield return null; }
        for (float t = 0f; t < 0.35f; t += Time.deltaTime) { armAngle = Mathf.Lerp(40f, 0f, t / 0.35f); yield return null; }
        armAngle = 0f;
        nextAttack = Time.time + cooldown * Random.Range(0.8f, 1.3f);
        busy = false;
    }

    private void LateUpdate()
    {
        // the sword arm swing, on top of the animation
        if (rightArm && Mathf.Abs(armAngle) > 0.1f)
            rightArm.rotation = Quaternion.AngleAxis(armAngle, transform.right) * rightArm.rotation;
    }

    void OnDamaged(HitInfo hit)
    {
        if (dying || health.IsDead) return;
        PlaceholderSparkle.Spawn(hit.point, Vector3.one * 0.5f, AbyssDrakeAI.Purple, Color.black, 8);
        if (busy) return;
        flinchUntil = Time.time + 0.2f;
        if (Random.value < dodgeChance) StartCoroutine(DodgeBack());
    }

    IEnumerator DodgeBack()
    {
        busy = true;
        Vector3 back = -transform.forward; back.y = 0f; back.Normalize();
        float seconds = rollClip ? Mathf.Min(0.6f, rollClip.length) : 0.45f;
        if (hasGraph) { var cp = (AnimationClipPlayable)mixer.GetInput(2); cp.SetTime(0); }
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            float k = t / seconds;
            rollW = Mathf.Min(Mathf.Clamp01(k / 0.1f), Mathf.Clamp01((1f - k) / 0.2f));
            Move(back * (3.2f / seconds) * Time.deltaTime);
            yield return null;
        }
        rollW = 0f;
        busy = false;
    }

    /// <summary>Melts back into a black puddle and disappears.</summary>
    public void Dissolve()
    {
        if (dying) return;
        dying = true;
        StopAllCoroutines();
        foreach (var c in GetComponents<Collider>()) c.enabled = false;
        StartCoroutine(Melt());
    }

    IEnumerator Melt()
    {
        PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(1f, 2f, 1f), AbyssDrakeAI.Purple, Color.black, 70);
        if (health && health.IsDead) LootCrystal.Roll(transform.position + Vector3.up, 1f, 2);
        Vector3 from = model.localPosition;
        for (float t = 0f; t < 0.9f; t += Time.deltaTime)
        {
            model.localPosition = from + Vector3.down * 1.9f * (t / 0.9f) * (t / 0.9f);
            yield return null;
        }
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (hasGraph && graph.IsValid()) graph.Destroy();
        foreach (var m in baked) if (m) Destroy(m);
    }
}

/// <summary>
/// Binds the player in white rings of light for a few seconds (can't move or attack). When it ends the rings turn
/// black and seep into the floor; the black pool slides off and the callback gets where it stopped.
/// </summary>
[AddComponentMenu("")]
public class PlayerBind : MonoBehaviour
{
    static readonly List<PlayerBind> active = new List<PlayerBind>();
    float until = -1f;
    bool cancelled;

    public static bool IsBound(GameObject p) => p && p.TryGetComponent(out PlayerBind b) && Time.time < b.until;

    public static void Bind(GameObject player, float seconds, Vector3 arenaCentre, float arenaRadius, Action<Vector3> onSeeped)
    {
        var go = new GameObject("Binding");
        var b = go.AddComponent<PlayerBind>();
        active.Add(b);
        b.StartCoroutine(b.Run(player, seconds, arenaCentre, arenaRadius, onSeeped));
    }

    /// <summary>Ends every binding now (no shadow comes out).</summary>
    public static void CancelAll()
    {
        foreach (var b in active.ToArray()) if (b) b.Cancel();
        active.Clear();
    }

    Transform target;
    PlayerStun stun;
    bool stars, label;

    void Cancel()
    {
        cancelled = true;
        Restore();
        Destroy(gameObject);
    }

    void Restore()
    {
        if (stun) { stun.Clear(); stun.showStars = stars; stun.showLabel = label; stun = null; }
    }

    private void OnDestroy() { active.Remove(this); if (stun) { stun.showStars = stars; stun.showLabel = label; } }

    static LineRenderer Ring(Transform parent)
    {
        var go = new GameObject("Ring");
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false; lr.loop = true; lr.positionCount = 40;
        lr.widthMultiplier = 0.07f;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (int i = 0; i < 40; i++)
        {
            float a = i / 40f * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
        }
        return lr;
    }

    IEnumerator Run(GameObject player, float seconds, Vector3 arenaCentre, float arenaRadius, Action<Vector3> onSeeped)
    {
        target = player.transform;
        var hp = player.GetComponent<Health>();
        stun = PlayerStun.On(player);
        stars = stun.showStars; label = stun.showLabel;
        stun.showStars = false; stun.showLabel = false;
        stun.Stun(seconds);
        until = Time.time + seconds;

        float[] heights = { 0.35f, 0.95f, 1.5f };
        var rings = new LineRenderer[3];
        for (int i = 0; i < 3; i++) rings[i] = Ring(transform);
        var light = FxUtil.PointLight(transform, Color.white, 4f, 3f);
        light.transform.localPosition = Vector3.up * 1f;
        PlaceholderSparkle.Spawn(target.position + Vector3.up, new Vector3(1.4f, 2f, 1.4f), Color.white, new Color(0.8f, 0.9f, 1f), 60);

        // bound: white rings spin around the player, pulling tight
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (cancelled || !target || (hp && hp.IsDead)) { Cancel(); yield break; }
            transform.position = target.position;
            float tight = Mathf.Lerp(0.95f, 0.5f, Mathf.Clamp01(t / 0.35f));
            for (int i = 0; i < 3; i++)
            {
                var r = rings[i].transform;
                r.localPosition = Vector3.up * heights[i];
                r.localScale = Vector3.one * tight * (1f + 0.04f * Mathf.Sin(Time.time * 8f + i));
                r.localRotation = Quaternion.Euler(8f * Mathf.Sin(Time.time * 2f + i), Time.time * (i % 2 == 0 ? 160f : -160f), 0f);
                rings[i].startColor = rings[i].endColor = Color.white;
            }
            if (!stun.IsStunned) stun.Stun(seconds - t);
            yield return null;
        }
        Restore();          // free to move again

        // the rings turn black...
        Vector3 at = target.position;
        for (float t = 0f; t < 0.7f; t += Time.deltaTime)
        {
            float k = t / 0.7f;
            Color c = Color.Lerp(Color.white, new Color(0.02f, 0f, 0.04f), k);
            foreach (var r in rings) r.startColor = r.endColor = c;
            light.color = Color.Lerp(Color.white, AbyssDrakeAI.Purple, k);
            light.intensity = Mathf.Lerp(3f, 1f, k);
            yield return null;
        }
        // ...and seep down into the floor, leaving a black pool
        var pool = FxUtil.Shape(PrimitiveType.Cylinder, "Shadow Pool", transform, FxUtil.Unlit(new Color(0f, 0f, 0f, 0.85f), true)).transform;
        pool.position = at + Vector3.up * 0.03f;
        for (float t = 0f; t < 0.8f; t += Time.deltaTime)
        {
            float k = t / 0.8f;
            for (int i = 0; i < 3; i++)
            {
                var r = rings[i].transform;
                r.position = at + Vector3.up * Mathf.Lerp(heights[i], -0.1f, k * k);
                r.localScale = Vector3.one * Mathf.Lerp(0.5f, 0.9f, k);
            }
            pool.localScale = new Vector3(1.6f, 0.01f, 1.6f) * k;
            yield return null;
        }
        foreach (var r in rings) r.gameObject.SetActive(false);
        PlaceholderSparkle.Spawn(at + Vector3.up * 0.2f, new Vector3(1.4f, 0.3f, 1.4f), AbyssDrakeAI.Purple, Color.black, 30);

        // the pool slides off a few metres (towards the middle of the room)
        Vector3 dir = arenaCentre - at; dir.y = 0f;
        if (dir.magnitude < 1.5f) { dir = target ? -target.forward : Vector3.forward; dir.y = 0f; }
        dir.Normalize();
        Vector3 end = at + dir * 3.5f;
        if (arenaRadius > 0f)
        {
            Vector3 d = end - arenaCentre; d.y = 0f;
            if (d.magnitude > arenaRadius - 2f) end = new Vector3(arenaCentre.x, end.y, arenaCentre.z) + d.normalized * (arenaRadius - 2f);
        }
        end = EnemyFinder.Ground(end, 2f, 4f);
        for (float t = 0f; t < 0.7f; t += Time.deltaTime)
        {
            if (cancelled) yield break;
            pool.position = Vector3.Lerp(at, end, Mathf.SmoothStep(0f, 1f, t / 0.7f)) + Vector3.up * 0.03f;
            light.transform.position = pool.position + Vector3.up * 0.5f;
            yield return null;
        }
        if (cancelled) yield break;
        onSeeped?.Invoke(end);
        for (float t = 0f; t < 0.5f; t += Time.deltaTime) { pool.localScale = new Vector3(1.6f, 0.01f, 1.6f) * (1f - t / 0.5f); light.intensity = 1f - t / 0.5f; yield return null; }
        Destroy(gameObject);
    }

    private void OnGUI()
    {
        if (!target || Time.time >= until || cancelled) return;
        var cam = Camera.main;
        if (!cam) return;
        Vector3 sp = cam.WorldToScreenPoint(target.position + Vector3.up * 2.6f);
        if (sp.z < 0f) return;
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 18 };
        var r = new Rect(sp.x - 80f, Screen.height - sp.y - 15f, 160f, 30f);
        string text = $"BOUND {until - Time.time:0.0}";
        style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
        style.normal.textColor = Color.white;
        GUI.Label(r, text, style);
    }
}

/// <summary>The white orb: drifts after the player; touching them binds them. Walls, a shield or a dodge stop it.</summary>
[AddComponentMenu("")]
public class BindingOrb : MonoBehaviour
{
    Transform target;
    Vector3 velocity;
    float speed, homing, life = 3f;
    Health owner;
    Action<bool> done;
    bool finished;

    public static void Fire(Vector3 from, Transform target, float speed, float homingDegrees, Health owner, Action<bool> done)
    {
        var go = new GameObject("White Orb");
        go.transform.position = from;
        var o = go.AddComponent<BindingOrb>();
        o.target = target; o.speed = speed; o.homing = homingDegrees; o.owner = owner; o.done = done;
        Vector3 aim = target ? target.position + Vector3.up * 1f - from : Vector3.forward;
        o.velocity = aim.normalized * speed;

        FxUtil.Shape(PrimitiveType.Sphere, "Core", go.transform, FxUtil.Glowing(Color.white, 3f)).transform.localScale = Vector3.one * 0.55f;
        FxUtil.Shape(PrimitiveType.Sphere, "Halo", go.transform, FxUtil.Unlit(new Color(0.85f, 0.92f, 1f, 0.3f), true)).transform.localScale = Vector3.one * 0.95f;
        FxUtil.PointLight(go.transform, Color.white, 6f, 4f);
        var trail = go.AddComponent<TrailRenderer>();
        trail.time = 0.4f; trail.widthMultiplier = 0.45f;
        trail.material = new Material(Shader.Find("Sprites/Default"));
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.7f, 0.8f, 1f), 1f) },
                  new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = g;
        trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
    }

    private void Update()
    {
        if (finished) return;
        float dt = Time.deltaTime;
        life -= dt;
        if (life <= 0f || !owner || owner.IsDead) { Finish(false, true); return; }

        if (target)
        {
            Vector3 want = target.position + Vector3.up * 1f - transform.position;
            velocity = Vector3.RotateTowards(velocity, want.normalized * speed, homing * Mathf.Deg2Rad * dt, 0f);

            // reached the player?
            if (want.magnitude < 1.05f)
            {
                var h = target.GetComponent<Health>();
                if (!h || h.IsDead) { Finish(false, true); return; }
                if (h.IsInvulnerable) { homing = 0f; target = null; return; }           // dodged through it: it flies on
                var hit = new HitInfo { damage = 0.01f, point = transform.position, source = owner.gameObject };
                if (h.Blocker != null && h.Blocker(hit)) { Finish(false, true); return; }  // the shield stopped it
                Finish(true, false);
                return;
            }
        }

        Vector3 step = velocity * dt;
        if (Physics.SphereCast(transform.position, 0.25f, step.normalized, out RaycastHit wall, step.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            bool mine = owner && wall.collider.transform.IsChildOf(owner.transform);
            bool isPlayer = target && wall.collider.transform.IsChildOf(target);
            if (!mine && !isPlayer) { transform.position = wall.point; Finish(false, true); return; }
        }
        transform.position += step;
    }

    void Finish(bool hit, bool shatter)
    {
        finished = true;
        if (shatter) PlaceholderSparkle.Spawn(transform.position, Vector3.one * 0.8f, Color.white, new Color(0.7f, 0.8f, 1f), 40);
        done?.Invoke(hit);
        Destroy(gameObject);
    }
}
