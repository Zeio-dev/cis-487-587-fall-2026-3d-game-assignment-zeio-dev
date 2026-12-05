using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Rockling: weak fodder enemy. Little rock critters that waddle up to the player and headbutt.
/// BEHAVIOUR (a simple loop)
///   1. Walk up to the player (smoothly speeds up / slows down - no stop-start jitter).
///   2. At close range, throw out a quick ROUND of headbutts (Attacks Per Round), each one a short rear-back
///      (small red strip shows the charge) then a lunge. Step aside during the rear-back to dodge.
///   3. STOP and rest for a moment (Rest After Round) - your opening to hit back.
///   4. Repeat.
/// Spotting you wakes up Rocklings nearby (Alert Radius), only a couple attack at once (Max Attackers At Once),
/// a hit knocks it back and cancels its round, and if it loses sight of you it waddles home.
/// Add Component > Enemies > Rockling on an empty GameObject: it sets itself up (model, health bar, etc.).
/// </summary>
[RequireComponent(typeof(Health), typeof(RocklingRig))]
[AddComponentMenu("Enemies/Rockling")]
public partial class Rockling : MonoBehaviour, IStunnable
{
    public enum State { Idle, Notice, Chase, Windup, Headbutt, Between, Rest, Stagger, Return, Dead, Rising }

    [Header("Model")]
    [Tooltip("The 3D model. Empty = Rockling.fbx in Assets/_Game/Enemies/Rockling. Used when the component is added " +
             "(or right-click > Set Up Model + Parts).")]
    public GameObject modelAsset;
    [Tooltip("Model size. 1 = 0.6 m tall like in Blender. Applied by Set Up Model + Parts.")]
    [Range(0.5f, 4f)] public float size = 1.6f;

    [Header("Stats")]
    public string displayName = "Rockling";
    [Tooltip("Max HP. Also sets the Health component.")]
    [Min(1f)] public float maxHealth = 30f;

    [Header("Senses")]
    [Min(0f)] public float sightRange = 10f;
    [Tooltip("Height of its eyes above its feet.")]
    [Min(0f)] public float eyeHeight = 0.6f;
    [Tooltip("What blocks its view. Everything by default; Rocklings and the player are ignored.")]
    public LayerMask sightBlockers = ~0;
    [Tooltip("Seconds without seeing the player before it gives up and goes home.")]
    [Min(0f)] public float loseSightTime = 3f;
    [Tooltip("When it spots the player, Rocklings within this distance join in.")]
    [Min(0f)] public float alertRadius = 7f;
    public bool returnHome = true;

    [Header("Movement")]
    [Tooltip("Walking speed (m/s). They're heavy little rocks: slow and steady.")]
    [Min(0f)] public float moveSpeed = 1.8f;
    [Tooltip("How quickly it gets up to speed / slows down (m/s per second). Lower = heavier, higher = snappier.")]
    [Min(1f)] public float acceleration = 6f;
    [Tooltip("How quickly it turns to face where it's going (higher = snappier).")]
    [Min(1f)] public float turnSharpness = 6f;
    [Tooltip("Rocklings keep this far apart while walking over (not once they're close to you).")]
    [Min(0f)] public float keepApart = 1.2f;
    [Tooltip("When it spots you it stops and stares for this long before walking over (seconds).")]
    [Min(0f)] public float noticeTime = 0.6f;

    [Header("Attack pattern")]
    [Tooltip("Starts attacking when the player is this close.")]
    [Min(0.3f)] public float attackRange = 2f;
    [Tooltip("Headbutts thrown in a row before it stops to rest.")]
    [Range(1, 6)] public int attacksPerRound = 3;
    [Tooltip("Pause between headbutts in the same round (seconds).")]
    [Min(0f)] public float timeBetweenAttacks = 0.15f;
    [Tooltip("Seconds it stands still after a round before walking in again.")]
    [Min(0f)] public float restAfterRound = 1.4f;

