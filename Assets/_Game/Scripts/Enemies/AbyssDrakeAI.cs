using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// The Abyss Drake's fight, in three phases (by its health):
///   PHASE 1 (100% - 50%): only SUPER SLOW shadow orbs.
///       At 85% it shoots a WHITE ORB: if it touches the player they're bound for 5 s, then the binding turns black,
///       seeps into the floor and rises again as a SHADOW DOUBLE of the player (all black, red eyes) that fights them.
///       A miss (dodged, blocked, hit a wall) = it tries again later (up to 3 tries).
///   PHASE 2 (50% - 25%): slow shadow orbs and slow meteor showers. On entering it summons 2 Cinder Wardens.
///   PHASE 3 (25% - 0%, final): fast orbs (3 at a time), fast meteor rain, and teleporting around the room.
/// Shadow orb: lands, pulses, swells into a dome - caught inside = 5 hearts and flung away (never over a wall), stunned.
/// Meteors: red warning circles, then a burning rock. A raised shield blocks orb damage but still shoves the player.
/// If the player dies everything resets (summons vanish, the drake starts again from phase 1).
/// Added automatically to the Abyss Drake by Boss Arena Lock. Every number is below, per phase.
/// </summary>
[AddComponentMenu("Enemies/Abyss Drake AI")]
public class AbyssDrakeAI : MonoBehaviour
{
    [Serializable]
    public class Phase
    {
        [Tooltip("Seconds between attacks.")]
        public Vector2 rest = new Vector2(1.2f, 2.2f);

        [Header("Shadow orbs")]
        [Min(1)] public int orbsPerVolley = 1;
        [Tooltip("Seconds the orb takes to fly to its spot (bigger = slower).")]
        [Min(0.2f)] public float orbFlight = 1.1f;
        [Tooltip("Seconds a landed orb pulses before it swells (time to get away).")]
        [Min(0f)] public float orbFuse = 0.55f;
        [Tooltip("Seconds the dome takes to swell to full size.")]
        [Min(0.1f)] public float orbGrow = 0.6f;

        [Header("Meteor shower")]
        public bool meteors = true;
        [Min(1)] public int meteorCount = 16;
        [Tooltip("Seconds the warning circle shows before the meteor hits.")]
        [Min(0.3f)] public float meteorWarning = 1.3f;
        [Tooltip("Seconds the meteor takes to fall (part of the warning).")]
        [Min(0.1f)] public float meteorFall = 0.55f;
        [Tooltip("Seconds between meteors.")]
        [Min(0.02f)] public float meteorInterval = 0.14f;
        [Range(0f, 1f)] public float meteorChance = 0.3f;

        [Header("Teleport")]
        public bool teleport = true;
        [Range(0f, 1f)] public float teleportChance = 0.2f;
    }

    [Header("Phases (by health left)")]
    [Range(0f, 1f)] public float phase2Below = 0.5f;
    [Range(0f, 1f)] public float phase3Below = 0.25f;
    public Phase phase1 = new Phase
    {
        rest = new Vector2(3f, 4f), orbsPerVolley = 1, orbFlight = 3f, orbFuse = 1.4f, orbGrow = 1.5f,
        meteors = false, teleport = false,
    };
    public Phase phase2 = new Phase
    {
        rest = new Vector2(2f, 3f), orbsPerVolley = 1, orbFlight = 1.9f, orbFuse = 0.9f, orbGrow = 1f,
        meteors = true, meteorCount = 8, meteorWarning = 2.2f, meteorFall = 1.1f, meteorInterval = 0.35f, meteorChance = 0.4f,
        teleport = false,
    };
    public Phase phase3 = new Phase
    {
        rest = new Vector2(0.8f, 1.45f), orbsPerVolley = 3, orbFlight = 1.1f, orbFuse = 0.55f, orbGrow = 0.6f,
        meteors = true, meteorCount = 16, meteorWarning = 1.3f, meteorFall = 0.55f, meteorInterval = 0.14f, meteorChance = 0.3f,
        teleport = true, teleportChance = 0.2f,
    };
    [Tooltip("Seconds after the arena locks before the first attack.")]
    [Min(0f)] public float introSeconds = 2f;
    [Min(0f)] public float turnSpeed = 120f;

    [Header("Shadow orbs (all phases)")]
    [Tooltip("Damage in hearts.")]
    [Min(0f)] public float orbHearts = 5f;
    [Min(0.5f)] public float orbRadius = 4.5f;
    [Tooltip("How far a hit flings the player (shortened by walls and the arena edge).")]
    [Min(0f)] public float flingDistance = 10f;
    [Min(0f)] public float stunSeconds = 2.5f;

    [Header("Meteors (all phases)")]
    [Min(0f)] public float meteorHearts = 1f;
    [Min(0.5f)] public float meteorRadius = 2.2f;
    [Tooltip("How far around the player meteors scatter.")]
    [Min(0f)] public float meteorSpread = 6f;
    [Tooltip("Chance each meteor leaves a crystal where it lands (red = health, blue = magic; more red when you're hurt).")]
    [Range(0f, 1f)] public float meteorDropChance = 0.35f;

    [Header("Teleport")]
    [Min(0.05f)] public float vanishSeconds = 0.4f;
    [Tooltip("Never reappears closer than this to the player.")]
    [Min(0f)] public float minDistanceFromPlayer = 8f;

    [Header("White orb -> shadow double")]
    [Tooltip("Shoots the white orb when its health drops to this.")]
    [Range(0f, 1f)] public float whiteOrbAt = 0.85f;
    [Min(1)] public int whiteOrbTries = 3;
    [Min(1f)] public float whiteOrbSpeed = 26f;
    [Tooltip("How hard it curves after the player (degrees per second).")]
    [Min(0f)] public float whiteOrbHoming = 240f;
    [Tooltip("Seconds of warning (light gathering at its mouth) before it fires.")]
    [Min(0f)] public float whiteOrbWarning = 0.3f;
    [Min(0f)] public float bindSeconds = 5f;
    [Tooltip("The shadow's health. 0 = the same as the player's max health.")]
    [Min(0f)] public float shadowHealth = 0f;
    [Tooltip("Rocklings raised in the arena when the shadow appears (it absorbs them to heal).")]
    [Range(0, 12)] public int rocklingsWithShadow = 6;
    [Tooltip("While the shadow lives, more Rocklings rise whenever fewer than this are left.")]
    [Range(0, 12)] public int rocklingsKeepAlive = 4;
    [Tooltip("How many rise in each new wave.")]
    [Range(0, 12)] public int rocklingsWhenHungry = 4;
    [Tooltip("Seconds between waves (a hungry shadow with none left to absorb gets one right away).")]
    [Min(1f)] public float rocklingRefillSeconds = 10f;

