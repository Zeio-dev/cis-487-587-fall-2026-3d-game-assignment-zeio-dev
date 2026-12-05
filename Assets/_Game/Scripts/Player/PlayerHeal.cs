using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// HOLD C to kneel and heal. The player drops to one knee (the Maya-made kneel animation on humanoid models),
/// a soft green light gathers around them and, after a short moment, health comes back half a heart at a time,
/// paid for with magic. You can't move while kneeling; let go of C, move, attack, shield, or get hit and you
/// stand back up. Only works on the ground.
/// Added to the player automatically (or Add Component > Player > Player Heal).
/// </summary>
[AddComponentMenu("Player/Player Heal")]
public class PlayerHeal : MonoBehaviour
{
    public KeyCode healKey = KeyCode.C;
    [Tooltip("Seconds kneeling before the first heal.")]
    [Min(0f)] public float windup = 0.6f;
    [Tooltip("Seconds between heals.")]
    [Min(0.1f)] public float tickSeconds = 0.8f;
    [Tooltip("Hearts restored each heal.")]
    [Min(0.1f)] public float heartsPerTick = 0.5f;
    [Tooltip("Magic spent per heart healed (0 = free).")]
    [Min(0f)] public float magicPerHeart = 10f;
    [Tooltip("Getting hit while kneeling knocks you out of it.")]
    public bool hitsInterrupt = true;
    public Color healColor = new Color(0.45f, 1f, 0.6f);

    [Header("Events")]
    public UnityEvent onHealed;

    public bool IsKneeling { get; private set; }

    /// <summary>True while this player is kneeling to heal.</summary>
    public static bool KneelingOn(GameObject player) => player && player.TryGetComponent(out PlayerHeal h) && h.IsKneeling;

    Health health;
    PlayerMagic magic;
    PlayerMovement movement;
    PlayerDefense defense;
    KnightCombat combat;
    KnightRig rig;
    PlayerAbilities abilities;
    Rigidbody rb;
    Light glow;
    LineRenderer ring;
    float kneelStart, nextTick, nextSpark;
    bool movementWasOn;

    private void Start()
    {
        health = GetComponent<Health>();
        magic = PlayerMagic.On(gameObject);
        movement = GetComponent<PlayerMovement>();
        defense = GetComponent<PlayerDefense>();
        combat = GetComponent<KnightCombat>();
        rig = GetComponent<KnightRig>();
        rb = GetComponent<Rigidbody>();
        abilities = GetComponent<PlayerAbilities>();
        if (health) health.Damaged += OnHurt;
        if (abilities) abilities.Used += OnAbility;
    }

    private void OnDestroy()
    {
        if (health) health.Damaged -= OnHurt;
        if (abilities) abilities.Used -= OnAbility;
    }

    void OnHurt(HitInfo hit) { if (IsKneeling && hitsInterrupt && !hit.noFlinch) Stand(); }
    void OnAbility(int slot, bool ult) { if (IsKneeling) Stand(); }

    bool CanKneel =>
        health && !health.IsDead && (!movement || movement.IsGrounded) && !PlayerStun.IsStunnedNow(gameObject)
        && !(defense && defense.Busy) && !(combat && combat.IsAttacking);

    private void Update()
    {
        if (PauseMenu.IsPaused) return;
        bool held = Input.GetKey(healKey);
        if (!IsKneeling)
        {
            if (held && Input.GetKeyDown(healKey) && CanKneel) Kneel();
            return;
        }

        // anything else you do stands you back up
        bool moving = movement && movement.MoveKeys.sqrMagnitude > 0.01f;
        if (!held || moving || !CanKneel || health.IsDead) { Stand(); return; }

        if (rb) rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, 0f), 0f);
        Glow();
        if (Time.time - kneelStart >= windup && Time.time >= nextTick)
        {
            nextTick = Time.time + tickSeconds;
            HealTick();
        }
    }

    void Kneel()
    {
        IsKneeling = true;
        kneelStart = Time.time;
        nextTick = 0f;
        movementWasOn = movement && movement.enabled;
        if (movement) movement.enabled = false;
        if (rig) rig.SetKneel(true);

        glow = FxUtil.PointLight(transform, healColor, 5f, 0f);
        glow.transform.localPosition = Vector3.up * 0.8f;
        ring = Lightning.NewLine(transform, 0.07f, 48);
        ring.loop = true;
        ring.useWorldSpace = false;
        Lightning.SetColor(ring, healColor, 0f);
    }

    void Stand()
    {
        if (!IsKneeling) return;
        IsKneeling = false;
        if (movement && movementWasOn) movement.enabled = true;
        if (rig) rig.SetKneel(false);
        if (glow) Destroy(glow.gameObject);
        if (ring) Destroy(ring.gameObject);
    }

    private void OnDisable() => Stand();

    float PerHeart()
    {
        var bar = FindAnyObjectByType<HeartHealthBar>();
        return bar ? bar.healthPerHeart : 10f;
    }

    void HealTick()
    {
        if (health.Current >= health.Max - 0.01f) return;                      // already full: just rest
        float cost = magicPerHeart * heartsPerTick;
        if (magic && cost > 0f && !magic.TrySpend(cost))
        {
            PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(0.8f, 1.2f, 0.8f), new Color(0.5f, 0.5f, 0.6f), Color.white, 6);
            return;                                                             // out of magic
        }
        health.Heal(heartsPerTick * PerHeart());
        PlaceholderSparkle.Spawn(transform.position + Vector3.up * 0.9f, new Vector3(1.4f, 1.8f, 1.4f), healColor, Color.white, 30);
        onHealed?.Invoke();
    }

    // green light gathering around the kneeling player, a ring on the ground and motes rising
    void Glow()
    {
        float t = Mathf.Clamp01((Time.time - kneelStart) / Mathf.Max(0.1f, windup));
        float pulse = 0.8f + 0.2f * Mathf.Sin(Time.time * 6f);
        if (glow) glow.intensity = 3f * t * pulse;
        if (ring)
        {
            float r = Mathf.Lerp(1.6f, 0.9f, t) * (0.95f + 0.05f * pulse);
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = i * Mathf.PI * 2f / ring.positionCount + Time.time;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0.06f, Mathf.Sin(a) * r));
            }
            Lightning.SetColor(ring, healColor, 0.85f * t);
        }
        if (Time.time >= nextSpark)
        {
            nextSpark = Time.time + 0.12f;
            PlaceholderSparkle.Spawn(transform.position + Vector3.up * 0.5f, new Vector3(1.2f, 0.8f, 1.2f), healColor, Color.white, 3);
        }
    }
}
