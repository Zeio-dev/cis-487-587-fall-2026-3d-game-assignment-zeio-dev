using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// The Cinder Warden mini-boss.
/// BEHAVIOUR
///   - Asleep until it SEES the player (in Sight Range with nothing blocking the view), then chases.
///   - Lose it behind a wall and it goes to where it last saw you, searches, then floats back home.
/// ATTACKS (each one shows a red zone on the floor first - get out of it to dodge)
///   - Light, "Punch": close range. A quick one-fist punch in front.
///   - Ranged, "Rock Throw": when you keep your distance it stops, then hurls 5 rocks at you one by one.
///   - Heavy, "Earthquake": a ring around itself that damages and STUNS (5 s). Happens when you stay
///     too close for too long, or right after you hit it with a strong attack. Jump to dodge it.
/// Every number is in the Inspector, under the headings below.
/// </summary>
[RequireComponent(typeof(Health), typeof(CinderWardenRig))]
[AddComponentMenu("Enemies/Cinder Warden")]
[DefaultExecutionOrder(-50)]   // checks/repairs its model before the rig reads it
public partial class CinderWarden : MonoBehaviour, IStunnable
{
    public enum State { Dormant, Chase, Search, Return, Windup, Strike, Recover, Dead, Hidden, Rising }
    enum Kind { Punch, Rocks, Quake }

    // ===================================================================== settings
    [Serializable]
    public class PunchAttack
    {
        public bool enabled = true;
        [Tooltip("Punches when the player is this close (metres, centre to centre).")]
        [Min(0f)] public float range = 3.8f;
        [Min(0f)] public float cooldown = 1.6f;
        [Tooltip("Size of the red strip in front: width, length.")]
        public Vector2 zoneSize = new Vector2(2.2f, 3.6f);
        [Tooltip("Gap between the Warden and the start of the strip.")]
        public float zoneOffset = 0.4f;
        [Tooltip("Seconds of warning before the punch lands.")]
        [Min(0.05f)] public float windup = 0.5f;
        [Tooltip("Part of the windup it keeps turning to follow you. After that it's locked in.")]
        [Range(0f, 1f)] public float trackFraction = 0.6f;
        [Min(0f)] public float recovery = 0.5f;
        [Min(0f)] public float damage = 10f;
        [Min(0f)] public float knockback = 5f;
    }

    [Serializable]
    public class RockThrow
    {
        public bool enabled = true;
        [Tooltip("Only throws when the player is at least this far away...")]
        [Min(0f)] public float minRange = 5f;
        [Tooltip("...and no further than this.")]
        [Min(0f)] public float maxRange = 18f;
        [Min(0f)] public float cooldown = 6f;
        [Tooltip("Seconds it stands still gathering rocks before the first throw.")]
        [Min(0.05f)] public float windup = 0.8f;
        [Range(1, 12)] public int shots = 5;
        [Min(0.05f)] public float timeBetweenShots = 0.4f;
        [Min(1f)] public float rockSpeed = 16f;
        [Tooltip("0 = aims where you are. 1 = aims where you're running to.")]
        [Range(0f, 1f)] public float aimAhead = 0.3f;
        [Min(0.1f)] public float rockSize = 0.5f;
        [Min(0f)] public float recovery = 1f;
        [Tooltip("Per rock.")]
        [Min(0f)] public float damage = 8f;
        [Min(0f)] public float knockback = 4f;
    }

    [Serializable]
    public class Earthquake
    {
        public bool enabled = true;
        [Tooltip("Size of the ring around the Warden.")]
        [Min(0.5f)] public float radius = 5.5f;
        [Min(0.05f)] public float windup = 1.2f;
        [Min(0f)] public float recovery = 1.5f;
        [Tooltip("Shortest time between two earthquakes.")]
        [Min(0f)] public float cooldown = 8f;
        [Min(0f)] public float damage = 15f;
        [Min(0f)] public float knockback = 6f;
        [Tooltip("Seconds the player is stunned if caught.")]
        [Min(0f)] public float stunSeconds = 5f;
        [Tooltip("A player in the air when it lands isn't hit.")]
        public bool jumpToDodge = true;

        [Header("What sets it off")]
        [Tooltip("Player within this distance counts as 'too close'.")]
        [Min(0f)] public float tooCloseRange = 3.5f;
        [Tooltip("Seconds the player can stay too close before it quakes.")]
        [Min(0f)] public float tooCloseSeconds = 3f;
        [Tooltip("A single hit doing at least this much damage counts as a strong attack and sets it off. 0 = off.")]
        [Min(0f)] public float strongHitDamage = 30f;

        [Header("Look")]
        public Color ringColor = new Color(1f, 0.5f, 0.12f);
        [Range(0f, 2f)] public float cameraShake = 0.6f;
        [Min(0f)] public float shakeSeconds = 0.8f;
    }

    [Header("Model")]
    [Tooltip("The 3D model to use. Empty = CinderWarden.fbx in Assets/_Game/Enemies/CinderWarden. " +
             "Set up happens when you add this component (or right-click > Set Up Model + Parts).")]
    public GameObject modelAsset;

    [Tooltip("Show the big health bar at the top of the screen as well as the one over its head.")]
    public bool showTopOfScreenBar = false;

    [Header("Stats")]
    public string displayName = "Cinder Warden";
    [Tooltip("Max HP. Also sets the Health component.")]
    [Min(1f)] public float maxHealth = 600f;

    [Header("Senses")]
    [Tooltip("How far it can see the player.")]
    [Min(0f)] public float sightRange = 14f;
    [Tooltip("Height of its eyes above its feet.")]
    [Min(0f)] public float eyeHeight = 3.3f;
    [Tooltip("What blocks its view (walls). Everything by default; the Warden and player are ignored.")]
    public LayerMask sightBlockers = ~0;
    [Tooltip("Seconds without seeing the player before it goes searching.")]
    [Min(0f)] public float loseSightTime = 2f;
    [Tooltip("Seconds it searches where it last saw you before giving up.")]
    [Min(0f)] public float searchTime = 4f;
    [Tooltip("After giving up, float back to where it started.")]
    public bool returnHome = true;

