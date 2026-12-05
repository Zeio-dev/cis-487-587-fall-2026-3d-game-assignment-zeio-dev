using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>Everything a single hit carries. Built by attackers, consumed by Health.</summary>
public struct HitInfo
{
    public float damage;
    public float poiseDamage;   // stagger build-up (enemies) / ignored by player unless you want it
    public Vector3 knockback;   // world-space velocity applied to the victim
    public Vector3 point;       // where the hit landed (for VFX)
    public GameObject source;   // who dealt it
    public bool noFlinch;       // damage over time (burning): hurts, but doesn't stagger / interrupt
}

/// <summary>
/// Shared HP component for the player and enemies.
/// Other scripts (PlayerController, EnemyAI) listen to Damaged / Died and react.
/// </summary>
[AddComponentMenu("Combat/Health")]
public class Health : MonoBehaviour
{
    [SerializeField] float maxHealth = 100f;

    [Header("Designer hooks (VFX, SFX, UI)")]
    public UnityEvent onDamaged;
    public UnityEvent onDied;

    public event Action<HitInfo> Damaged;
    public event Action<Health> Died;

    public float Max => maxHealth;
    public float Current { get; private set; }
    public float Normalized => maxHealth > 0 ? Current / maxHealth : 0f;
    public bool IsDead { get; private set; }

    /// <summary>Set by scripts for scripted invulnerability (cutscenes etc).</summary>
    public bool Invulnerable { get; set; }
    float invulnerableUntil;
    public bool IsInvulnerable => Invulnerable || Time.time < invulnerableUntil;

    /// <summary>On the player's side (e.g. Ice Chamber mirrors): the player's attacks and lock-on ignore it.</summary>
    [HideInInspector] public bool friendly;

    /// <summary>Optional: return true to block a hit completely (no damage, no knockback). Used by the player's shield.</summary>
    public Func<HitInfo, bool> Blocker;

    void Awake() => Current = maxHealth;

    /// <summary>Used for dodge i-frames, post-hit mercy frames, etc.</summary>
    public void GrantInvulnerability(float seconds)
    {
        invulnerableUntil = Mathf.Max(invulnerableUntil, Time.time + seconds);
    }

    /// <returns>True if the hit actually landed.</returns>
    public bool TakeHit(HitInfo hit)
    {
        if (IsDead || IsInvulnerable) return false;
        if (Blocker != null && Blocker(hit)) return false;     // e.g. the player's shield soaked it up

        Current = Mathf.Max(0f, Current - hit.damage);
        Damaged?.Invoke(hit);
        onDamaged?.Invoke();

        if (Current <= 0f)
        {
            IsDead = true;
            Died?.Invoke(this);
            onDied?.Invoke();
        }
        return true;
    }

    /// <summary>Changes Max HP (e.g. from a boss's Inspector). Refill = also set current HP to the new max.</summary>
    public void SetMaxHealth(float max, bool refill = true)
    {
        maxHealth = Mathf.Max(1f, max);
        if (refill) Current = maxHealth;
        else Current = Mathf.Min(Current, maxHealth);
    }

    /// <summary>Brings a dead (or living) owner back with this fraction of max HP (respawning).</summary>
    public void Revive(float fraction = 1f)
    {
        IsDead = false;
        Current = Mathf.Clamp(maxHealth * fraction, 1f, maxHealth);
    }

    public void Heal(float amount)
    {
        if (IsDead) return;
        Current = Mathf.Min(maxHealth, Current + amount);
    }
}
