using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Action-RPG combat:
///  - Tap attack: 5-hit auto-combo (each hit builds SP)
///  - Hold attack: charge, release = Force Strike
///  - 4 skills that fire when their SP gauge is full (can cancel normal attacks, have super armor)
///  - Soft auto-aim toward the nearest enemy in the stick direction, plus optional hard lock-on
/// All hits use overlap queries on the Enemy layer (see CombatUtil).
/// </summary>
[RequireComponent(typeof(PlayerController), typeof(PlayerInputReader))]
public class PlayerCombat : MonoBehaviour
{
    [Serializable]
    public class AttackData
    {
        public string name = "Attack";
        public string animTrigger = "Attack";
        public float damage = 10f;
        public float poiseDamage = 10f;
        [Tooltip("Seconds from start until the hitbox becomes active")] public float hitDelay = 0.12f;
        [Tooltip("How long the hitbox stays active (0 = single frame)")] public float activeTime = 0f;
        [Tooltip("Total time the player is locked in this move")] public float duration = 0.35f;
        [Tooltip("Hit sphere center, metres in front of the player")] public float reach = 1.2f;
        public float radius = 1.1f;
        public float knockback = 2f;
        public float lungeDistance = 0.5f;
        public float lungeTime = 0.1f;
        public float spGain = 6f;
    }

    [Serializable]
    public class SkillData : AttackData
    {
        public float spCost = 100f;
        public bool superArmor = true;
    }

    [Header("Layers")]
    [SerializeField] LayerMask enemyMask;

    [Header("Normal combo")]
    [SerializeField] AttackData[] combo =
    {
        new AttackData { name = "Combo 1", damage = 10, duration = 0.32f },
        new AttackData { name = "Combo 2", damage = 11, duration = 0.32f },
        new AttackData { name = "Combo 3", damage = 13, duration = 0.38f },
        new AttackData { name = "Combo 4", damage = 14, duration = 0.40f, radius = 1.4f },
        new AttackData { name = "Combo 5", damage = 22, duration = 0.60f, radius = 1.8f, knockback = 6f, lungeDistance = 1.2f, poiseDamage = 25f, spGain = 10f },
    };
    [SerializeField] float comboResetTime = 0.5f;
    [SerializeField] float inputBufferTime = 0.3f;

    [Header("Force strike (hold attack)")]
    [SerializeField] float forceStrikeHoldTime = 0.4f;
    [SerializeField] AttackData forceStrike = new AttackData
    {
        name = "Force Strike", animTrigger = "ForceStrike", damage = 35, poiseDamage = 40,
        hitDelay = 0.1f, activeTime = 0.15f, duration = 0.55f, reach = 2.5f, radius = 1.5f,
        knockback = 8f, lungeDistance = 3f, lungeTime = 0.2f, spGain = 15f
    };

    [Header("Skills (S1..S4)")]
    [SerializeField] SkillData[] skills =
    {
        new SkillData { name = "Skill 1", animTrigger = "Skill1", damage = 60, poiseDamage = 60, hitDelay = 0.3f, duration = 0.8f, reach = 0f, radius = 3.5f, knockback = 8f, spCost = 100, spGain = 0 },
        new SkillData { name = "Skill 2", animTrigger = "Skill2", damage = 45, poiseDamage = 40, hitDelay = 0.2f, activeTime = 0.3f, duration = 0.7f, reach = 3f, radius = 2f, lungeDistance = 4f, lungeTime = 0.3f, knockback = 5f, spCost = 140, spGain = 0 },
        new SkillData { name = "Skill 3", animTrigger = "Skill3", damage = 30, poiseDamage = 20, hitDelay = 0.25f, duration = 0.6f, reach = 1.5f, radius = 2.5f, spCost = 80, spGain = 0 },
        new SkillData { name = "Skill 4", animTrigger = "Skill4", damage = 120, poiseDamage = 100, hitDelay = 0.5f, duration = 1.2f, reach = 0f, radius = 5f, knockback = 12f, spCost = 300, spGain = 0 },
    };

    [Header("Targeting")]
    [SerializeField] float autoAimRange = 7f;
    [SerializeField, Range(0, 360)] float autoAimAngle = 140f;
    [SerializeField] float lockOnRange = 15f;

    [Header("Game feel")]
    [SerializeField] float hitStopDuration = 0.05f;
    [Tooltip("Optional: Cinemachine Impulse Source for screen shake on hit")]
    [SerializeField] CinemachineImpulseSource impulse;