    [Header("Phase 2 summons")]
    [Tooltip("Cinder Wardens summoned when phase 2 starts (copies of the one in the scene).")]
    [Range(0, 4)] public int wardens = 2;
    [Min(1f)] public float wardenHealth = 250f;
    [Range(0.4f, 1.2f)] public float wardenScale = 0.8f;

    public static readonly Color Purple = new Color(0.55f, 0.15f, 0.95f);
    public static readonly Color MeteorRed = new Color(1f, 0.2f, 0.08f);

    public int CurrentPhase { get; private set; }

    Health health;
    BossArenaLock arenaLock;
    Transform player;
    Health playerHealth;
    Transform head;
    Vector3 centre, home;
    float arenaRadius = 15f, baseHeight;
    Vector3 baseScale;
    Quaternion tilt;          // the model's own import rotation (kept under the yaw)
    float yaw, pitch;
    bool vanished, turning = true;
    Coroutine brain;
    string last;

    // white orb / shadow double / summons
    bool whiteDone, whiteFlying, whiteSkipOnce;
    int whiteTries;
    ShadowDouble shadow;
    readonly List<CinderWarden> summoned = new List<CinderWarden>();
    bool wardensSummoned;

    Phase P => CurrentPhase >= 3 ? phase3 : CurrentPhase == 2 ? phase2 : phase1;

    int PhaseFromHealth()
    {
        float h = health ? health.Normalized : 1f;
        return h <= phase3Below ? 3 : h <= phase2Below ? 2 : 1;
    }