    [Header("Movement")]
    [Min(0f)] public float moveSpeed = 2.6f;
    [Tooltip("Degrees per second.")]
    [Min(1f)] public float turnSpeed = 140f;
    [Tooltip("Seconds after first spotting you before it attacks.")]
    [Min(0f)] public float firstAttackDelay = 1f;

    [Header("Attack speed & frequency (all attacks)")]
    [Tooltip("How fast it attacks: warnings, swings, rock throws and recovery. " +
             "2 = twice as fast (harder to dodge), 0.5 = half speed (easier).")]
    [Range(0.25f, 3f)] public float attackSpeed = 1f;
    [Tooltip("How often it attacks: shortens/lengthens every cooldown. 2 = twice as often, 0.5 = half as often.")]
    [Range(0.25f, 3f)] public float attackFrequency = 1f;
    [Tooltip("Rest after any attack before it can start another one (seconds, before Attack Frequency).")]
    [Min(0f)] public float restBetweenAttacks = 0.6f;

    [Header("Light attack: Punch")]
    public PunchAttack punch = new PunchAttack();
    [Header("Ranged attack: Rock Throw")]
    public RockThrow rockThrow = new RockThrow();
    [Header("Heavy attack: Earthquake")]
    public Earthquake earthquake = new Earthquake();

    [Header("Enrage")]
    [Tooltip("Gets faster below this fraction of health (0.4 = 40%). 0 = never.")]
    [Range(0f, 1f)] public float enrageBelow = 0.4f;
    [Tooltip("Speeds up movement, windups and cooldowns by this much when enraged.")]
    [Range(1f, 3f)] public float enrageSpeedMultiplier = 1.35f;

    [Header("Death")]
    [Tooltip("Sinks this far into the floor, then switches itself off (not deleted).")]
    [Min(0f)] public float sinkDepth = 3f;
    [Min(0.1f)] public float sinkTime = 2.5f;

    [Header("When defeated")]
    [Tooltip("Gates that open when it's defeated (sink into the floor). Empty = the object named Gate_BossEntrance.")]
    public List<GameObject> gatesToOpen = new List<GameObject>();
    [Tooltip("Off = opens no gates at all when defeated (e.g. a copy summoned by the Abyss Drake).")]
    public bool openGatesOnDeath = true;
    [Tooltip("Drop a heart container: picking it up adds a heart to the player's health (and the heart bar).")]
    public bool dropHeart = true;
    [Tooltip("Seconds after death before the heart appears (it sinks away first).")]
    [Min(0f)] public float heartDropDelay = 3f;
    [Tooltip("Picture extruded into the 3D heart it drops. Filled in with the HUD's heart PNG automatically.")]
    public Sprite heartImage;
    [Tooltip("Defeating it fills the player's ultimate gauge completely.")]
    public bool fillsUltimate = true;
    [Tooltip("Crystals it drops (red = health, blue = magic).")]
    [Range(0, 10)] public int crystalDrops = 3;

    [Header("Events")]
    public UnityEvent onSpotPlayer;
    public UnityEvent onLosePlayer;
    public UnityEvent onEnraged;
    [Tooltip("e.g. open the gate to the next room.")]
    public UnityEvent onDefeated;

    [Header("Placement")]
    [Tooltip("When the game starts, settle onto the floor if it's slightly above/below it.")]
    public bool snapToFloorOnStart = true;
    [Tooltip("The most it will move up or down to find the floor (metres).")]
    [Min(0.1f)] public float maxFloorSnap = 1.5f;

    [Header("Entrance: rise out of the floor")]
    [Tooltip("Starts hidden under the floor and slides straight up to where you placed it - " +
             "the gate's Sink Into Floor played in reverse - with smoke and flying rocks.")]
    public bool riseFromFloor = true;
    public enum RiseTrigger { WhenGateOpens, WhenPlayerSeen, WhenGameStarts, OnlyFromEvent }
    [Tooltip("When Gate Opens = rises as the gate below is unlocked (the door to its room).\n" +
             "When Player Seen = rises when it sees the player / they come close.\n" +
             "When Game Starts = rises straight away.\n" +
             "Only From Event = waits until something calls Rise() (e.g. a UnityEvent).")]
    public RiseTrigger riseWhen = RiseTrigger.WhenGateOpens;
    [Tooltip("When Gate Opens: the gate to watch. Empty = the object named Gate_KeyLocked.")]
    public KeyLockedGate gate;
    [Tooltip("When Gate Opens: seconds after the key goes in before it starts rising.")]
    [Min(0f)] public float riseDelay = 0.6f;
    [Tooltip("When Player Seen: also rises when the player comes this close to its spot, even if something blocks its view. 0 = off.")]
    [Min(0f)] public float riseIfPlayerWithin = 9f;
    [Tooltip("Extra distance below the floor it starts, so no part pokes out (like the gate's Sink Extra Depth).")]
    [Min(0f)] public float riseExtraDepth = 0.5f;
    [Tooltip("Seconds the rise takes.")]
    [Min(0.1f)] public float riseTime = 2f;
    [Tooltip("Speed over the rise (same ease-in/ease-out as the gate).")]
    public AnimationCurve riseCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Smoke and rock chunks bursting out of the ground.")]
    public bool riseSmokeAndRocks = true;
    [Tooltip("Width of the hole the smoke and rocks come out of.")]
    [Min(0.5f)] public float riseBurstRadius = 2.5f;
    [Range(0, 60)] public int riseRockCount = 18;

    [Header("Live readout (while playing)")]
    [SerializeField] State state = State.Dormant;
    [SerializeField] bool canSeePlayer;
    [Tooltip("Why it can or can't see the player right now.")]
    [SerializeField] string sightStatus = "";
    [SerializeField] float tooCloseTimer;