    public EnemyAI LockedTarget { get; private set; }
    public event Action<EnemyAI> LockTargetChanged;
    public event Action<int, float, float> SPChanged;   // skill index, current, cost

    public int SkillCount => skills.Length;
    public float GetSP(int i) => sp[i];
    public float GetSPCost(int i) => skills[i].spCost;

    PlayerController controller;
    PlayerInputReader input;
    AnimatorBridge anim;

    float[] sp;
    int comboIndex;
    float lastAttackEndTime = -10f;
    float attackBufferedUntil = -1f;
    float holdTime;
    bool charging;
    bool currentIsSkill;
    Coroutine current;
    readonly HashSet<Health> hitSet = new HashSet<Health>();
    static bool hitStopActive;

    void Awake()
    {
        controller = GetComponent<PlayerController>();
        input = GetComponent<PlayerInputReader>();
        anim = new AnimatorBridge(GetComponentInChildren<Animator>());
        sp = new float[skills.Length];
        if (enemyMask == 0) enemyMask = LayerMask.GetMask("Enemy");
    }

    void OnEnable()
    {
        input.AttackPressed += OnAttackPressed;
        input.SkillPressed += OnSkillPressed;
        input.LockOnPressed += ToggleLockOn;
        input.SwitchTarget += CycleTarget;
        controller.ActionInterrupted += OnInterrupted;
    }

    void OnDisable()
    {
        input.AttackPressed -= OnAttackPressed;
        input.SkillPressed -= OnSkillPressed;
        input.LockOnPressed -= ToggleLockOn;
        input.SwitchTarget -= CycleTarget;
        controller.ActionInterrupted -= OnInterrupted;
    }

    void Update()
    {
        if (LockedTarget && (LockedTarget.IsDead || Dist(LockedTarget) > lockOnRange * 1.5f)) SetLock(null);

        holdTime = input.AttackHeld ? holdTime + Time.deltaTime : 0f;

        if (charging)
        {
            controller.FaceDirection(controller.MoveInputWorld, false);   // aim the charge with the stick
            if (!input.AttackHeld)
            {
                charging = false;
                anim.SetBool("Charging", false);
                StartMove(forceStrike, false);
            }
            return;
        }

        bool idle = current == null && controller.CanAct;

        if (idle && holdTime >= forceStrikeHoldTime)
        {
            charging = true;
            attackBufferedUntil = -1f;
            controller.BeginAction();
            anim.SetBool("Charging", true);
            return;
        }

        if (idle && Time.time <= attackBufferedUntil)
        {
            attackBufferedUntil = -1f;
            if (Time.time - lastAttackEndTime > comboResetTime) comboIndex = 0;
            anim.SetInt("ComboIndex", comboIndex);
            StartMove(combo[comboIndex], false);
            comboIndex = (comboIndex + 1) % combo.Length;
        }
    }

    void OnAttackPressed() => attackBufferedUntil = Time.time + inputBufferTime;

    void OnSkillPressed(int i)
    {
        if (i >= skills.Length || sp[i] < skills[i].spCost) return;
        var state = controller.CurrentState;
        bool canCancel = state == PlayerController.State.Action && !currentIsSkill;   // skills cancel normal attacks
        if (!controller.CanAct && !canCancel) return;

        CancelCurrent();
        sp[i] = 0f;
        SPChanged?.Invoke(i, sp[i], skills[i].spCost);
        StartMove(skills[i], true);
    }

    void StartMove(AttackData a, bool isSkill)
    {
        current = StartCoroutine(PerformMove(a, isSkill));
    }

    IEnumerator PerformMove(AttackData a, bool isSkill)
    {
        currentIsSkill = isSkill;
        controller.BeginAction();
        if (isSkill && a is SkillData s) controller.SuperArmor = s.superArmor;

        AimAtTarget();
        anim.Trigger(a.animTrigger);
        controller.Lunge(transform.forward, a.lungeDistance, a.lungeTime);

        if (a.hitDelay > 0f) yield return new WaitForSeconds(a.hitDelay);

        hitSet.Clear();
        float activeEnd = Time.time + a.activeTime;
        bool landedAny = false;
        do
        {
            var hit = new HitInfo { damage = a.damage, poiseDamage = a.poiseDamage };
            Vector3 center = transform.position + Vector3.up * 1f + transform.forward * a.reach;
            int landed = CombatUtil.HitSphere(center, a.radius, enemyMask, hit, a.knockback, gameObject, hitSet);
            if (landed > 0 && !landedAny)
            {
                landedAny = true;
                OnHitLanded(a);
            }
            yield return null;
        } while (Time.time < activeEnd);

        float remaining = a.duration - a.hitDelay - a.activeTime;
        if (remaining > 0f) yield return new WaitForSeconds(remaining);

        current = null;
        currentIsSkill = false;
        lastAttackEndTime = Time.time;
        controller.EndAction();
    }