    private void Start()
    {
        health = GetComponent<Health>();
        if (health) health.Died += _ => { Stop(dead: true); ClearSummons(kill: true); };
        if (health && !GetComponent<AbyssDrakeShield>()) gameObject.AddComponent<AbyssDrakeShield>();   // the spinning ward
        arenaLock = FindAnyObjectByType<BossArenaLock>();
        home = transform.position;
        baseHeight = transform.position.y;
        baseScale = transform.localScale;
        yaw = transform.eulerAngles.y;
        tilt = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * transform.rotation;
        head = FindDeep(transform, "Head");

        Transform floor = arenaLock && arenaLock.arenaFloor ? arenaLock.arenaFloor : null;
        if (!floor) { var g = GameObject.Find("Room_05_BossArena_Floor"); if (g) floor = g.transform; }
        Renderer fr = floor ? floor.GetComponentInChildren<Renderer>() : null;
        if (floor && (floor.GetComponent<Collider>() || fr))
        {
            Bounds b = floor.TryGetComponent(out Collider c) ? c.bounds : fr.bounds;
            centre = b.center; centre.y = b.max.y;
            arenaRadius = Mathf.Max(4f, Mathf.Min(b.extents.x, b.extents.z));
        }
        else centre = home;
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>())
            if (t.name == name || t.name.EndsWith(":" + name) || t.name.EndsWith("_" + name)) return t;
        return null;
    }

    bool FightOn =>
        health && !health.IsDead && player && playerHealth && !playerHealth.IsDead &&
        (arenaLock ? arenaLock.Locked : InArena(player.position, 0f));

    private void Update()
    {
        if (!player) { var p = HudUtil.FindPlayer(); if (p) { player = p.transform; playerHealth = p.GetComponent<Health>(); } return; }
        if (health && health.IsDead) return;
        if (FightOn) RescueFallenPlayer();

        if (FightOn && brain == null) brain = StartCoroutine(Brain());
        else if (!FightOn && brain != null)
        {
            Stop(dead: false);
            ClearSummons(kill: false);
            ResetFight();
            StartCoroutine(Teleport(home));
        }

        if (turning && !vanished && player)
        {
            Vector3 to = player.position - transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                yaw = Mathf.MoveTowardsAngle(yaw, Quaternion.LookRotation(to).eulerAngles.y, turnSpeed * Time.deltaTime);
        }
        transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f) * tilt;
    }

    void Stop(bool dead)
    {
        if (brain != null) StopCoroutine(brain);
        brain = null;
        StopAllCoroutines();
        pitch = 0f;
        turning = true;
        Show(true, colliders: !dead);      // (a dead drake keeps its colliders off while it sinks)
        if (dead) enabled = false;
    }

    void ResetFight()
    {
        CurrentPhase = 0;
        whiteDone = whiteFlying = whiteSkipOnce = false;
        whiteTries = 0;
        wardensSummoned = false;
        last = null;
    }

    /// <summary>Removes the shadow double and summoned wardens (kill = defeated, so they still drop loot).</summary>
    void ClearSummons(bool kill)
    {
        PlayerBind.CancelAll();
        if (shadow) { if (kill) shadow.Dissolve(); else Destroy(shadow.gameObject); }
        shadow = null;
        foreach (var w in summoned)
        {
            if (!w) continue;
            if (kill && w.Health && !w.Health.IsDead) w.Health.TakeHit(new HitInfo { damage = w.Health.Max * 10f, noFlinch = true });
            else if (!kill) Destroy(w.gameObject);
        }
        summoned.Clear();
        foreach (var r in rocklings)
        {
            if (!r) continue;
            if (kill && r.Health && !r.Health.IsDead) r.Health.TakeHit(new HitInfo { damage = r.Health.Max * 10f, noFlinch = true });
            else if (!kill) Destroy(r.gameObject);
        }
        rocklings.Clear();
    }

    // ===================================================================== brain
    IEnumerator Brain()
    {
        yield return Roar(1f);
        yield return new WaitForSeconds(introSeconds);

        int sinceTeleport = 0;
        while (true)
        {
            int phase = PhaseFromHealth();
            if (phase != CurrentPhase)
            {
                bool first = CurrentPhase == 0;
                CurrentPhase = phase;
                if (!first || phase > 1) yield return EnterPhase(phase);
            }

            // the white orb (phases 1-2): once it's at 85%, until it lands or runs out of tries
            if (WantsWhiteOrb())
            {
                yield return WhiteOrb();
            }
            else
            {
                string pick = PickAttack(ref sinceTeleport);
                last = pick;
                if (pick == "orbs") yield return Orbs();
                else if (pick == "meteors") yield return Meteors();
                else yield return Teleport(PickTeleportSpot());
                whiteSkipOnce = false;
            }

            yield return new WaitForSeconds(Random.Range(P.rest.x, P.rest.y));
        }
    }

    bool WantsWhiteOrb() =>
        !whiteDone && !whiteFlying && !whiteSkipOnce && CurrentPhase < 3 && whiteTries < whiteOrbTries &&
        health.Normalized <= whiteOrbAt && !shadow;

    string PickAttack(ref int sinceTeleport)
    {
        var p = P;
        float distance = Flat(player.position - transform.position).magnitude;
        string pick;
        if (p.teleport && ((distance < 6f && last != "teleport") || sinceTeleport >= 3)) pick = "teleport";
        else
        {
            float r = Random.value;
            float meteor = p.meteors ? p.meteorChance : 0f;
            float tele = p.teleport ? p.teleportChance : 0f;
            pick = r < meteor ? "meteors" : r < meteor + tele ? "teleport" : "orbs";
            if (pick == last && pick != "orbs") pick = "orbs";
        }
        sinceTeleport = pick == "teleport" ? 0 : sinceTeleport + 1;
        return pick;
    }

    IEnumerator Roar(float strength)
    {
        yield return Rear(-14f, 0.5f);
        PlaceholderSparkle.Spawn(MouthPoint(), Vector3.one * 2f * strength, Purple, MeteorRed, (int)(60 * strength));
        CameraShake.Shake(0.25f * strength, 0.6f);
        yield return Rear(0f, 0.4f);
    }

    IEnumerator EnterPhase(int phase)
    {
        turning = true;
        yield return Rear(-20f, 0.6f);
        Bounds b = BodyBounds();
        PlaceholderSparkle.Spawn(b.center, b.size, Purple, MeteorRed, 200);
        ShockwaveRing.Spawn(transform.position + Vector3.up * 0.05f, 9f, phase == 3 ? MeteorRed : Purple, 0.8f);
        CameraShake.Shake(0.45f, 1.2f);
        yield return new WaitForSeconds(0.5f);

        if (phase >= 2 && !wardensSummoned) { wardensSummoned = true; yield return SummonWardens(); }
        yield return Rear(0f, 0.5f);
        if (phase == 3 && P.teleport) yield return Teleport(PickTeleportSpot());
    }

    IEnumerator Rear(float toPitch, float seconds)
    {
        float from = pitch;
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            pitch = Mathf.Lerp(from, toPitch, Mathf.SmoothStep(0f, 1f, t / seconds));
            yield return null;
        }
        pitch = toPitch;
    }

    Vector3 MouthPoint()
    {
        if (head) return head.position + Flat(transform.forward).normalized * 0.8f;
        float top = FxUtil.TopOf(transform);
        return transform.position + Vector3.up * top * 0.75f + Flat(transform.forward).normalized * 1.5f;
    }

    // ===================================================================== shadow orbs
    IEnumerator Orbs()
    {
        var p = P;
        int count = p.orbsPerVolley;
        for (int i = 0; i < count; i++)
        {
            yield return Rear(-18f, 0.35f);
            yield return Rear(8f, 0.12f);

            // aim where the player is heading (a bit), the extra orbs to the sides
            Vector3 target = player.position;
            if (player.TryGetComponent(out Rigidbody prb) && !prb.isKinematic) target += Flat(prb.linearVelocity) * Mathf.Min(p.orbFlight, 1.2f) * 0.6f;
            if (i > 0)
            {
                Vector3 side = Vector3.Cross(Vector3.up, Flat(player.position - transform.position).normalized);
                target += side * (i % 2 == 1 ? 1f : -1f) * orbRadius * 1.3f;
            }
            target = EnemyFinder.Ground(ClampToArena(target, 1.5f), 3f, 10f);
            AbyssOrb.Throw(MouthPoint(), target, p.orbFlight, orbRadius, p.orbFuse, p.orbGrow, HeartHp() * orbHearts,
                           flingDistance, stunSeconds, health, centre, arenaRadius);
            yield return Rear(0f, 0.25f);
            if (i < count - 1) yield return new WaitForSeconds(0.25f);
        }
    }

    // ===================================================================== meteors
    IEnumerator Meteors()
    {
        var ph = P;
        turning = false;
        yield return Rear(-22f, 0.6f);
        PlaceholderSparkle.Spawn(MouthPoint() + Vector3.up, Vector3.one * 2.5f, MeteorRed, Purple, 80);
        CameraShake.Shake(0.3f, 0.8f);

        float hp = HeartHp() * meteorHearts;
        for (int i = 0; i < ph.meteorCount; i++)
        {
            Vector3 p;
            if (i % 4 == 0) p = player.position;                                  // every 4th straight at the player
            else
            {
                Vector2 o = Random.insideUnitCircle * meteorSpread;
                p = (i % 3 == 0 ? centre : player.position) + new Vector3(o.x, 0f, o.y);
            }
            p = EnemyFinder.Ground(ClampToArena(p, 1f), 3f, 10f);
            AbyssMeteor.Drop(p, meteorRadius, ph.meteorWarning, ph.meteorFall, hp, health, meteorDropChance);
            yield return new WaitForSeconds(ph.meteorInterval);
        }
        yield return Rear(0f, 0.5f);
        turning = true;
        yield return new WaitForSeconds(ph.meteorWarning);
    }

    // ===================================================================== white orb -> shadow double
    IEnumerator WhiteOrb()
    {
        whiteTries++;
        whiteFlying = true;
        turning = true;
        // gathers light: a bright white glow at its mouth
        yield return Rear(-10f, 0.15f);
        var glow = FxUtil.PointLight(transform, Color.white, 6f, 0f);
        for (float t = 0f; t < whiteOrbWarning; t += Time.deltaTime)
        {
            glow.transform.position = MouthPoint();
            glow.intensity = 6f * t / Mathf.Max(0.01f, whiteOrbWarning);
            if (Random.value < 0.3f) PlaceholderSparkle.Spawn(MouthPoint(), Vector3.one * 0.8f, Color.white, new Color(0.8f, 0.85f, 1f), 4);
            yield return null;
        }
        Destroy(glow.gameObject);
        yield return Rear(6f, 0.06f);
        BindingOrb.Fire(MouthPoint(), player, whiteOrbSpeed, whiteOrbHoming, health, OnWhiteOrb);
        yield return Rear(0f, 0.3f);
        while (whiteFlying) yield return null;           // wait to see if it lands
    }

    void OnWhiteOrb(bool hit)
    {
        whiteFlying = false;
        if (brain == null || !player) return;            // the fight was reset while it flew
        if (!hit) { whiteSkipOnce = true; return; }     // missed: a normal attack first, then it tries again
        whiteDone = true;
        PlayerBind.Bind(player.gameObject, bindSeconds, centre, arenaRadius, SpawnShadow);
    }

    void SpawnShadow(Vector3 at)
    {
        if (!health || health.IsDead || !player) return;
        shadow = ShadowDouble.Spawn(player.gameObject, at, shadowHealth, centre, arenaRadius);
        StartCoroutine(FeedShadow());
    }

    // ===================================================================== rocklings for the shadow to absorb
    readonly List<Rockling> rocklings = new List<Rockling>();

    /// <summary>Raises Rocklings around the arena while the shadow lives, so it has something to drain.</summary>
    IEnumerator FeedShadow()
    {
        yield return new WaitForSeconds(1.5f);
        for (int i = 0; i < rocklingsWithShadow; i++) SpawnRockling();
        float next = Time.time + rocklingRefillSeconds, nextStarving = 0f;
        while (shadow && shadow.Health && !shadow.Health.IsDead)
        {
            rocklings.RemoveAll(r => !r || !r.gameObject.activeInHierarchy || (r.Health && r.Health.IsDead));
            bool starving = shadow.Hungry && rocklings.Count == 0 && Time.time >= nextStarving;
            if (starving || (rocklings.Count < rocklingsKeepAlive && Time.time >= next))
            {
                next = Time.time + rocklingRefillSeconds;
                nextStarving = Time.time + 3f;
                for (int i = 0; i < rocklingsWhenHungry; i++) SpawnRockling();
            }
            yield return new WaitForSeconds(0.5f);
        }
    }

    void SpawnRockling()
    {
        Rockling settings = null;
        GameObject template = null;
        var spawner = FindAnyObjectByType<EnemySpawner>(FindObjectsInactive.Include);
        if (spawner && spawner.enemy) { template = spawner.enemy; settings = spawner.rocklingSettings; }
        if (!template)
        {
            var any = FindAnyObjectByType<Rockling>(FindObjectsInactive.Include);
            if (any) { template = any.gameObject; settings = any; }
        }
        if (!template) { Debug.LogWarning("[Abyss Drake] No Rockling in the scene to raise for the shadow to absorb.", this); return; }

        Vector2 c = Random.insideUnitCircle * (arenaRadius * 0.7f);
        Vector3 pos = EnemyFinder.Ground(centre + new Vector3(c.x, 0f, c.y));
        Vector3 look = player ? Flat(player.position - pos) : Vector3.forward;
        Quaternion rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;

        bool wasActive = template.activeSelf;
        template.SetActive(false);                       // copies wake up only once they're set up
        var go = Instantiate(template, pos, rot);
        template.SetActive(wasActive);
        go.name = template.name;

        Rockling r = go.GetComponent<Rockling>();
        if (!r) { r = Rockling.BuildAround(go, settings, pos, rot); }
        else
        {
            if (settings && settings != r) r.CopySettingsFrom(settings);
            go.SetActive(true);
        }
        if (!r) return;
        r.RiseFromFloor();
        r.Alert();
        rocklings.Add(r);
    }

    // ===================================================================== phase 2 summons
    IEnumerator SummonWardens()
    {
        if (wardens <= 0) yield break;
        var source = FindAnyObjectByType<CinderWarden>(FindObjectsInactive.Include);
        if (!source) { Debug.LogWarning("[Abyss Drake] No Cinder Warden in the scene to summon copies of.", this); yield break; }

        Vector3 toPlayer = Flat(player.position - transform.position).normalized;
        if (toPlayer.sqrMagnitude < 0.01f) toPlayer = Flat(transform.forward).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, toPlayer);
        for (int i = 0; i < wardens; i++)
        {
            float s = (i % 2 == 0 ? 1f : -1f) * (1f + i / 2);
            Vector3 pos = transform.position + side * s * 6f + toPlayer * 3f;
            pos = EnemyFinder.Ground(ClampToArena(pos, 3f), 3f, 10f);
            PlaceholderSparkle.Spawn(pos + Vector3.up, new Vector3(3f, 2f, 3f), Purple, MeteorRed, 80);
            ShockwaveRing.Spawn(pos + Vector3.up * 0.05f, 3.5f, Purple, 0.6f);

            bool wasActive = source.gameObject.activeSelf;
            if (wasActive) source.gameObject.SetActive(false);              // copy it switched off, so it doesn't start early
            Vector3 face = Flat(player.position - pos);
            var go = Instantiate(source.gameObject, pos, face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : Quaternion.identity);
            if (wasActive) source.gameObject.SetActive(true);

            go.name = "Cinder Warden (summoned)";
            go.transform.localScale = source.transform.localScale * wardenScale;
            var w = go.GetComponent<CinderWarden>();
            w.maxHealth = wardenHealth;
            w.openGatesOnDeath = false;
            w.gatesToOpen.Clear();
            w.dropHeart = false;
            w.fillsUltimate = false;
            w.crystalDrops = 1;
            w.showTopOfScreenBar = false;
            w.riseFromFloor = true;
            w.riseWhen = CinderWarden.RiseTrigger.WhenGameStarts;
            w.sightRange = Mathf.Max(w.sightRange, arenaRadius * 2.5f);
            w.snapToFloorOnStart = true;
            go.SetActive(true);
            summoned.Add(w);
            yield return new WaitForSeconds(0.4f);
        }
    }

    // ===================================================================== teleport
    Vector3 PickTeleportSpot()
    {
        Vector3 best = home; float bestScore = -1f;
        for (int i = 0; i < 16; i++)
        {
            Vector2 o = Random.insideUnitCircle.normalized * Random.Range(arenaRadius * 0.3f, arenaRadius * 0.65f);
            Vector3 p = new Vector3(centre.x + o.x, baseHeight, centre.z + o.y);
            float fromPlayer = Flat(p - player.position).magnitude;
            float fromMe = Flat(p - transform.position).magnitude;
            float score = Mathf.Min(fromPlayer, minDistanceFromPlayer * 1.5f) + Mathf.Min(fromMe, 8f) * 0.5f;
            if (fromPlayer >= minDistanceFromPlayer && score > bestScore) { bestScore = score; best = p; }
        }
        Vector3 g = EnemyFinder.Ground(best, 4f, 10f);
        return new Vector3(best.x, Mathf.Abs(g.y - baseHeight) < 3f ? g.y : baseHeight, best.z);
    }

    IEnumerator Teleport(Vector3 to)
    {
        if (!this) yield break;
        turning = false;
        Bounds b = BodyBounds();
        DarkBurst(b);
        if (health) health.Invulnerable = true;

        for (float t = 0f; t < vanishSeconds; t += Time.deltaTime)
        {
            float k = t / vanishSeconds;
            transform.localScale = baseScale * Mathf.Lerp(1f, 0.05f, k * k);
            yaw += 720f * Time.deltaTime;
            yield return null;
        }
        Show(false);
        yield return new WaitForSeconds(0.35f);

        transform.position = to;
        if (player)
        {
            Vector3 face = Flat(player.position - to);
            if (face.sqrMagnitude > 0.01f) yaw = Quaternion.LookRotation(face).eulerAngles.y;
        }
        // reappear with the hitbox still OFF: a body growing around the player would shove them through the floor
        Show(true, colliders: false);
        if (health) health.Invulnerable = true;
        transform.localScale = baseScale * 0.05f;
        DarkBurst(BodyBounds());
        ShockwaveRing.Spawn(to + Vector3.up * 0.05f, 5f, Purple, 0.5f);
        KnockPlayerOut();                                  // caught where it lands: blasted back, not swallowed
        for (float t = 0f; t < vanishSeconds; t += Time.deltaTime)
        {
            float k = t / vanishSeconds;
            transform.localScale = baseScale * Mathf.Lerp(0.05f, 1f, 1f - (1f - k) * (1f - k));
            yield return null;
        }
        transform.localScale = baseScale;

        // only turn the hitbox back on once the player is clear of it
        for (float t = 0f; t < 1.5f && PlayerInFootprint(); t += Time.deltaTime)
        {
            if (!PlayerLaunch.IsFlying(player.gameObject)) KnockPlayerOut();
            yield return null;
        }
        foreach (var c in GetComponents<Collider>()) c.enabled = true;
        if (health) health.Invulnerable = false;
        turning = true;
    }

    // ----- keeping the player out of the drake's body
    float FootprintRadius()
    {
        float r = 2.5f;
        if (TryGetComponent(out BoxCollider box))
        {
            Vector3 size = Vector3.Scale(box.size, baseScale);
            r = Mathf.Max(size.x, size.z) * 0.5f;
        }
        return r + 0.6f;                                   // + the player's own width
    }

    Vector3 FootprintCentre()
    {
        if (!TryGetComponent(out BoxCollider box)) return transform.position;
        Vector3 c = transform.position + transform.rotation * Vector3.Scale(box.center, baseScale);
        c.y = transform.position.y;
        return c;
    }

    bool PlayerInFootprint()
    {
        if (!player) return false;
        Vector3 d = player.position - FootprintCentre();
        return d.y > -2f && d.y < FxUtil.TopOf(transform) + 1f && Flat(d).magnitude < FootprintRadius();
    }

    void KnockPlayerOut()
    {
        if (!player || !PlayerInFootprint() || PlayerDeath.On(player.gameObject).IsDead) return;
        PlaceholderSparkle.Spawn(player.position + Vector3.up, new Vector3(1.2f, 1.6f, 1.2f), Purple, Color.white, 30);
        PlayerLaunch.Launch(player.gameObject, FootprintCentre(), FootprintRadius() + 3.5f, 0f, centre, arenaRadius);
    }

    /// <summary>Safety net: a player who somehow drops below the arena floor is put back on it, away from the drake.</summary>
    void RescueFallenPlayer()
    {
        if (!player) return;
        if (player.position.y > centre.y - 4f || Flat(player.position - centre).magnitude > arenaRadius + 3f) return;
        Vector3 away = Flat(centre - transform.position);
        if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
        Vector3 spot = centre + away.normalized * arenaRadius * 0.4f;
        spot = EnemyFinder.Ground(spot + Vector3.up * 3f, 1f, 8f);
        if (player.TryGetComponent(out Rigidbody rb))
        {
            if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
            rb.position = spot + Vector3.up * 1.1f;
        }
        player.position = spot + Vector3.up * 1.1f;
        PlaceholderSparkle.Spawn(spot + Vector3.up, new Vector3(1.2f, 2f, 1.2f), Purple, Color.white, 40);
    }

    void Show(bool on, bool colliders = true)
    {
        vanished = !on;
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (!(r is ParticleSystemRenderer)) r.enabled = on;
        foreach (var l in GetComponentsInChildren<Light>()) l.enabled = on;
        if (colliders) foreach (var c in GetComponents<Collider>()) c.enabled = on;
        if (on) { transform.localScale = baseScale; if (health) health.Invulnerable = false; }
    }

    void DarkBurst(Bounds b)
    {
        PlaceholderSparkle.Spawn(b.center, b.size * 0.8f, Purple, new Color(0.15f, 0f, 0.25f), 120);
        CameraShake.Shake(0.15f, 0.3f);
    }

    Bounds BodyBounds()
    {
        bool any = false; Bounds b = new Bounds(transform.position + Vector3.up * 2f, Vector3.one * 3f);
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // ===================================================================== helpers
    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    bool InArena(Vector3 p, float margin) => Flat(p - centre).magnitude < arenaRadius - margin;

    Vector3 ClampToArena(Vector3 p, float margin)
    {
        Vector3 d = Flat(p - centre);
        float max = arenaRadius - margin;
        if (d.magnitude > max) d = d.normalized * max;
        return new Vector3(centre.x + d.x, p.y, centre.z + d.z);
    }

    public static float HeartHp()
    {
        var bar = FindAnyObjectByType<HeartHealthBar>();
        return bar ? bar.healthPerHeart : 10f;
    }

    /// <summary>Hits the player with a boss attack. Returns true if it landed (false = dodged / blocked / dead).</summary>
    public static bool HitPlayer(GameObject player, float damage, Vector3 from, GameObject source, out bool blocked)
    {
        blocked = false;
        var h = player.GetComponent<Health>();
        if (!h || h.IsDead) return false;
        bool invulnerable = h.IsInvulnerable;
        Vector3 push = Flat(player.transform.position - from).normalized;
        bool landed = h.TakeHit(new HitInfo { damage = damage, knockback = push * 6f, point = player.transform.position + Vector3.up, source = source });
        blocked = !landed && !invulnerable;
        return landed;
    }
}