    // ===================================================================== runtime
    public State CurrentState => state;
    public bool IsEnraged { get; private set; }
    public bool CanSeePlayer => canSeePlayer;
    public Health Health { get; private set; }

    CinderWardenRig rig;
    EnemyHealthBar bar;
    MeshRenderer rockLook;
    Transform player;
    Health playerHealth;
    Rigidbody playerRb;
    float playerHalfHeight = 1f;

    Vector3 home, lastSeen;
    Quaternion homeRot;
    float lastSeenTime, searchStart, riseStart;
    float timer, nextPunch, nextRocks, nextQuake;
    bool strongHitPending;
    Kind current;
    int arm;
    Vector3 zoneCenter;
    Quaternion zoneRot;
    bool locked, hitDone;
    int shotsFired;
    float shotTimer;
    AttackTelegraph telegraph;
    float bodyRadius = 1.2f;
    float deadTime;
    Vector3 deathPos;
    readonly RaycastHit[] hits = new RaycastHit[16];

    float Speed => IsEnraged ? enrageSpeedMultiplier : 1f;
    float AttackSpeedNow => Speed * Mathf.Max(0.05f, attackSpeed);       // windups, swings, recovery
    float Frequency => Speed * Mathf.Max(0.05f, attackFrequency);         // cooldowns, rests between attacks
    float nextAnyAttack;

    /// <summary>The Cinder Warden this object sits inside, if any (e.g. one wrongly added to its Model).</summary>
    CinderWarden OuterWarden => transform.parent ? transform.parent.GetComponentInParent<CinderWarden>() : null;

    private void Awake()
    {
        // A second Cinder Warden on a child (like the Model) would fight the real one and knock the model flat
        var outer = OuterWarden;
        if (outer)
        {
            Debug.LogWarning($"[Cinder Warden] '{name}' is inside another Cinder Warden ('{outer.name}'), so its copy is switched off. " +
                             $"Remove Cinder Warden, Cinder Warden Rig, Enemy Health Bar, Health, Rigidbody and Capsule Collider from '{name}' " +
                             "- they belong only on the parent.", this);
            if (TryGetComponent(out CinderWardenRig r)) r.enabled = false;
            if (TryGetComponent(out EnemyHealthBar b)) b.enabled = false;
            foreach (var c in GetComponents<Collider>()) c.enabled = false;
            enabled = false;
            return;
        }

        Health = GetComponent<Health>();
        Health.SetMaxHealth(maxHealth);
        rig = GetComponent<CinderWardenRig>();
        bar = GetComponent<EnemyHealthBar>();
        if (bar) { bar.showBossBar = showTopOfScreenBar; bar.showOverheadBar = true; }

        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);   // always stand upright
        CheckModel();
        if (TryGetComponent(out CapsuleCollider cap)) bodyRadius = cap.radius * transform.lossyScale.x;

        // The script moves the Warden itself; physics must never push, drop or tip it over
        if (TryGetComponent(out Rigidbody body))
        {
            body.isKinematic = true;
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezeAll;
        }
        foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            if (r.name.StartsWith("RubbleRock")) { rockLook = r; break; }
        home = transform.position;
        homeRot = transform.rotation;
    }

    private void OnValidate()
    {
#if UNITY_EDITOR
        if (!heartImage && dropHeart)
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (!this || heartImage) return;
                heartImage = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(HudArt.Folder + "/Heart_Full.png");
                if (heartImage) UnityEditor.EditorUtility.SetDirty(this);
            };