    [Header("Headbutt")]
    [Tooltip("Seconds it rears back before the first headbutt of a round (the warning).")]
    [Min(0.05f)] public float windup = 0.5f;
    [Tooltip("Rear-back time for the follow-up headbutts, compared with the first (0.6 = 60% as long).")]
    [Range(0.2f, 1f)] public float followUpWindup = 0.6f;
    [Tooltip("Part of the rear-back it keeps turning to follow you.")]
    [Range(0f, 1f)] public float trackFraction = 0.6f;
    [Tooltip("How far it lunges.")]
    [Min(0f)] public float lungeDistance = 1.6f;
    [Tooltip("Seconds the lunge takes.")]
    [Min(0.05f)] public float lungeTime = 0.28f;
    [Tooltip("How close to its head the player must be to get hit.")]
    [Min(0.1f)] public float hitRadius = 0.7f;
    [Min(0f)] public float damage = 5f;
    [Min(0f)] public float knockback = 4f;
    [Tooltip("Show a small red strip on the floor during the rear-back.")]
    public bool showWarning = true;

    [Header("Attack speed & frequency")]
    [Tooltip("How fast the headbutts happen (rear-back, lunge, pauses). 2 = twice as fast.")]
    [Range(0.25f, 3f)] public float attackSpeed = 1f;
    [Tooltip("How often it attacks (shortens the rest between rounds). 2 = twice as often.")]
    [Range(0.25f, 3f)] public float attackFrequency = 1f;
    [Tooltip("Shared by all Rocklings: how many can be attacking at the same time.")]
    [Range(1, 10)] public int maxAttackersAtOnce = 2;

    [Header("Getting hit")]
    [Tooltip("Seconds it's stunned after being hit (cancels its round).")]
    [Min(0f)] public float staggerTime = 0.35f;
    [Tooltip("How far hits push it (1 = full knockback, 0 = none).")]
    [Range(0f, 2f)] public float knockbackTaken = 1f;

    [Header("Death")]
    [Tooltip("Seconds lying on its side before it sinks away.")]
    [Min(0f)] public float corpseTime = 1.2f;
    [Min(0.1f)] public float sinkTime = 1f;

    [Header("Entrance: rise out of the floor (same as the Cinder Warden)")]
    [Tooltip("Start hidden under the floor and slide up when the game starts. " +
             "Enemy Spawner always makes its Rocklings rise, whatever this is set to.")]
    public bool riseFromFloorOnStart = false;
    [Tooltip("Extra distance below the floor it starts, so no part pokes out.")]
    [Min(0f)] public float riseExtraDepth = 0.3f;
    [Tooltip("Seconds the rise takes.")]
    [Min(0.1f)] public float riseTime = 1f;
    [Tooltip("Speed over the rise (ease-in / ease-out, like the gate and the Cinder Warden).")]
    public AnimationCurve riseCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Smoke and rock chunks bursting out of the ground.")]
    public bool riseSmokeAndRocks = true;
    [Min(0.1f)] public float riseBurstRadius = 0.8f;
    [Range(0, 40)] public int riseRockCount = 8;
    [Tooltip("Camera shake while it rises (0 = none).")]
    [Range(0f, 1f)] public float riseShake = 0.12f;

    [Header("Rewards")]
    [Tooltip("Ultimate gauge the player gains for defeating it.")]
    [Min(0f)] public float ultimateReward = 5f;
    [Tooltip("Chance (0-1) it drops a crystal (red = health, blue = magic).")]
    [Range(0f, 1f)] public float crystalDropChance = 0.35f;

    [Header("Events")]
    public UnityEvent onSpotPlayer;
    public UnityEvent onDefeated;

    [Header("Live readout (while playing)")]
    [SerializeField] State state = State.Idle;
    [SerializeField] bool canSeePlayer;
    [SerializeField] string sightStatus = "";