/// <summary>The drake's orbs and meteors hurting the lesser enemies caught in them.</summary>
public static class AbyssDanger
{
    /// <summary>
    /// Damages every lesser enemy in a radius and shoves them out from the centre.
    /// Not the drake itself, and not its shadow double (the drake's magic doesn't touch it).
    /// </summary>
    public static void HitEnemies(Vector3 centre, float radius, float damage, float push, Health owner, HashSet<Health> already = null)
    {
        foreach (var h in EnemyFinder.InRadius(centre + Vector3.up * 0.5f, radius))
        {
            if (h == owner || h.GetComponent<ShadowDouble>() || (already != null && !already.Add(h))) continue;
            Vector3 dir = h.transform.position - centre; dir.y = 0f;
            dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Random.insideUnitSphere.normalized;
            try
            {
                h.TakeHit(new HitInfo
                {
                    damage = damage, poiseDamage = damage, knockback = (dir + Vector3.up * 0.3f) * push,
                    point = h.transform.position, source = owner ? owner.gameObject : null
                });
            }
            catch (System.Exception e) { Debug.LogException(e, h); }   // one enemy's error mustn't freeze the orb / meteor
        }
    }
}

/// <summary>A black-purple glowing orb: arcs to a spot, lands, pulses, then swells into a dome that flings the player.</summary>
public class AbyssOrb : MonoBehaviour
{
    readonly HashSet<Health> struck = new HashSet<Health>();
    Vector3 from, to;
    float flight, radius, fuse, grow, damage, fling, stun, arenaRadius;
    Vector3 arenaCentre;
    Health owner;
    Transform core, shell, warn;
    Light glow;
    bool hit;

