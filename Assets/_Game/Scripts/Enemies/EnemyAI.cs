using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

/// <summary>
/// Telegraphed-AoE enemy AI:
///   Idle -> (player in aggro range) -> Chase -> (attack in range & off cooldown & free attack slot)
///   -> Windup (red telegraph fills up) -> Strike (damage whatever is inside) -> Recover -> Chase ...
///   Taking enough poise damage -> Staggered (attack cancelled).
/// Movement uses a NavMeshAgent so enemies path around your level geometry and avoid each other.
/// One script covers grunts and bosses: bosses just get more attacks, more HP and more poise.
/// </summary>
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
public class EnemyAI : MonoBehaviour
{
    public enum State { Inactive, Idle, Chase, Windup, Recover, Staggered, Dead }
    public enum AttackShape { Circle, Rectangle }
    public enum AttackOrigin { Self, Target }

    [Serializable]
    public class EnemyAttack
    {
        public string name = "Slam";
        public string animTrigger = "Attack";
        [Header("When to use")]
        public float minRange = 0f;
        public float maxRange = 2.5f;
        public float cooldown = 3f;
        public float weight = 1f;
        [Header("Area")]
        public AttackShape shape = AttackShape.Circle;
        [Tooltip("Self = centred in front of the enemy. Target = drops on the player's position.")]
        public AttackOrigin origin = AttackOrigin.Self;
        public float radius = 2f;                       // circle
        public Vector2 size = new Vector2(2f, 5f);      // rectangle: width, length (extends forward)
        public float forwardOffset = 1f;                // circle centre offset when origin = Self
        [Header("Timing")]
        public float windup = 0.9f;
        [Range(0, 1)] [Tooltip("Fraction of the windup during which the enemy keeps turning to track the player")]
        public float trackFraction = 0.5f;
        public float recovery = 0.8f;
        [Header("Effect")]
        public float damage = 15f;
        public float knockback = 6f;
    }

    /// <summary>Every living, active enemy. Used by player targeting and encounters.</summary>
    public static readonly List<EnemyAI> Active = new List<EnemyAI>();
    static int attackersNow;

    [Header("Perception")]
    [SerializeField] float aggroRange = 10f;
    [Tooltip("Optional line-of-sight check against these layers (e.g. Environment). Leave empty to skip.")]
    [SerializeField] LayerMask sightBlockers;
    [SerializeField] bool startActive = true;

    [Header("Movement")]
    [SerializeField] float turnSpeed = 540f;
    [SerializeField] float repathInterval = 0.2f;
    [SerializeField] float knockbackResistance = 0f;    // 0 = full knockback, 1 = immovable
    [SerializeField] float knockbackDecay = 15f;

    [Header("Attacks")]
    [SerializeField] EnemyAttack[] attacks = { new EnemyAttack() };
    [SerializeField] LayerMask playerMask;
    [Tooltip("How many enemies may be winding up at the same time (fairness in crowds)")]
    [SerializeField] int maxSimultaneousAttackers = 2;
    [SerializeField] bool ignoresAttackSlots = false;   // tick for bosses
    [Tooltip("Optional prefab with an AttackTelegraph component. If empty a default one is generated.")]
    [SerializeField] AttackTelegraph telegraphPrefab;

    [Header("Poise / stagger")]
    [SerializeField] float maxPoise = 30f;
    [SerializeField] float poiseRegenDelay = 2f;
    [SerializeField] float staggerDuration = 1.2f;

    [Header("Death")]
    [SerializeField] float destroyDelay = 3f;

    public State CurrentState { get; private set; }
    public bool IsDead => CurrentState == State.Dead;
    public Health Health { get; private set; }

    NavMeshAgent agent;
    AnimatorBridge anim;
    Transform player;
    Health playerHealth;

    float stateTimer;
    float repathTimer;
    float[] cooldownUntil;
    float poise;
    float lastPoiseHit;
    bool holdingSlot;
    Vector3 knockbackVel;