    /// <summary>Every active Rockling (used for alerting, spacing and the mini map).</summary>
    public static readonly List<Rockling> All = new List<Rockling>();
    static int attackersNow;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); attackersNow = 0; }

    public State CurrentState => state;
    public Health Health { get; private set; }

    RocklingRig rig;
    EnemyHealthBar bar;
    Transform player;
    Health playerHealth;
    Rigidbody playerRb;
    Vector3 home, lastSeen, lungeDir, knockVel, velocity;
    Quaternion homeRot;
    float lastSeenTime, timer, windupTotal, deadTime, bodyRadius = 0.45f;
    int attacksLeft;
    bool holdingSlot, hitDone, locked, walking, crumbled;
    AttackTelegraph telegraph;
    readonly RaycastHit[] hits = new RaycastHit[16];

    float AtkSpeed => Mathf.Max(0.05f, attackSpeed);
    float Freq => Mathf.Max(0.05f, attackFrequency);

    // ===================================================================== lifecycle
    private void Awake()
    {
        Health = GetComponent<Health>();
        Health.SetMaxHealth(maxHealth);
        rig = GetComponent<RocklingRig>();
        bar = GetComponent<EnemyHealthBar>();
        if (TryGetComponent(out CapsuleCollider cap)) bodyRadius = cap.radius * transform.lossyScale.x;
        if (TryGetComponent(out Rigidbody body))
        {
            body.isKinematic = true;                       // moved by script, never by physics
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezeAll;
        }
    }

    private void OnValidate()
    {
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
        if (!All.Contains(this)) All.Add(this);
    }

    private void OnDisable()
    {
        if (Health) { Health.Damaged -= OnDamaged; Health.Died -= OnDied; }
        All.Remove(this);
        ReleaseSlot();
        ClearTelegraph();
    }

    private void Start()
    {
        var p = HudUtil.FindPlayer();
        if (p) { player = p.transform; playerRb = p.GetComponent<Rigidbody>(); }
        else sightStatus = "Can't find the player - tag it 'Player'";
        if (bar) bar.displayName = displayName;
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        home = transform.position;
        homeRot = transform.rotation;
        started = true;
        if (riseFromFloorOnStart || riseRequested) BeginRise();
    }

    // ===================================================================== rising out of the floor
    bool riseRequested, alertAfterRise, started;
    float riseStart, riseDepth;

    /// <summary>Call right after spawning: it starts under the floor and rises up to where it was placed.</summary>
    public void RiseFromFloor()
    {
        if (state == State.Rising) return;
        if (!started) riseRequested = true;      // Start hasn't run yet: rise as soon as it does
        else BeginRise();
    }

    void BeginRise()
    {
        riseRequested = false;
        // same as the Warden / gate: sink by its full height + extra, so nothing pokes out
        float top = 0f;
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (!(r is ParticleSystemRenderer)) top = Mathf.Max(top, r.bounds.max.y - transform.position.y);
        riseDepth = (top > 0f ? top : 1f) + riseExtraDepth;

        home = transform.position;
        transform.position = home + Vector3.down * riseDepth;
        state = State.Rising;
        riseStart = Time.time;
        velocity = Vector3.zero;
        rig.SetPose(RocklingRig.Pose.Idle);
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;   // can't be hit underground

        if (riseSmokeAndRocks) GroundBurstEffect.Spawn(home, riseBurstRadius, riseTime + 0.3f, null, riseRockCount);
        if (riseShake > 0f) CameraShake.Shake(riseShake, riseTime);
    }

    void UpdateRise()
    {
        float t = Mathf.Clamp01((Time.time - riseStart) / riseTime);
        transform.position = home + Vector3.down * riseDepth * (1f - riseCurve.Evaluate(t));
        if (t < 1f) return;

        transform.position = home;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = true;
        state = State.Idle;
        if (alertAfterRise) { alertAfterRise = false; Spot(false); }
    }

    // ===================================================================== main loop
    private void Update()
    {
        float dt = Time.deltaTime;
        if (state == State.Dead) { UpdateDead(); return; }
        if (state == State.Rising) { UpdateRise(); rig.moveAmount = 0f; return; }
        if (!player) return;
        if (!playerHealth) playerHealth = player.GetComponent<Health>();

        canSeePlayer = LookForPlayer();
        if (canSeePlayer) { lastSeen = player.position; lastSeenTime = Time.time; }

        // knockback from hits slides it (along walls)
        if (knockVel.sqrMagnitude > 0.01f)
        {
            transform.position += Slide(knockVel.normalized, knockVel.magnitude * dt);
            knockVel = Vector3.MoveTowards(knockVel, Vector3.zero, 20f * dt);
        }

        switch (state)
        {
            case State.Idle:
                Steer(Vector3.zero, dt);
                if (canSeePlayer) Spot(true);
                break;

            case State.Notice:                      // stop, turn to stare at the player, then set off
                Steer(Vector3.zero, dt);
                TurnTo(player.position, dt);
                timer -= dt;
                if (timer <= 0f) state = State.Chase;
                break;

            case State.Chase: UpdateChase(dt); break;

            case State.Windup:
                Steer(Vector3.zero, dt);
                timer -= dt;
                if (!locked)
                {
                    TurnTo(player.position, dt);
                    UpdateTelegraph();
                    if (timer <= windupTotal * (1f - trackFraction)) locked = true;   // committed: dodge now
                }
                if (timer <= 0f) BeginHeadbutt();
                break;

            case State.Headbutt: UpdateHeadbutt(dt); break;

            case State.Between:                     // tiny pause, then the next headbutt of the round
                Steer(Vector3.zero, dt);
                TurnTo(player.position, dt);
                timer -= dt;
                if (timer <= 0f)
                {
                    Vector3 toPlayer = player.position - transform.position; toPlayer.y = 0f;
                    bool inFront = Vector3.Angle(transform.forward, toPlayer) < 70f;   // dodged behind it? end the round
                    if (attacksLeft > 0 && inFront && FlatDistance(player.position) <= attackRange * 1.6f) BeginWindup(false);
                    else BeginRest();
                }
                break;

            case State.Rest:                        // stands still for a moment: the player's opening
            case State.Stagger:
                Steer(Vector3.zero, dt);
                if (state == State.Rest) TurnTo(player.position, dt);
                timer -= dt;
                if (timer <= 0f) { state = State.Chase; rig.SetPose(RocklingRig.Pose.Idle); }
                break;

            case State.Return:
                if (canSeePlayer) { Spot(true); break; }
                Arrive(home, 0.1f, dt);
                if (FlatDistance(home) <= 0.15f && velocity.sqrMagnitude < 0.01f)
                {
                    state = State.Idle;
                    transform.rotation = homeRot;
                }
                break;
        }
        rig.moveAmount = moveSpeed > 0f ? velocity.magnitude / moveSpeed : 0f;
    }

    void UpdateChase(float dt)
    {
        if (playerHealth && playerHealth.IsDead) { Steer(Vector3.zero, dt); return; }
        if (!canSeePlayer && Time.time - lastSeenTime > loseSightTime) { GiveUp(); return; }

        float d = FlatDistance(player.position);
        if (canSeePlayer && d <= attackRange && TakeSlot())
        {
            attacksLeft = attacksPerRound;
            BeginWindup(true);
            return;
        }
        // walk in; stop a little inside attack range (waiting for a free attack slot)
        Arrive(canSeePlayer ? player.position : lastSeen, canSeePlayer ? attackRange * 0.8f : 0.3f, dt);
    }

    // ===================================================================== noticing the player
    bool LookForPlayer()
    {
        if (playerHealth && playerHealth.IsDead) { sightStatus = "Player is dead"; return false; }
        float range = state == State.Idle || state == State.Return ? sightRange : sightRange * 1.5f;
        float dist = FlatDistance(player.position);
        if (dist > range) { sightStatus = $"Player too far: {dist:0.0} m (Sight Range {range:0.#} m)"; return false; }
        float dy = player.position.y - transform.position.y;
        if (Mathf.Abs(dy) > 4f) { sightStatus = $"Player is {dy:0.0} m above/below it"; return false; }

        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * 0.3f;
        Vector3 v = target - eye;
        int n = Physics.RaycastNonAlloc(eye, v.normalized, hits, v.magnitude, sightBlockers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var t = hits[i].collider.transform;
            if (t.IsChildOf(player) || t.GetComponentInParent<Rockling>() || t.GetComponentInParent<CinderWarden>()) continue;
            sightStatus = $"View blocked by '{hits[i].collider.name}'";
            return false;
        }
        sightStatus = $"Sees the player ({dist:0.0} m)";
        return true;
    }

    void Spot(bool alertOthers)
    {
        if (state != State.Idle && state != State.Return) return;
        state = State.Notice;
        timer = noticeTime + Random.Range(0f, 0.4f);   // a little random so a group doesn't move in lockstep
        lastSeenTime = Time.time;
        if (player) lastSeen = player.position;
        if (bar) bar.SetEngaged(true);
        onSpotPlayer?.Invoke();

        if (!alertOthers) return;
        foreach (var r in All)
            if (r != this && r.state != State.Dead && (r.transform.position - transform.position).sqrMagnitude <= alertRadius * alertRadius)
                r.Spot(false);
    }

    /// <summary>Makes it notice the player right away (used by Enemy Spawner for freshly spawned Rocklings).</summary>
    public void Alert()
    {
        if (state == State.Rising || riseRequested) alertAfterRise = true;   // notices you once it's up
        else Spot(false);
    }

    void GiveUp()
    {
        state = returnHome ? State.Return : State.Idle;
        if (bar) bar.SetEngaged(false, 1f);
    }

    // ===================================================================== headbutt round
    void BeginWindup(bool first)
    {
        state = State.Windup;
        windupTotal = windup * (first ? 1f : followUpWindup) / AtkSpeed;
        timer = windupTotal;
        locked = false;
        rig.SetPose(RocklingRig.Pose.Windup);
        if (showWarning)
        {
            ClearTelegraph();
            telegraph = AttackTelegraph.CreateDefault();
            telegraph.Show(EnemyAI.AttackShape.Rectangle, 0f, new Vector2(hitRadius * 2f, lungeDistance + hitRadius), timer);
            UpdateTelegraph();
        }
    }

    void UpdateTelegraph()
    {
        if (!telegraph) return;
        Quaternion rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        Vector3 c = transform.position + rot * Vector3.forward * ((lungeDistance + hitRadius) * 0.5f + bodyRadius * 0.5f);
        c.y = transform.position.y;
        telegraph.SetPose(c, rot);
    }

    void BeginHeadbutt()
    {
        ClearTelegraph();
        state = State.Headbutt;
        timer = 0f;
        hitDone = false;
        velocity = Vector3.zero;
        lungeDir = transform.forward; lungeDir.y = 0f; lungeDir.Normalize();

        // charge straight ahead, but stop at the player instead of running past them
        lungeLength = lungeDistance;
        Vector3 to = player.position - transform.position; to.y = 0f;
        float ahead = Vector3.Dot(to, lungeDir);
        float side = (to - lungeDir * ahead).magnitude;
        if (ahead > 0f && side < hitRadius + 0.6f)
            lungeLength = Mathf.Clamp(ahead - (bodyRadius + 0.35f), 0.15f, lungeDistance);
        rig.SetPose(RocklingRig.Pose.Headbutt);
    }

    float lungeLength;

    void UpdateHeadbutt(float dt)
    {
        float total = lungeTime / AtkSpeed;
        float before = Mathf.Clamp01(timer / total);
        timer += dt;
        float after = Mathf.Clamp01(timer / total);
        float step = (Ease(after) - Ease(before)) * lungeLength;      // fast start, slows into the hit
        transform.position += Slide(lungeDir, step);

        if (!hitDone && PlayerNearHead()) { hitDone = true; HitPlayer(); }
        if (after < 1f) return;

        attacksLeft--;
        state = State.Between;
        timer = timeBetweenAttacks / AtkSpeed;
        rig.SetPose(RocklingRig.Pose.Recover);
    }

    void BeginRest()
    {
        state = State.Rest;
        timer = restAfterRound / Freq;
        rig.SetPose(RocklingRig.Pose.Idle);
        ReleaseSlot();
    }

    static float Ease(float t) => 1f - (1f - t) * (1f - t);

    bool PlayerNearHead()
    {
        Vector3 d = player.position - rig.HeadPosition;
        float dy = Mathf.Abs(player.position.y - transform.position.y);
        d.y = 0f;
        return dy < 2f && d.magnitude <= hitRadius + 0.45f;
    }

    void HitPlayer()
    {
        bool landed = !playerHealth || playerHealth.TakeHit(new HitInfo
            { damage = damage, knockback = lungeDir * knockback, point = rig.HeadPosition, source = gameObject });
        if (landed && playerRb && knockback > 0f)
            playerRb.AddForce(lungeDir * knockback + Vector3.up * knockback * 0.25f, ForceMode.VelocityChange);
        if (landed)
            PlaceholderSparkle.Spawn(rig.HeadPosition, Vector3.one * 0.3f, new Color(0.6f, 0.55f, 0.5f), Color.white, 12);
    }

    bool TakeSlot()
    {
        if (holdingSlot) return true;
        if (attackersNow >= maxAttackersAtOnce) return false;
        attackersNow++;
        holdingSlot = true;
        return true;
    }

    void ReleaseSlot()
    {
        if (!holdingSlot) return;
        holdingSlot = false;
        attackersNow = Mathf.Max(0, attackersNow - 1);
    }

    // ===================================================================== smooth movement
    // Walk toward a point and ease to a stop at stopDistance. Hysteresis: once stopped it only sets off again
    // when the target is clearly further away, so it doesn't twitch between walking and standing.
    void Arrive(Vector3 target, float stopDistance, float dt)
    {
        Vector3 to = target - transform.position; to.y = 0f;
        float dist = to.magnitude;
        float startAgain = stopDistance + 0.5f;
        if (walking && dist <= stopDistance) walking = false;
        else if (!walking && dist > startAgain) walking = true;

        Vector3 dir = walking && dist > 0.001f ? to / dist : Vector3.zero;
        // slow down over the last metre and a half instead of stopping dead
        float speed = walking ? moveSpeed * Mathf.Clamp01((dist - stopDistance) / 1.5f + 0.2f) : 0f;

        // close in: no sideways spreading (that's what made them sweep around the player).
        // If another Rockling is already right in front, wait behind it instead.
        bool close = dist < stopDistance + 3f;
        if (close && walking && FriendInFront(dir)) speed = 0f;
        Steer(dir * speed, dt, spread: !close);

        // like the mini boss: always face straight at what it's walking to
        TurnTo(target, dt);
    }

    // accelerate toward a desired velocity, then move. Spacing from other Rocklings only applies while it's
    // actually walking somewhere (and is only a slight sideways lean), so a standing Rockling never drifts.
    bool FriendInFront(Vector3 dir)
    {
        foreach (var r in All)
        {
            if (r == this || r.state == State.Dead) continue;
            Vector3 to = r.transform.position - transform.position; to.y = 0f;
            float ahead = Vector3.Dot(to, dir);
            if (ahead > 0f && ahead < keepApart && (to - dir * ahead).magnitude < keepApart * 0.6f) return true;
        }
        return false;
    }

    void Steer(Vector3 desired, float dt, bool spread = true)
    {
        if (spread && desired.sqrMagnitude > 0.01f && keepApart > 0f)
        {
            Vector3 apart = Vector3.zero;
            foreach (var r in All)
            {
                if (r == this || r.state == State.Dead) continue;
                Vector3 away = transform.position - r.transform.position; away.y = 0f;
                float m = away.magnitude;
                if (m < keepApart && m > 0.001f) apart += away / m * (keepApart - m) / keepApart;
            }
            Vector3 fwd = desired.normalized;
            apart -= fwd * Vector3.Dot(apart, fwd);                // sideways only: never slows it or pushes it back
            desired += Vector3.ClampMagnitude(apart, 1f) * moveSpeed * 0.3f;
        }

        velocity = Vector3.MoveTowards(velocity, desired, acceleration * dt);
        if (velocity.sqrMagnitude < 0.0004f) { velocity = Vector3.zero; return; }

        float want = velocity.magnitude * dt;
        Vector3 move = Slide(velocity / velocity.magnitude, want);
        transform.position += move;
        if (move.magnitude < want * 0.5f) velocity *= 0.5f;      // bumped a wall: lose speed instead of grinding
    }

    void TurnTo(Vector3 target, float dt)
    {
        Vector3 d = target - transform.position; d.y = 0f;
        if (d.sqrMagnitude < 0.04f) return;                      // too close to tell: don't spin
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), 1f - Mathf.Exp(-turnSharpness * dt));
    }

    Vector3 Slide(Vector3 dir, float step)
    {
        if (step <= 0f) return Vector3.zero;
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
        Vector3 origin = transform.position + Vector3.up * (bodyRadius + 0.15f);
        int n = Physics.SphereCastNonAlloc(origin, bodyRadius * 0.9f, dir, hits, dist + 0.05f, ~0, QueryTriggerInteraction.Ignore);
        bool any = false;
        for (int i = 0; i < n; i++)
        {
            var c = hits[i].collider;
            if (c.transform.IsChildOf(transform) || (player && c.transform.IsChildOf(player))) continue;
            if (c.GetComponentInParent<Rockling>()) continue;               // spacing handles each other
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
    /// <summary>Frozen in place for this many seconds (e.g. the player's ultimate). Cancels its attack.</summary>
    public void Stun(float seconds)
    {
        if (Health.IsDead || state == State.Rising || seconds <= 0f) return;
        ClearTelegraph();
        ReleaseSlot();
        velocity = Vector3.zero;
        state = State.Stagger;
        timer = Mathf.Max(timer, seconds);
        rig.SetPose(RocklingRig.Pose.Idle);
    }

    void OnDamaged(HitInfo hit)
    {
        if (Health.IsDead) return;
        if (hit.noFlinch) return;           // burning: hurts, but doesn't interrupt it
        rig.Flinch();
        knockVel = new Vector3(hit.knockback.x, 0f, hit.knockback.z) * knockbackTaken;
        velocity = Vector3.zero;
        if (player) { lastSeen = player.position; lastSeenTime = Time.time; }
        if (state == State.Idle || state == State.Return) Spot(true);

        // a hit cancels its round
        if (staggerTime > 0f && state != State.Stagger && state != State.Idle)
        {
            ClearTelegraph();
            ReleaseSlot();
            state = State.Stagger;
            timer = staggerTime;
            rig.SetPose(RocklingRig.Pose.Idle);
        }
    }

    void OnDied(Health _)
    {
        state = State.Dead;
        deadTime = Time.time;
        velocity = Vector3.zero;
        ClearTelegraph();
        ReleaseSlot();
        rig.moveAmount = 0f;
        rig.SetPose(RocklingRig.Pose.Dead);
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        All.Remove(this);
        if (bar) bar.SetEngaged(false, 0.3f);
        PlaceholderSparkle.Spawn(transform.position + Vector3.up * 0.4f, Vector3.one * 0.8f,
                                 new Color(0.45f, 0.4f, 0.36f), new Color(0.65f, 0.3f, 1f), 30);
        PlayerUltimate.Give(ultimateReward);
        LootCrystal.Roll(transform.position, crystalDropChance);
        onDefeated?.Invoke();
    }

    void UpdateDead()
    {
        float t = (Time.time - deadTime - corpseTime) / sinkTime;
        if (t <= 0f) return;
        if (!crumbled)
        {
            crumbled = true;
            GroundBurstEffect.Rocks(transform.position, 0.4f, null, 6);
        }
        transform.position += Vector3.down * Time.deltaTime * 1.2f / sinkTime;
        if (t >= 1f) gameObject.SetActive(false);                  // switched off, not deleted
    }

    void ClearTelegraph()
    {
        if (telegraph) Destroy(telegraph.gameObject);
        telegraph = null;
    }

    // ===================================================================== building one at runtime
    /// <summary>
    /// Turns a bare model (e.g. an instance of Rockling.fbx) into a working Rockling: wraps it in a parent with the
    /// Rockling script, Health, Rockling Rig, Capsule Collider, kinematic Rigidbody and a small health bar.
    /// Settings (and materials, health bar look) are copied from 'settings' if given.
    /// </summary>
    public static Rockling BuildAround(GameObject model, Rockling settings, Vector3 position, Quaternion rotation)
    {
        var root = new GameObject(settings ? settings.name : "Rockling");
        root.SetActive(false);                                   // add everything first, wake up after
        model.transform.SetParent(root.transform, false);
        model.name = "Model";
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.SetActive(true);
        foreach (var a in model.GetComponentsInChildren<Animator>(true)) Destroy(a);
        foreach (var s in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.updateWhenOffscreen = true;

        // size, facing (+Z = the jaw side) and feet on the floor - same as the editor set-up
        float wanted = 0.6f * (settings ? settings.size : 1.6f);
        Bounds b = ModelBounds(model);
        if (b.size.y > 0.001f) model.transform.localScale *= wanted / b.size.y;
        Transform jaw = Part(model.transform, "Jaw"), body = Part(model.transform, "Body");
        if (jaw && body)
        {
            Vector3 front = jaw.position - body.position; front.y = 0f;
            if (front.sqrMagnitude > 0.000001f)
                model.transform.RotateAround(Vector3.zero, Vector3.up, Vector3.SignedAngle(front, Vector3.forward, Vector3.up));
        }
        b = ModelBounds(model);
        model.transform.position -= new Vector3(b.center.x, 0f, b.center.z);
        b = ModelBounds(model);
        model.transform.position += Vector3.up * -b.min.y;
        b = ModelBounds(model);

        // look: borrow the materials of the settings Rockling's model (glowing eyes/crystals), part by part
        if (settings)
        {
            var from = settings.GetComponentsInChildren<Renderer>(true);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                foreach (var f in from)
                    if (f.name == r.name && f.sharedMaterials.Length == r.sharedMaterials.Length) { r.sharedMaterials = f.sharedMaterials; break; }
        }

        var cap = root.AddComponent<CapsuleCollider>();
        float rad = Mathf.Max(b.extents.x, b.extents.z) * 0.8f;
        cap.radius = rad;
        cap.height = Mathf.Max(b.size.y, rad * 2f);
        cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true; rb.useGravity = false; rb.constraints = RigidbodyConstraints.FreezeAll;

        var bar = root.AddComponent<EnemyHealthBar>();
        if (settings && settings.TryGetComponent(out EnemyHealthBar sb)) JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(sb), bar);
        else
        {
            bar.showBossBar = false; bar.overheadOnlyWhenHurt = true;
            bar.overheadSize = new Vector2(70f, 8f);
            bar.barColors = new[] { new Color(0.92f, 0.25f, 0.18f) };
        }
        bar.health = null;
        bar.overheadHeight = b.max.y + 0.35f;

        var rock = root.AddComponent<Rockling>();                  // also adds Health + Rockling Rig
        if (settings) rock.CopySettingsFrom(settings);
        else rock.eyeHeight = b.size.y * 0.7f;
        bar.displayName = rock.displayName;
        root.GetComponent<RocklingRig>().model = model.transform;

        root.transform.SetPositionAndRotation(position, rotation);
        root.SetActive(true);
        return rock;
    }

    /// <summary>Copies every Inspector setting (speed, headbutt, health, rise...) from another Rockling.</summary>
    public void CopySettingsFrom(Rockling other)
    {
        if (!other || other == this) return;
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(other), this);
        state = State.Idle;                                          // live readouts don't carry over
        canSeePlayer = false;
        sightStatus = "";
        var h = GetComponent<Health>();
        if (h) h.SetMaxHealth(maxHealth);
    }

    static Bounds ModelBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Transform Part(Transform root, string n)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == n) return t;
        return null;
    }

    // ===================================================================== testing / gizmos
    [ContextMenu("Test: Take 10 Damage")]
    void TestDamage()
    {
        if (!Application.isPlaying) { Debug.Log("Press Play first."); return; }
        Health.TakeHit(new HitInfo { damage = 10f, knockback = -transform.forward * 4f, source = gameObject });
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 p = transform.position;
        Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(p, sightRange);
        Gizmos.color = new Color(1f, 0.3f, 0.2f); Gizmos.DrawWireSphere(p, attackRange);
        Gizmos.color = new Color(1f, 0.6f, 0.1f); Gizmos.DrawLine(p + Vector3.up * 0.1f, p + Vector3.up * 0.1f + transform.forward * lungeDistance);
        Gizmos.color = new Color(0.6f, 0.5f, 1f, 0.5f); Gizmos.DrawWireSphere(p, alertRadius);
    }
}