    public static void Throw(Vector3 from, Vector3 groundTarget, float flight, float radius, float fuse, float grow, float damage,
                             float fling, float stun, Health owner, Vector3 arenaCentre, float arenaRadius)
    {
        var go = new GameObject("Abyss Orb");
        go.transform.position = from;
        var o = go.AddComponent<AbyssOrb>();
        o.from = from; o.to = groundTarget; o.flight = flight; o.radius = radius; o.fuse = fuse; o.grow = grow; o.damage = damage;
        o.fling = fling; o.stun = stun; o.owner = owner; o.arenaCentre = arenaCentre; o.arenaRadius = arenaRadius;
    }

    private void Start()
    {
        core = FxUtil.Shape(PrimitiveType.Sphere, "Core", transform, FxUtil.Glowing(new Color(0.03f, 0f, 0.06f), 1f)).transform;
        core.localScale = Vector3.one * 0.9f;
        shell = FxUtil.Shape(PrimitiveType.Sphere, "Glow", transform, FxUtil.Unlit(new Color(0.55f, 0.15f, 0.95f, 0.35f), true)).transform;
        shell.localScale = Vector3.one * 1.4f;
        glow = FxUtil.PointLight(transform, AbyssDrakeAI.Purple, 7f, 4f);

        var trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.35f; trail.widthMultiplier = 0.9f;
        trail.material = new Material(Shader.Find("Sprites/Default"));
        trail.colorGradient = Grad(new Color(0.55f, 0.15f, 0.95f, 0.8f), new Color(0.05f, 0f, 0.1f, 0f));
        trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);