    EnemyAttack currentAttack;
    Vector3 attackCenter;
    Quaternion attackRotation;
    bool attackLocked;
    AttackTelegraph telegraph;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        Health = GetComponent<Health>();
        anim = new AnimatorBridge(GetComponentInChildren<Animator>());
        cooldownUntil = new float[attacks.Length];
        poise = maxPoise;
        if (playerMask == 0) playerMask = LayerMask.GetMask("Player");
    }

    void Start()
    {
        var p = GameObject.FindWithTag("Player");
        if (p) { player = p.transform; playerHealth = p.GetComponent<Health>(); }
        else Debug.LogWarning($"{name}: no GameObject tagged 'Player' found.", this);

        if (startActive) Activate();
        else { CurrentState = State.Inactive; agent.enabled = false; }
    }

    void OnEnable()
    {
        Health.Damaged += OnDamaged;
        Health.Died += OnDied;
    }

    void OnDisable()
    {
        Health.Damaged -= OnDamaged;
        Health.Died -= OnDied;
        Active.Remove(this);
        ReleaseSlot();
        ClearTelegraph();
    }

    /// <summary>Called automatically, or by an EncounterZone when the player enters the room.</summary>
    public void Activate(bool aggroImmediately = false)
    {
        if (IsDead) return;
        agent.enabled = true;
        if (!Active.Contains(this)) Active.Add(this);
        ChangeState(aggroImmediately ? State.Chase : State.Idle);
    }

    void Update()
    {
        if (CurrentState == State.Inactive || CurrentState == State.Dead) return;
        float dt = Time.deltaTime;

        // Knockback: agent.Move keeps the enemy on the NavMesh (can't be knocked through walls)
        if (knockbackVel.sqrMagnitude > 0.01f && agent.isOnNavMesh)
        {
            agent.Move(knockbackVel * dt);
            knockbackVel = Vector3.MoveTowards(knockbackVel, Vector3.zero, knockbackDecay * dt);
        }

        if (Time.time - lastPoiseHit > poiseRegenDelay) poise = maxPoise;

        if (player == null || (playerHealth && playerHealth.IsDead))
        {
            if (CurrentState != State.Idle) ChangeState(State.Idle);
            return;
        }

        switch (CurrentState)
        {
            case State.Idle: UpdateIdle(); break;
            case State.Chase: UpdateChase(dt); break;
            case State.Windup: UpdateWindup(dt); break;
            case State.Recover:
            case State.Staggered:
                stateTimer -= dt;
                if (stateTimer <= 0f) ChangeState(State.Chase);
                break;
        }

        anim.SetFloat("Speed", agent.enabled ? agent.velocity.magnitude / Mathf.Max(agent.speed, 0.01f) : 0f);
    }

    // ---------------- States ----------------

    void UpdateIdle()
    {
        float dist = FlatDistance(player.position);
        if (dist <= aggroRange && HasLineOfSight()) ChangeState(State.Chase);
    }

    void UpdateChase(float dt)
    {
        float dist = FlatDistance(player.position);

        int choice = ChooseAttack(dist);
        if (choice >= 0 && TryTakeSlot())
        {
            BeginAttack(choice);
            return;
        }

        repathTimer -= dt;
        if (repathTimer <= 0f && agent.isOnNavMesh)
        {
            repathTimer = repathInterval;
            agent.SetDestination(player.position);
        }

        // Close enough but can't attack yet (cooldown / no slot): stop and face the player instead of hugging
        float preferred = PreferredRange();
        agent.isStopped = dist <= preferred;
        if (agent.isStopped) RotateTowards(player.position, dt);
    }

    void BeginAttack(int index)
    {
        currentAttack = attacks[index];
        cooldownUntil[index] = Time.time + currentAttack.cooldown;
        attackLocked = false;
        ChangeState(State.Windup);
        stateTimer = currentAttack.windup;
        anim.Trigger(currentAttack.animTrigger);

        telegraph = telegraphPrefab ? Instantiate(telegraphPrefab) : AttackTelegraph.CreateDefault();
        ComputeAttackArea();
        telegraph.Show(currentAttack.shape, currentAttack.radius, currentAttack.size, currentAttack.windup);
        telegraph.SetPose(attackCenter, attackRotation);
    }

    void UpdateWindup(float dt)
    {
        stateTimer -= dt;
        float elapsed = currentAttack.windup - stateTimer;

        if (!attackLocked)
        {
            RotateTowards(player.position, dt);
            ComputeAttackArea();
            telegraph.SetPose(attackCenter, attackRotation);
            if (elapsed >= currentAttack.windup * currentAttack.trackFraction) attackLocked = true;  // now it's dodgeable
        }

        if (stateTimer <= 0f) Strike();
    }

    void Strike()
    {
        var hit = new HitInfo { damage = currentAttack.damage };
        Vector3 up = Vector3.up * 1f;
        if (currentAttack.shape == AttackShape.Circle)
            CombatUtil.HitSphere(attackCenter + up, currentAttack.radius, playerMask, hit, currentAttack.knockback, gameObject);
        else
            CombatUtil.HitBox(attackCenter + up,
                new Vector3(currentAttack.size.x * 0.5f, 1.5f, currentAttack.size.y * 0.5f),
                attackRotation, playerMask, hit, currentAttack.knockback, gameObject);

        ClearTelegraph();
        ReleaseSlot();
        ChangeState(State.Recover);
        stateTimer = currentAttack.recovery;
    }

    void ComputeAttackArea()
    {
        var a = currentAttack;
        attackRotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        Vector3 fwd = attackRotation * Vector3.forward;

        if (a.shape == AttackShape.Rectangle)
            attackCenter = transform.position + fwd * (a.size.y * 0.5f);
        else if (a.origin == AttackOrigin.Target)
            attackCenter = player.position;
        else
            attackCenter = transform.position + fwd * a.forwardOffset;

        attackCenter.y = transform.position.y;
    }

    void ChangeState(State next)
    {
        CurrentState = next;
        if (!agent.enabled || !agent.isOnNavMesh) return;

        bool moving = next == State.Chase;
        agent.isStopped = !moving;
        agent.updateRotation = moving;   // we rotate manually while attacking
        if (!moving) agent.velocity = Vector3.zero;
        if (moving) repathTimer = 0f;
    }

    // ---------------- Decisions ----------------

    int ChooseAttack(float dist)
    {
        float total = 0f;
        for (int i = 0; i < attacks.Length; i++)
            if (Usable(i, dist)) total += attacks[i].weight;
        if (total <= 0f) return -1;

        float roll = Random.value * total;
        for (int i = 0; i < attacks.Length; i++)
        {
            if (!Usable(i, dist)) continue;
            roll -= attacks[i].weight;
            if (roll <= 0f) return i;
        }
        return -1;
    }

    bool Usable(int i, float dist) =>
        Time.time >= cooldownUntil[i] && dist >= attacks[i].minRange && dist <= attacks[i].maxRange;

    float PreferredRange()
    {
        float best = 0f;
        foreach (var a in attacks) best = Mathf.Max(best, a.maxRange);
        return Mathf.Max(agent.radius * 2f, best * 0.8f);
    }

    bool TryTakeSlot()
    {
        if (ignoresAttackSlots) return true;
        if (attackersNow >= maxSimultaneousAttackers) return false;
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

    bool HasLineOfSight()
    {
        if (sightBlockers == 0) return true;
        Vector3 eye = transform.position + Vector3.up * 1.5f;
        Vector3 target = player.position + Vector3.up * 1f;
        return !Physics.Linecast(eye, target, sightBlockers, QueryTriggerInteraction.Ignore);
    }

    // ---------------- Reactions ----------------

    void OnDamaged(HitInfo hit)
    {
        knockbackVel = hit.knockback * (1f - knockbackResistance);
        anim.Trigger("Hit");

        if (CurrentState == State.Idle || CurrentState == State.Inactive) Activate(true);  // got hit = aggro

        lastPoiseHit = Time.time;
        poise -= hit.poiseDamage;
        if (poise <= 0f && !Health.IsDead)
        {
            poise = maxPoise;
            ClearTelegraph();
            ReleaseSlot();
            ChangeState(State.Staggered);
            stateTimer = staggerDuration;
            anim.Trigger("Stagger");
        }
    }

    void OnDied(Health _)
    {
        ClearTelegraph();
        ReleaseSlot();
        ChangeState(State.Dead);
        Active.Remove(this);
        anim.Trigger("Die");

        if (agent.enabled) agent.enabled = false;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;  // corpse doesn't block the player
        Destroy(gameObject, destroyDelay);
    }

    void ClearTelegraph()
    {
        if (telegraph) Destroy(telegraph.gameObject);
        telegraph = null;
    }

    // ---------------- Helpers ----------------

    void RotateTowards(Vector3 worldPos, float dt)
    {
        Vector3 dir = worldPos - transform.position; dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * dt);
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position; d.y = 0f;
        return d.magnitude;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, aggroRange);
        if (attacks == null) return;
        Gizmos.color = Color.red;
        foreach (var a in attacks) Gizmos.DrawWireSphere(transform.position, a.maxRange);
    }

    // Domain-reload-safe reset of statics (Enter Play Mode options)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active.Clear(); attackersNow = 0; }
}