    void OnHitLanded(AttackData a)
    {
        if (a.spGain > 0f)
            for (int i = 0; i < sp.Length; i++)
            {
                float before = sp[i];
                sp[i] = Mathf.Min(skills[i].spCost, sp[i] + a.spGain);
                if (sp[i] != before) SPChanged?.Invoke(i, sp[i], skills[i].spCost);
            }

        if (impulse) impulse.GenerateImpulse(0.2f + a.knockback * 0.05f);
        if (hitStopDuration > 0f && !hitStopActive) StartCoroutine(HitStop(hitStopDuration));
    }

    static IEnumerator HitStop(float seconds)
    {
        hitStopActive = true;
        float prev = Time.timeScale;
        Time.timeScale = 0.05f;
        yield return new WaitForSecondsRealtime(seconds);
        Time.timeScale = prev;
        hitStopActive = false;
    }

    void CancelCurrent()
    {
        if (current != null) StopCoroutine(current);
        current = null;
        currentIsSkill = false;
        charging = false;
        anim.SetBool("Charging", false);
    }

    void OnInterrupted()
    {
        CancelCurrent();
        comboIndex = 0;
        attackBufferedUntil = -1f;
    }

    // ---------------- Targeting ----------------

    void AimAtTarget()
    {
        EnemyAI target = LockedTarget ? LockedTarget : FindAutoAimTarget();
        if (target) controller.FaceDirection(target.transform.position - transform.position, true);
        else if (controller.MoveInputWorld.sqrMagnitude > 0.01f) controller.FaceDirection(controller.MoveInputWorld, true);
    }

    EnemyAI FindAutoAimTarget()
    {
        Vector3 dir = controller.MoveInputWorld.sqrMagnitude > 0.01f ? controller.MoveInputWorld : transform.forward;
        EnemyAI best = null;
        float bestScore = float.MaxValue;
        foreach (var e in EnemyAI.Active)
        {
            if (e.IsDead) continue;
            Vector3 to = e.transform.position - transform.position; to.y = 0f;
            float dist = to.magnitude;
            if (dist > autoAimRange) continue;
            float angle = Vector3.Angle(dir, to);
            if (angle > autoAimAngle * 0.5f) continue;
            float score = dist + angle * 0.05f;   // prefer close + in front
            if (score < bestScore) { bestScore = score; best = e; }
        }
        return best;
    }

    void ToggleLockOn()
    {
        if (LockedTarget) { SetLock(null); return; }
        EnemyAI best = null;
        float bestDist = lockOnRange;
        foreach (var e in EnemyAI.Active)
        {
            if (e.IsDead) continue;
            float d = Dist(e);
            if (d < bestDist) { bestDist = d; best = e; }
        }
        SetLock(best);
    }

    void CycleTarget(int direction)
    {
        if (!LockedTarget || !Camera.main) return;
        var cam = Camera.main;
        float currentX = cam.WorldToViewportPoint(LockedTarget.transform.position).x;
        EnemyAI best = null;
        float bestDelta = float.MaxValue;
        foreach (var e in EnemyAI.Active)
        {
            if (e == LockedTarget || e.IsDead || Dist(e) > lockOnRange) continue;
            float delta = (cam.WorldToViewportPoint(e.transform.position).x - currentX) * direction;
            if (delta > 0f && delta < bestDelta) { bestDelta = delta; best = e; }
        }
        if (best) SetLock(best);
    }

    void SetLock(EnemyAI target)
    {
        if (LockedTarget == target) return;
        LockedTarget = target;
        LockTargetChanged?.Invoke(target);
    }

    float Dist(EnemyAI e) => Vector3.Distance(transform.position, e.transform.position);

    void OnDrawGizmosSelected()
    {
        if (combo == null || combo.Length == 0) return;
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.5f);
        var a = combo[0];
        Gizmos.DrawWireSphere(transform.position + Vector3.up + transform.forward * a.reach, a.radius);
        Gizmos.color = new Color(0f, 1f, 1f, 0.25f);
        Gizmos.DrawWireSphere(transform.position, autoAimRange);
    }
}