        // where it'll land (and how big the blast gets)
        warn = FxUtil.Shape(PrimitiveType.Cylinder, "Danger", null, FxUtil.Unlit(new Color(0.5f, 0.1f, 0.9f, 0.22f), true)).transform;
        warn.position = to + Vector3.up * 0.04f;
        warn.localScale = new Vector3(0.1f, 0.01f, 0.1f);
        StartCoroutine(Run());

        // failsafe: if anything ever stops Run() early, the orb (and its dark dome) still goes away
        Destroy(gameObject, flight + fuse + grow + 2f);
        Destroy(warn.gameObject, flight + fuse + grow + 2f);
    }

    static Gradient Grad(Color a, Color b)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                  new[] { new GradientAlphaKey(a.a, 0f), new GradientAlphaKey(b.a, 1f) });
        return g;
    }

    IEnumerator Run()
    {
        // arc to the target
        float apex = Mathf.Max(3f, (from.y - to.y) + 2f);
        for (float t = 0f; t < flight; t += Time.deltaTime)
        {
            float k = t / flight;
            Vector3 p = Vector3.Lerp(from, to + Vector3.up * 0.7f, k);
            p.y += apex * 4f * k * (1f - k) * 0.5f;
            transform.position = p;
            warn.localScale = new Vector3(radius * 2f * k, 0.01f, radius * 2f * k);
            core.Rotate(0f, 400f * Time.deltaTime, 0f);
            yield return null;
            if (OwnerGone()) { Fizzle(); yield break; }
        }
        transform.position = to + Vector3.up * 0.7f;
        warn.localScale = new Vector3(radius * 2f, 0.01f, radius * 2f);
        ShockwaveRing.Spawn(to + Vector3.up * 0.05f, 1.6f, AbyssDrakeAI.Purple, 0.35f);
        PlaceholderSparkle.Spawn(transform.position, Vector3.one, AbyssDrakeAI.Purple, Color.black, 30);

        // pulse on the ground: the moment to run
        for (float t = 0f; t < fuse; t += Time.deltaTime)
        {
            float beat = 1f + 0.25f * Mathf.Sin(t * 30f);
            shell.localScale = Vector3.one * 1.4f * beat;
            glow.intensity = 4f + 4f * beat;
            yield return null;
            if (OwnerGone()) { Fizzle(); yield break; }
        }

        // swell into a dome
        CameraShake.Shake(0.25f, 0.5f);
        ShockwaveRing.Spawn(to + Vector3.up * 0.05f, radius, AbyssDrakeAI.Purple, Mathf.Max(0.6f, grow));
        for (float t = 0f; t < grow; t += Time.deltaTime)
        {
            float r = Mathf.Lerp(0.7f, radius, 1f - (1f - t / grow) * (1f - t / grow));
            shell.localScale = Vector3.one * r * 2f;
            core.localScale = Vector3.one * Mathf.Lerp(0.9f, r * 1.2f, t / grow);
            glow.range = r * 2.5f; glow.intensity = 9f;
            if (!hit) TryHit(r);
            AbyssDanger.HitEnemies(to, r, damage, fling, owner, struck);   // the dome hits other monsters too
            yield return null;
        }
        Destroy(warn.gameObject);
        PlaceholderSparkle.Spawn(to + Vector3.up * radius * 0.5f, new Vector3(radius * 2f, radius, radius * 2f), AbyssDrakeAI.Purple, Color.black, 120);

        // fade
        for (float t = 0f; t < 0.4f; t += Time.deltaTime)
        {
            float k = 1f - t / 0.4f;
            shell.localScale = Vector3.one * radius * 2f * (0.6f + 0.4f * k);
            core.localScale = Vector3.one * radius * 1.2f * k;
            glow.intensity = 9f * k;
            yield return null;
        }
        Destroy(gameObject);
    }

    bool OwnerGone() => !owner || owner.IsDead;

    void Fizzle()
    {
        PlaceholderSparkle.Spawn(transform.position, Vector3.one, AbyssDrakeAI.Purple, Color.black, 30);
        if (warn) Destroy(warn.gameObject);
        Destroy(gameObject);
    }

    void TryHit(float r)
    {
        var p = HudUtil.FindPlayer();
        if (!p) return;
        Vector3 d = p.transform.position - to;
        if (d.y > r + 0.5f || d.y < -1.5f) return;
        d.y = 0f;
        if (d.magnitude > r + 0.4f) return;
        hit = true;

        bool landed = AbyssDrakeAI.HitPlayer(p, damage, to, owner ? owner.gameObject : gameObject, out bool blocked);
        if (landed && !PlayerDeath.On(p).IsDead)
            PlayerLaunch.Launch(p, to, fling, stun, arenaCentre, arenaRadius);
        else if (blocked)
            PlayerLaunch.Launch(p, to, fling * 0.35f, 0f, arenaCentre, arenaRadius);   // the shield holds, but they skid back
    }
}