#endif
        var h = GetComponent<Health>();
        if (h && !Mathf.Approximately(h.Max, maxHealth))
        {
            h.SetMaxHealth(maxHealth);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(h);
#endif
        }
    }

    private void OnEnable()
    {
        Health.Damaged += OnDamaged;
        Health.Died += OnDied;
        if (!MiniMap.Tracked.Contains(transform)) MiniMap.Tracked.Add(transform);
    }

    private void OnDisable()
    {
        if (!Health) return;
        Health.Damaged -= OnDamaged;
        Health.Died -= OnDied;
        MiniMap.Tracked.Remove(transform);
        ClearTelegraph();
    }

    private void Start()
    {
        var p = HudUtil.FindPlayer();
        if (p)
        {
            player = p.transform;
            playerRb = p.GetComponent<Rigidbody>();
            if (p.TryGetComponent(out CapsuleCollider cc)) playerHalfHeight = cc.height * 0.5f * p.transform.lossyScale.y;
        }
        else
        {
            sightStatus = "Can't find the player - tag it 'Player'";
            Debug.LogWarning($"{name}: couldn't find the player (tag it 'Player').", this);
        }
        if (bar) bar.displayName = displayName;
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);   // always stand upright
        homeRot = transform.rotation;
        if (snapToFloorOnStart) SnapToFloor();

        if (riseFromFloor)
        {
            // Gate sinks by (its top above its base + extra). Same depth here, so the Warden is fully under the floor.
            riseDepth = TopAboveFeet() + riseExtraDepth;
            state = State.Hidden;
            transform.position = home + Vector3.down * riseDepth;
            SetSolid(false);
            MiniMap.Tracked.Remove(transform);
            HookGate();
        }
    }

    float riseDepth;
    bool secondWave;

    float TopAboveFeet()
    {
        float top = 0f;
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (!(r is ParticleSystemRenderer)) top = Mathf.Max(top, r.bounds.max.y - transform.position.y);
        return top > 0f ? top : 5f;
    }

    float riseRequestedAt = -1f;

    /// <summary>Makes a hidden Warden rise (after an optional delay). Hook this to any UnityEvent.</summary>
    public void Rise() => Rise(0f);

    public void Rise(float delay)
    {
        if (state != State.Hidden) return;
        if (riseRequestedAt < 0f) riseRequestedAt = Time.time + delay;
    }

    void HookGate()
    {
        if (riseWhen != RiseTrigger.WhenGateOpens) return;
        if (!gate)
        {
            var g = GameObject.Find("Gate_KeyLocked");
            if (g) gate = g.GetComponent<KeyLockedGate>();
        }
        if (gate) gate.onUnlocked.AddListener(() => Rise(riseDelay));
        else
        {
            Debug.LogWarning($"[Cinder Warden] Rise When is 'When Gate Opens' but no gate was found " +
                             "(drag a Key Locked Gate into Gate). Rising when it sees the player instead.", this);
            riseWhen = RiseTrigger.WhenPlayerSeen;
        }
    }

    // backup trigger: rises when the player walks this close to its spot even if something blocks the view
    bool PlayerNearHome()
    {
        if (riseIfPlayerWithin <= 0f) return false;
        Vector3 d = player.position - home;
        return Mathf.Abs(d.y) < 4f && new Vector2(d.x, d.z).magnitude <= riseIfPlayerWithin;
    }

    void BeginRise()
    {
        state = State.Rising;
        riseStart = Time.time;
        secondWave = false;
        CameraShake.Shake(0.4f, riseTime);
        if (riseSmokeAndRocks) GroundBurstEffect.Spawn(home, riseBurstRadius, riseTime + 0.5f, rockLook, riseRockCount);
        if (bar) bar.SetEngaged(true);
    }

    void UpdateRise()
    {
        // the gate's sink, backwards: start at the bottom, follow the same curve up to its spot
        float t = Mathf.Clamp01((Time.time - riseStart) / riseTime);
        transform.position = home + Vector3.down * riseDepth * (1f - riseCurve.Evaluate(t));
        if (riseSmokeAndRocks && !secondWave && t >= 0.5f)
        {
            secondWave = true;                                  // more rocks break loose as the body pushes through
            GroundBurstEffect.Rocks(home, riseBurstRadius * 0.8f, rockLook, riseRockCount / 2);
        }
        if (t < 1f) return;

        transform.position = home;
        SetSolid(true);
        if (!MiniMap.Tracked.Contains(transform)) MiniMap.Tracked.Add(transform);
        state = State.Dormant;
        if (canSeePlayer) Spot();
    }

    void SetSolid(bool on)
    {
        foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = on;
    }

    // ===================================================================== main loop
    private void Update()
    {
        if (state == State.Dead) { Sink(); return; }
        if (!player) return;
        if (!playerHealth) playerHealth = player.GetComponent<Health>();   // the HUD may add it later
        if (Time.time < stunnedUntil) return;                              // stunned: frozen
        float dt = Time.deltaTime;

        canSeePlayer = LookForPlayer();
        if (canSeePlayer) { lastSeen = player.position; lastSeenTime = Time.time; }

        // pressure: standing next to it for too long builds up to an earthquake
        if (state != State.Dormant && state != State.Return && state != State.Hidden && state != State.Rising)
            tooCloseTimer = FlatDistance(player.position) <= earthquake.tooCloseRange
                ? tooCloseTimer + dt
                : Mathf.Max(0f, tooCloseTimer - dt * 0.5f);

        switch (state)
        {
            case State.Hidden:
                bool go = riseWhen switch
                {
                    RiseTrigger.WhenGameStarts => true,
                    RiseTrigger.WhenPlayerSeen => canSeePlayer || PlayerNearHome(),
                    _ => riseRequestedAt >= 0f && Time.time >= riseRequestedAt,   // gate opened / Rise() called
                };
                if (go) BeginRise();
                break;

            case State.Rising:
                UpdateRise();
                break;

            case State.Dormant:
                if (canSeePlayer) Spot();
                break;

            case State.Chase:
                if (playerHealth && playerHealth.IsDead) { Face(player.position, dt); break; }
                if (!canSeePlayer && Time.time - lastSeenTime > loseSightTime)
                {
                    state = State.Search;
                    searchStart = Time.time;
                    break;
                }
                Face(canSeePlayer ? player.position : lastSeen, dt);
                if (!TryStartAttack()) Approach(canSeePlayer ? player.position : lastSeen, punch.range * 0.8f, dt);
                break;

            case State.Search:
                if (canSeePlayer) { state = State.Chase; break; }
                Face(lastSeen, dt);
                Approach(lastSeen, 0.5f, dt);
                if (Time.time - searchStart > searchTime) GiveUp();
                break;

            case State.Return:
                if (canSeePlayer) { Spot(); break; }
                Face(home, dt);
                Approach(home, 0.1f, dt);
                if (FlatDistance(home) <= 0.15f)
                {
                    state = State.Dormant;
                    transform.rotation = homeRot;
                }
                break;

            case State.Windup: UpdateWindup(dt); break;
            case State.Strike: UpdateStrike(dt); break;

            case State.Recover:
                timer -= dt;
                if (timer <= 0f)
                {
                    state = State.Chase;
                    rig.SetPose(CinderWardenRig.Pose.Idle);
                    nextAnyAttack = Time.time + restBetweenAttacks / Frequency;
                }
                break;
        }
    }

    // ===================================================================== senses
    bool LookForPlayer()
    {
        if (playerHealth && playerHealth.IsDead) { sightStatus = "Player is dead"; return false; }
        bool chasing = state == State.Chase || state == State.Search || state == State.Windup
                       || state == State.Strike || state == State.Recover;
        float range = chasing ? sightRange * 1.5f : sightRange;      // easier to keep track of than to spot
        // while underground it "looks" from the spot it will rise at
        Vector3 from = state == State.Hidden || state == State.Rising ? home : transform.position;
        Vector3 flat = player.position - from; flat.y = 0f;
        float dist = flat.magnitude;
        if (dist > range) { sightStatus = $"Player too far: {dist:0.0} m (Sight Range {range:0.#} m)"; return false; }
        float dy = player.position.y - from.y;
        if (Mathf.Abs(dy) > 6f) { sightStatus = $"Player is {dy:0.0} m above/below it (more than 6 m)"; return false; }

        Vector3 eye = from + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * 0.3f;
        Vector3 d = target - eye;
        int n = Physics.RaycastNonAlloc(eye, d.normalized, hits, d.magnitude, sightBlockers, QueryTriggerInteraction.Ignore);
        Collider blocker = null;
        float nearest = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var t = hits[i].collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(player)) continue;
            // other enemies don't block its view (only walls and scenery do)
            if (t.GetComponentInParent<Rockling>() || t.GetComponentInParent<EnemyAI>() || t.GetComponentInParent<CinderWarden>()) continue;
            if (hits[i].distance < nearest) { nearest = hits[i].distance; blocker = hits[i].collider; }
        }
        Debug.DrawLine(eye, blocker ? eye + d.normalized * nearest : target, blocker ? Color.red : Color.green);
        if (blocker) { sightStatus = $"View blocked by '{blocker.name}' ({dist:0.0} m away)"; return false; }
        sightStatus = $"Sees the player ({dist:0.0} m)";
        return true;
    }

    // Small correction only: if there's an upward-facing floor within Max Floor Snap of its feet, sit on it.
    // Never moves it further than that, so a missing/odd floor can't send it out of sight.
    void SnapToFloor()
    {
        Vector3 from = transform.position + Vector3.up * maxFloorSnap;
        int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, maxFloorSnap * 2f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var t = hits[i].collider.transform;
            if (t.IsChildOf(transform) || (player && t.IsChildOf(player))) continue;
            if (hits[i].normal.y < 0.5f) continue;                        // walls / undersides don't count
            if (hits[i].distance < best) best = hits[i].distance;
        }
        if (best < float.MaxValue) transform.position = from + Vector3.down * best;
        home = transform.position;
    }

    void Spot()
    {
        bool fromSleep = state == State.Dormant || state == State.Return;
        state = State.Chase;
        if (fromSleep)
        {
            float t = Time.time + firstAttackDelay;
            nextPunch = Mathf.Max(nextPunch, t); nextRocks = Mathf.Max(nextRocks, t); nextQuake = Mathf.Max(nextQuake, t);
            if (bar) bar.SetEngaged(true);
            onSpotPlayer?.Invoke();
        }
    }

    void GiveUp()
    {
        tooCloseTimer = 0f;
        onLosePlayer?.Invoke();
        if (bar) bar.SetEngaged(false, 1f);
        state = returnHome ? State.Return : State.Dormant;
    }

    // ===================================================================== choosing an attack
    bool TryStartAttack()
    {
        float d = FlatDistance(player.position);
        float now = Time.time;
        if (now < nextAnyAttack) return false;                      // resting between attacks

        // 1. Earthquake: after a strong hit, or if the player has been hugging it too long
        bool quakeReady = earthquake.enabled && now >= nextQuake;
        bool strongReact = strongHitPending && earthquake.enabled && now >= nextQuake - earthquake.cooldown / Frequency + 2f;
        if (strongReact || (quakeReady && tooCloseTimer >= earthquake.tooCloseSeconds))
        {
            strongHitPending = false;
            Begin(Kind.Quake);
            return true;
        }

        // 2. Punch when close
        if (punch.enabled && now >= nextPunch && d <= punch.range) { Begin(Kind.Punch); return true; }

        // 3. Rocks when the player keeps away (needs to see them)
        if (rockThrow.enabled && canSeePlayer && now >= nextRocks && d >= rockThrow.minRange && d <= rockThrow.maxRange)
        {
            Begin(Kind.Rocks);
            return true;
        }
        return false;
    }

    void Begin(Kind kind)
    {
        current = kind;
        state = State.Windup;
        locked = false;
        hitDone = false;
        telegraph = AttackTelegraph.CreateDefault();

        switch (kind)
        {
            case Kind.Punch:
                arm = 1 - arm;                                   // alternate fists
                timer = punch.windup / AttackSpeedNow;
                telegraph.Show(EnemyAI.AttackShape.Rectangle, 0f, punch.zoneSize, timer);
                rig.SetPose(CinderWardenRig.Pose.LightWindup, arm);
                break;
            case Kind.Rocks:
                timer = rockThrow.windup / AttackSpeedNow;
                telegraph.Show(EnemyAI.AttackShape.Rectangle, 0f, new Vector2(rockThrow.rockSize * 2f + 0.6f, rockThrow.maxRange), timer);
                rig.SetPose(CinderWardenRig.Pose.RangedCharge);
                break;
            case Kind.Quake:
                timer = earthquake.windup / AttackSpeedNow;
                telegraph.Show(EnemyAI.AttackShape.Circle, earthquake.radius, Vector2.zero, timer);
                rig.SetPose(CinderWardenRig.Pose.HeavyWindup);
                break;
        }
        UpdateZone();
    }

    // ===================================================================== attacking
    void UpdateWindup(float dt)
    {
        float total = (current == Kind.Punch ? punch.windup : current == Kind.Rocks ? rockThrow.windup : earthquake.windup) / AttackSpeedNow;
        float track = current == Kind.Punch ? punch.trackFraction : 1f;

        timer -= dt;
        if (!locked)
        {
            Face(player.position, dt);
            UpdateZone();
            if (total - timer >= total * track) locked = true;     // stops turning: now it can be dodged
        }
        if (timer > 0f) return;

        // ---- release
        state = State.Strike;
        ClearTelegraph();
        switch (current)
        {
            case Kind.Punch:
                rig.SetPose(CinderWardenRig.Pose.LightStrike, arm);
                timer = 0.25f / AttackSpeedNow;
                nextPunch = Time.time + punch.cooldown / Frequency;
                break;
            case Kind.Rocks:
                shotsFired = 0;
                shotTimer = 0f;
                timer = (rockThrow.timeBetweenShots * rockThrow.shots + 0.2f) / AttackSpeedNow;
                nextRocks = Time.time + rockThrow.cooldown / Frequency;
                break;
            case Kind.Quake:
                rig.SetPose(CinderWardenRig.Pose.HeavyStrike);
                timer = 0.4f / AttackSpeedNow;
                nextQuake = Time.time + earthquake.cooldown / Frequency;
                tooCloseTimer = 0f;
                break;
        }
    }

    void UpdateStrike(float dt)
    {
        timer -= dt;

        switch (current)
        {
            case Kind.Rocks:
                // stands still, keeps facing you, throws one rock at a time
                Face(player.position, dt);
                shotTimer -= dt;
                if (shotsFired < rockThrow.shots && shotTimer <= 0f)
                {
                    arm = 1 - arm;
                    rig.SetPose(CinderWardenRig.Pose.Throw, arm);
                    ThrowRock();
                    shotsFired++;
                    shotTimer = rockThrow.timeBetweenShots / AttackSpeedNow;
                }
                break;

            case Kind.Punch:
                if (!hitDone && timer <= 0.17f / AttackSpeedNow)     // lands as the fist arrives
                {
                    hitDone = true;
                    if (PlayerInPunchZone()) HitPlayer(punch.damage, punch.knockback);
                }
                break;

            case Kind.Quake:
                if (!hitDone && timer <= 0.3f / AttackSpeedNow)
                {
                    hitDone = true;
                    Quake();
                }
                break;
        }

        if (timer > 0f) return;
        state = State.Recover;
        timer = (current == Kind.Punch ? punch.recovery : current == Kind.Rocks ? rockThrow.recovery : earthquake.recovery) / AttackSpeedNow;
        rig.SetPose(CinderWardenRig.Pose.Idle);
    }

    void ThrowRock()
    {
        var a = rockThrow;
        Transform fist = rig.Fist(arm);
        Vector3 from = (fist ? fist.position : transform.position + Vector3.up * 2.5f) + transform.forward * 0.6f;

        Vector3 target = player.position + Vector3.up * 0.2f;
        if (playerRb && a.aimAhead > 0f)
        {
            float flight = Vector3.Distance(from, target) / a.rockSpeed;
            Vector3 v = playerRb.linearVelocity; v.y = 0f;
            target += v * flight * a.aimAhead;
        }
        RockProjectile.Throw(from, (target - from).normalized * a.rockSpeed, 0f, a.damage, a.knockback,
                             a.rockSize, 4f, gameObject, rockLook);
    }

    void Quake()
    {
        var q = earthquake;
        Vector3 c = transform.position;
        ShockwaveRing.Spawn(c, q.radius, q.ringColor, 0.55f);
        CameraShake.Shake(q.cameraShake, q.shakeSeconds);

        Vector3 d = player.position - c;
        float dy = d.y; d.y = 0f;
        if (d.magnitude > q.radius + 0.5f || Mathf.Abs(dy) > 4f) return;
        if (q.jumpToDodge && !PlayerGrounded()) return;          // jumped over the shockwave

        PlayerDefense.BreakShieldOf(player.gameObject);          // a raised shield shatters instantly
        HitPlayer(q.damage, q.knockback);
        if (q.stunSeconds > 0f) PlayerStun.On(player.gameObject).Stun(q.stunSeconds);
    }

    bool PlayerGrounded() =>
        Physics.Raycast(player.position, Vector3.down, playerHalfHeight + 0.35f, ~0, QueryTriggerInteraction.Ignore);

    void UpdateZone()
    {
        zoneRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        Vector3 fwd = zoneRot * Vector3.forward;
        zoneCenter = current switch
        {
            Kind.Punch => transform.position + fwd * (punch.zoneOffset + punch.zoneSize.y * 0.5f),
            Kind.Rocks => transform.position + fwd * (bodyRadius + rockThrow.maxRange * 0.5f),
            _ => transform.position,                              // earthquake: centred on itself
        };
        zoneCenter.y = transform.position.y;
        if (telegraph) telegraph.SetPose(zoneCenter, zoneRot);
    }

    bool PlayerInPunchZone()
    {
        Vector3 p = player.position;
        if (Mathf.Abs(p.y - transform.position.y) > 3.5f) return false;
        const float playerRadius = 0.5f;
        Vector3 local = Quaternion.Inverse(zoneRot) * (p - zoneCenter);
        return Mathf.Abs(local.x) <= punch.zoneSize.x * 0.5f + playerRadius && Mathf.Abs(local.z) <= punch.zoneSize.y * 0.5f + playerRadius;
    }

    void HitPlayer(float damage, float knockback)
    {
        Vector3 push = player.position - transform.position; push.y = 0f;
        push = push.sqrMagnitude > 0.001f ? push.normalized : transform.forward;
        bool landed = !playerHealth || playerHealth.TakeHit(new HitInfo
            { damage = damage, knockback = push * knockback, point = player.position, source = gameObject });
        if (landed && playerRb && knockback > 0f)
            playerRb.AddForce(push * knockback + Vector3.up * knockback * 0.3f, ForceMode.VelocityChange);
    }

    // ===================================================================== moving
    void Face(Vector3 target, float dt)
    {
        Vector3 d = target - transform.position; d.y = 0f;
        if (d.sqrMagnitude < 0.01f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), turnSpeed * Speed * dt);
    }

    void Approach(Vector3 target, float stopDistance, float dt)
    {
        float dist = FlatDistance(target);
        if (dist <= stopDistance) return;
        Vector3 dir = target - transform.position; dir.y = 0f; dir.Normalize();
        transform.position += Slide(dir, Mathf.Min(moveSpeed * Speed * dt, dist - stopDistance));
    }

    // moves up to "step" along dir, sliding along walls instead of passing through them
    Vector3 Slide(Vector3 dir, float step)
    {
        if (!Blocked(dir, step, out float free, out Vector3 normal)) return dir * step;
        Vector3 result = dir * Mathf.Max(0f, free - 0.02f);
        Vector3 along = Vector3.ProjectOnPlane(dir, normal); along.y = 0f;
        float rest = (step - free) * along.magnitude;
        if (along.sqrMagnitude > 0.0001f && !Blocked(along.normalized, rest, out _, out _))
            result += along.normalized * rest;
        return result;
    }

    bool Blocked(Vector3 dir, float dist, out float free, out Vector3 normal)
    {
        free = dist; normal = Vector3.zero;
        Vector3 origin = transform.position + Vector3.up * (bodyRadius + 0.4f);
        int n = Physics.SphereCastNonAlloc(origin, bodyRadius * 0.9f, dir, hits, dist + 0.05f, ~0, QueryTriggerInteraction.Ignore);
        bool any = false;
        for (int i = 0; i < n; i++)
        {
            var c = hits[i].collider;
            if (c.transform.IsChildOf(transform) || (player && c.transform.IsChildOf(player))) continue;
            if (hits[i].distance <= 0f) continue;
            if (hits[i].distance < free) { free = hits[i].distance; normal = hits[i].normal; any = true; }
        }
        return any;
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position; d.y = 0f;
        return d.magnitude;
    }

    // ===================================================================== reactions
    float stunnedUntil;

    /// <summary>Frozen in place for this many seconds (e.g. the player's ultimate). Cancels its attack.</summary>
    public void Stun(float seconds)
    {
        if (state == State.Dead || state == State.Hidden || state == State.Rising || seconds <= 0f) return;
        stunnedUntil = Mathf.Max(stunnedUntil, Time.time + seconds);
        ClearTelegraph();
        rig.SetPose(CinderWardenRig.Pose.Idle);
        if (state == State.Windup || state == State.Strike || state == State.Recover) state = State.Chase;
    }

    void OnDamaged(HitInfo hit)
    {
        if (hit.noFlinch && !Health.IsDead) return;      // burning: hurts, but doesn't count as a hit to react to
        rig.Flinch();
        if (player) { lastSeen = player.position; lastSeenTime = Time.time; }
        if (state == State.Dormant || state == State.Search || state == State.Return) Spot();   // hit = it knows where you are

        if (earthquake.strongHitDamage > 0f && hit.damage >= earthquake.strongHitDamage) strongHitPending = true;

        if (!IsEnraged && enrageBelow > 0f && Health.Normalized <= enrageBelow && !Health.IsDead)
        {
            IsEnraged = true;
            PlaceholderSparkle.Spawn(transform.position + Vector3.up * 2.5f, new Vector3(2.5f, 3f, 2.5f),
                                     new Color(1f, 0.3f, 0.05f), new Color(1f, 0.8f, 0.3f), 150);
            onEnraged?.Invoke();
        }
    }

    /// <summary>Call this from a player's strong/charged attack to make the Warden answer with an earthquake.</summary>
    public void ReactToStrongAttack() => strongHitPending = true;

    void OnDied(Health _)
    {
        state = State.Dead;
        ClearTelegraph();
        rig.SetPose(CinderWardenRig.Pose.Dead);
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        MiniMap.Tracked.Remove(transform);
        deadTime = Time.time;
        deathPos = transform.position;
        PlaceholderSparkle.Spawn(transform.position + Vector3.up * 2f, new Vector3(3f, 3.5f, 3f),
                                 new Color(1f, 0.5f, 0.1f), Color.white, 160);
        if (bar) bar.SetEngaged(false, 1.5f);

        OpenGates();
        if (dropHeart)
        {
            var heart = HeartContainerPickup.Drop(deathPos, heartImage);
            heart.appearDelay = heartDropDelay;
        }
        if (fillsUltimate) PlayerUltimate.GiveFull();
        if (crystalDrops > 0) LootCrystal.Roll(deathPos, 1f, crystalDrops);
        onDefeated?.Invoke();
    }

    void OpenGates()
    {
        if (!openGatesOnDeath) return;
        var list = new List<GameObject>(gatesToOpen.FindAll(g => g));
        if (list.Count == 0)
        {
            var g = GameObject.Find("Gate_BossEntrance");
            if (g) list.Add(g);
            else Debug.LogWarning("[Cinder Warden] No gate to open: drag one into Gates To Open (looked for Gate_BossEntrance).", this);
        }
        foreach (var g in list)
        {
            if (g.TryGetComponent(out KeyLockedGate keyGate)) { keyGate.Open(); continue; }   // opens without a key
            var sealedGate = g.GetComponent<SealedGate>();
            if (!sealedGate) sealedGate = g.AddComponent<SealedGate>();
            sealedGate.Open();
        }
    }

    void Sink()
    {
        float t = (Time.time - deadTime - 1f) / sinkTime;       // 1 s to collapse, then sink
        if (t <= 0f) return;
        transform.position = deathPos + Vector3.down * sinkDepth * Mathf.SmoothStep(0f, 1f, t);
        if (t >= 1f) gameObject.SetActive(false);
    }

    void ClearTelegraph()
    {
        if (telegraph) Destroy(telegraph.gameObject);
        telegraph = null;
    }

    // ===================================================================== model check / repair
    // Makes sure there is exactly one model, standing upright on the Warden's feet. If the model was moved, tipped
    // over or duplicated in the editor, it's fixed for this play session and a warning explains the permanent fix.
    void CheckModel()
    {
        var models = new System.Collections.Generic.List<Transform>();
        foreach (Transform c in transform)
            if (c.name.StartsWith("Model") && c.GetComponentInChildren<Renderer>(true)) models.Add(c);
        if (models.Count == 0) return;

        Transform model = rig && rig.model && models.Contains(rig.model) ? rig.model : models[0];
        if (models.Count > 1)
        {
            foreach (var m in models) if (m != model) m.gameObject.SetActive(false);
            Debug.LogWarning($"[Cinder Warden] '{name}' has {models.Count} models under it; using '{model.name}' and hiding the rest. " +
                             "Delete the extra ones (or right-click Cinder Warden > Rebuild Model).", this);
        }
        if (rig) rig.model = model;

        if (!ModelLooksWrong(model)) return;
        AlignWardenModel(transform, model);
        Debug.LogWarning($"[Cinder Warden] '{name}': its model was moved/tipped away from the Warden, so it was put back for this play. " +
                         "To fix it for good: right-click the Cinder Warden component > Rebuild Model.", this);
    }