/// <summary>A meteor: a red warning circle grows, then a burning black rock crashes down on it.</summary>
public class AbyssMeteor : MonoBehaviour
{
    Vector3 target;
    float radius, warning, fall, damage;
    Health owner;

    /// <param name="dropChance">Chance (0-1) the impact leaves a crystal: red = health, blue = magic.</param>
    public static void Drop(Vector3 groundTarget, float radius, float warning, float fall, float damage, Health owner, float dropChance = 0f)
    {
        var go = new GameObject("Abyss Meteor");
        go.transform.position = groundTarget;
        var m = go.AddComponent<AbyssMeteor>();
        m.target = groundTarget; m.radius = radius; m.warning = warning; m.fall = Mathf.Min(fall, warning); m.damage = damage; m.owner = owner;
        m.dropChance = dropChance;
    }

    float dropChance;

    private void Start() => StartCoroutine(Run());

    IEnumerator Run()
    {
        var ring = FxUtil.Shape(PrimitiveType.Cylinder, "Warning", transform, FxUtil.Unlit(new Color(1f, 0.15f, 0.05f, 0.3f), true)).transform;
        ring.position = target + Vector3.up * 0.05f;
        var edge = FxUtil.Shape(PrimitiveType.Cylinder, "Edge", transform, FxUtil.Unlit(new Color(1f, 0.25f, 0.1f, 0.18f), true)).transform;
        edge.position = target + Vector3.up * 0.04f;
        edge.localScale = new Vector3(radius * 2f, 0.01f, radius * 2f);

        // the rock: black core in red-hot glow, falling at a slant
        Vector3 slant = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized * 9f;
        Vector3 sky = target + Vector3.up * 24f + slant;
        var rock = new GameObject("Rock").transform;
        rock.SetParent(transform, false);
        rock.position = sky;
        var c = FxUtil.Shape(PrimitiveType.Sphere, "Core", rock, FxUtil.Glowing(new Color(0.08f, 0.01f, 0.02f), 1f)).transform;
        c.localScale = Vector3.one * 1.1f;
        var g = FxUtil.Shape(PrimitiveType.Sphere, "Fire", rock, FxUtil.Unlit(new Color(1f, 0.25f, 0.05f, 0.45f), true)).transform;
        g.localScale = Vector3.one * 1.6f;
        var light = FxUtil.PointLight(rock, AbyssDrakeAI.MeteorRed, 8f, 0f);
        var trail = rock.gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.4f; trail.widthMultiplier = 1.2f;
        trail.material = new Material(Shader.Find("Sprites/Default"));
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.5f, 0.1f), 0f), new GradientColorKey(new Color(0.3f, 0f, 0.4f), 1f) },
                     new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = grad;
        trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        rock.gameObject.SetActive(false);

        for (float t = 0f; t < warning; t += Time.deltaTime)
        {
            float k = t / warning;
            ring.localScale = new Vector3(radius * 2f * k, 0.01f, radius * 2f * k);
            float fallT = t - (warning - fall);
            if (fallT >= 0f)
            {
                if (!rock.gameObject.activeSelf) rock.gameObject.SetActive(true);
                float f = fallT / fall;
                rock.position = Vector3.Lerp(sky, target + Vector3.up * 0.5f, f * f);
                light.intensity = 6f * f;
            }
            yield return null;
        }

        // impact
        rock.gameObject.SetActive(false);
        ring.gameObject.SetActive(false); edge.gameObject.SetActive(false);
        ShockwaveRing.Spawn(target + Vector3.up * 0.05f, radius * 1.2f, AbyssDrakeAI.MeteorRed, 0.45f);
        PlaceholderSparkle.Spawn(target + Vector3.up * 0.6f, new Vector3(radius * 1.5f, 1.2f, radius * 1.5f), AbyssDrakeAI.MeteorRed, AbyssDrakeAI.Purple, 60);
        CameraShake.Shake(0.12f, 0.25f);
        var flash = FxUtil.PointLight(transform, AbyssDrakeAI.MeteorRed, radius * 4f, 8f);
        flash.transform.position = target + Vector3.up;

        if (owner && !owner.IsDead)
        {
            AbyssDanger.HitEnemies(target, radius + 0.3f, damage, 5f, owner);   // crushes other monsters too
            LootCrystal.Roll(target, dropChance);                                // shards of the rock: health or magic
            var p = HudUtil.FindPlayer();
            if (p)
            {
                Vector3 d = p.transform.position - target;
                if (d.y > -1.5f && d.y < 3f && new Vector2(d.x, d.z).magnitude <= radius + 0.3f)
                    if (AbyssDrakeAI.HitPlayer(p, damage, target, owner.gameObject, out _) && p.TryGetComponent(out Rigidbody rb) && !rb.isKinematic)
                    {
                        Vector3 push = new Vector3(d.x, 0f, d.z).normalized * 5f + Vector3.up * 2f;
                        rb.AddForce(push, ForceMode.VelocityChange);
                    }
            }
        }

        for (float t = 0f; t < 0.3f; t += Time.deltaTime) { flash.intensity = 8f * (1f - t / 0.3f); yield return null; }
        Destroy(gameObject);
    }
}

/// <summary>
/// Flings the player away from a point in a low arc: stopped short of walls (and the arena edge) so they can never
/// be thrown over or through them, then stunned where they land.
/// </summary>
public class PlayerLaunch : MonoBehaviour
{
    public static bool IsFlying(GameObject player) => player && player.TryGetComponent(out PlayerLaunch l) && l.flying;

    bool flying;

    public static void Launch(GameObject player, Vector3 from, float distance, float stunSeconds, Vector3 arenaCentre, float arenaRadius)
    {
        if (!player.TryGetComponent(out PlayerLaunch l)) l = player.AddComponent<PlayerLaunch>();
        if (l.flying) return;
        l.StartCoroutine(l.Fly(from, distance, stunSeconds, arenaCentre, arenaRadius));
    }

    IEnumerator Fly(Vector3 from, float distance, float stunSeconds, Vector3 arenaCentre, float arenaRadius)
    {
        flying = true;
        var rb = GetComponent<Rigidbody>();
        Vector3 start = transform.position;
        Vector3 dir = start - from; dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = -transform.forward;
        dir.Normalize();

        // stop short of anything solid in the way (walls, pillars, gates)
        float dist = distance;
        foreach (var h in Physics.SphereCastAll(start + Vector3.up * 1f, 0.45f, dir, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<Health>()) continue;
            if (h.distance <= 0f) continue;
            dist = Mathf.Min(dist, h.distance - 0.5f);
        }
        dist = Mathf.Max(0f, dist);
        Vector3 end = start + dir * dist;

        // and never past the arena's edge
        if (arenaRadius > 0f)
        {
            Vector3 d = end - arenaCentre; d.y = 0f;
            float max = arenaRadius - 1.5f;
            if (d.magnitude > max) end = new Vector3(arenaCentre.x, end.y, arenaCentre.z) + d.normalized * max;
        }
        Vector3 ground = EnemyFinder.Ground(end, 2f, 6f);
        if (Mathf.Abs(ground.y - start.y) < 2f) end.y = ground.y + (start.y - EnemyFinder.Ground(start, 0.5f, 3f).y);

        float seconds = Mathf.Lerp(0.35f, 0.8f, dist / Mathf.Max(1f, distance));
        if (stunSeconds > 0f) PlayerStun.On(gameObject).Stun(seconds + stunSeconds);
        transform.rotation = Quaternion.LookRotation(-dir);          // thrown backwards, facing the blast

        // no stun: still hold the movement script off while flying (a stun does that itself)
        movementHeld = stunSeconds <= 0f && TryGetComponent(out PlayerMovement mv) && mv.enabled ? mv : null;
        if (movementHeld) movementHeld.enabled = false;

        bool wasKinematic = rb && rb.isKinematic;
        if (rb) { if (!rb.isKinematic) rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
        const float apex = 1.6f;                                   // low: well under the walls
        for (float t = 0f; t < seconds; t += Time.fixedDeltaTime)
        {
            float k = t / seconds;
            Vector3 p = Vector3.Lerp(start, end, 1f - (1f - k) * (1f - k));
            p.y += apex * 4f * k * (1f - k);
            if (rb) rb.MovePosition(p); else transform.position = p;
            yield return new WaitForFixedUpdate();
        }
        if (rb) { rb.MovePosition(end); yield return new WaitForFixedUpdate(); rb.isKinematic = wasKinematic; rb.linearVelocity = Vector3.zero; }
        else transform.position = end;
        if (stunSeconds > 0f) PlaceholderSparkle.Spawn(end + Vector3.up * 0.3f, new Vector3(1.5f, 0.4f, 1.5f), AbyssDrakeAI.Purple, Color.white, 30);
        GiveMovementBack();
        flying = false;
    }

    PlayerMovement movementHeld;

    void GiveMovementBack()
    {
        if (!movementHeld) return;
        movementHeld.enabled = true;
        movementHeld = null;
    }

    private void OnDisable()
    {
        if (!flying) return;
        flying = false;
        GiveMovementBack();
        if (TryGetComponent(out Rigidbody rb)) rb.isKinematic = false;
    }
}