#if UNITY_EDITOR
    /// <summary>
    /// Editor: the same check Start() does at play time, but applied to the scene so it's saved (used by Tools > Web
    /// Build before building). Stands the Warden upright and puts a moved/tipped model back. True if anything changed.
    /// </summary>
    public bool FixModelInScene()
    {
        bool changed = false;
        var upright = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        if (Quaternion.Angle(transform.rotation, upright) > 0.01f)
        {
            UnityEditor.Undo.RecordObject(transform, "Fix Cinder Warden");
            transform.rotation = upright;
            changed = true;
        }

        var models = new System.Collections.Generic.List<Transform>();
        foreach (Transform c in transform)
            if (c.name.StartsWith("Model") && c.GetComponentInChildren<Renderer>(true)) models.Add(c);
        if (models.Count == 0) return changed;
        var r = GetComponent<CinderWardenRig>();
        Transform model = r && r.model && models.Contains(r.model) ? r.model : models[0];

        if (ModelLooksWrong(model))
        {
            UnityEditor.Undo.RecordObject(model, "Fix Cinder Warden");
            AlignWardenModel(transform, model);
            changed = true;
        }
        return changed;
    }
#endif

    bool ModelLooksWrong(Transform model)
    {
        Bounds b = ModelBoundsOf(model);
        Vector3 off = b.center - transform.position; off.y = 0f;
        if (off.magnitude > 2.5f) return true;                                     // not on the Warden
        if (b.min.y < transform.position.y - 0.6f || b.min.y > transform.position.y + 1.5f) return true;   // sunk / floating
        Transform head = WardenPart(model, "Head"), keel = WardenPart(model, "Keel");
        if (head && keel && Vector3.Angle(head.position - keel.position, Vector3.up) > 25f) return true;   // tipped over
        return false;
    }

    /// <summary>Stands the model up (head above keel), faces it forward (core in front), centres it and sets it on the floor.</summary>
    static void AlignWardenModel(Transform root, Transform model)
    {
        Transform head = WardenPart(model, "Head"), keel = WardenPart(model, "Keel");
        Transform core = WardenPart(model, "Core"), ring = WardenPart(model, "FurnaceRing"), body = WardenPart(model, "Body");
        Vector3 pivot = root.position;

        if (head && keel)
        {
            Vector3 up = head.position - keel.position;
            if (up.sqrMagnitude > 0.0001f) model.rotation = Quaternion.FromToRotation(up, root.up) * model.rotation;
        }
        if (core && ring)
        {
            Vector3 f = Vector3.ProjectOnPlane(core.position - ring.position, root.up);
            if (f.sqrMagnitude > 0.0001f)
                model.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(f, root.forward, root.up), root.up) * model.rotation;
        }

        Bounds b = ModelBoundsOf(model);
        if (b.size.y > 20f || b.size.y < 1f) { model.localScale *= 4.4f / Mathf.Max(b.size.y, 0.001f); b = ModelBoundsOf(model); }

        Vector3 c = body ? body.position : b.center;
        model.position -= new Vector3(c.x - pivot.x, 0f, c.z - pivot.z);
        b = ModelBoundsOf(model);
        model.position += Vector3.up * (pivot.y + 0.25f - b.min.y);
    }

    static Bounds ModelBoundsOf(Transform model)
    {
        var rs = model.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(model.position, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) if (!(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
        return b;
    }

    static Transform WardenPart(Transform root, string n)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == n) return t;
        return null;
    }

    // ===================================================================== testing / gizmos
    [ContextMenu("Test: Take 10% Damage")]
    void TestDamage()
    {
        if (!Application.isPlaying) { Debug.Log("Press Play first."); return; }
        Health.TakeHit(new HitInfo { damage = Health.Max * 0.1f, source = gameObject });
    }

    [ContextMenu("Test: Strong Hit (triggers Earthquake)")]
    void TestStrongHit()
    {
        if (!Application.isPlaying) { Debug.Log("Press Play first."); return; }
        Health.TakeHit(new HitInfo { damage = Mathf.Max(earthquake.strongHitDamage, 1f), source = gameObject });
    }

    [ContextMenu("Move To SPAWN_MiniBoss")]
    void MoveToSpawn()
    {
        var spawn = GameObject.Find("SPAWN_MiniBoss");
        if (!spawn) { Debug.LogWarning("No object named SPAWN_MiniBoss in the scene."); return; }
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(transform, "Move To Spawn");
#endif
        transform.position = spawn.transform.position;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 p = transform.position;
        Gizmos.color = Color.yellow;                                   // sight
        Gizmos.DrawWireSphere(p, sightRange);
        Gizmos.DrawLine(p, p + Vector3.up * eyeHeight);
        Gizmos.color = new Color(1f, 0.3f, 0.2f);                      // punch
        Gizmos.DrawWireSphere(p, punch.range);
        Gizmos.color = new Color(1f, 0.6f, 0.1f);                      // rocks
        Gizmos.DrawWireSphere(p, rockThrow.minRange);
        Gizmos.DrawWireSphere(p, rockThrow.maxRange);
        Gizmos.color = new Color(0.6f, 0.35f, 0.1f);                   // earthquake ring
        Gizmos.DrawWireSphere(p, earthquake.radius);
    }
}
