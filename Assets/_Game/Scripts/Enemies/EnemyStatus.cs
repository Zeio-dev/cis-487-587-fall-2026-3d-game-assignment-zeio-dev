using UnityEngine;

/// <summary>Enemies that can be stunned (frozen in place for a while) implement this.</summary>
public interface IStunnable
{
    void Stun(float seconds);
}

/// <summary>Status effects the player can put on enemies: stun (stars over the head) and burn (damage over time).</summary>
public static class EnemyStatus
{
    /// <summary>Stuns the enemy this collider/object belongs to (if it can be stunned). Returns true if it worked.</summary>
    public static bool Stun(Component enemy, float seconds)
    {
        if (!enemy || seconds <= 0f) return false;
        var s = enemy.GetComponentInParent<IStunnable>();
        if (s == null) return false;
        var h = enemy.GetComponentInParent<Health>();
        if (h && h.IsDead) return false;
        s.Stun(seconds);
        var mb = (MonoBehaviour)s;
        if (!mb.TryGetComponent(out StunStars stars)) stars = mb.gameObject.AddComponent<StunStars>();
        stars.Show(seconds);
        return true;
    }

    /// <summary>Sets the enemy on fire: damagePerSecond for this many seconds (re-burning refreshes it).</summary>
    public static void Burn(Health enemy, float damagePerSecond, float seconds, GameObject source)
    {
        if (!enemy || enemy.IsDead || seconds <= 0f) return;
        if (!enemy.TryGetComponent(out Burning b)) b = enemy.gameObject.AddComponent<Burning>();
        b.Ignite(damagePerSecond, seconds, source);
    }
}

/// <summary>Spinning yellow stars over a stunned enemy's head. Added automatically.</summary>
[AddComponentMenu("")]
public class StunStars : MonoBehaviour
{
    float until, next, height;

    public void Show(float seconds)
    {
        until = Mathf.Max(until, Time.time + seconds);
        height = FxUtil.TopOf(transform) + 0.3f;
        enabled = true;
    }

    private void Update()
    {
        if (Time.time >= until) { enabled = false; return; }
        if (Time.time < next) return;
        next = Time.time + 0.25f;
        PlaceholderSparkle.Spawn(transform.position + Vector3.up * height, new Vector3(0.8f, 0.15f, 0.8f),
                                 new Color(1f, 0.9f, 0.3f), Color.white, 6);
    }
}

/// <summary>Damage over time from the player's fireballs: little flames and a few points of damage every half second.</summary>
[AddComponentMenu("")]
public class Burning : MonoBehaviour
{
    float dps, until, nextTick, nextFlame;
    GameObject source;
    Health health;

    public void Ignite(float damagePerSecond, float seconds, GameObject from)
    {
        health = GetComponent<Health>();
        dps = Mathf.Max(dps, damagePerSecond);
        until = Mathf.Max(until, Time.time + seconds);
        source = from;
        if (!enabled) { enabled = true; nextTick = Time.time + 0.5f; }
    }

    private void Update()
    {
        if (!health || health.IsDead || Time.time >= until) { dps = 0f; enabled = false; return; }
        if (Time.time >= nextFlame)
        {
            nextFlame = Time.time + 0.12f;
            float top = 1.2f;
            PlaceholderSparkle.Spawn(transform.position + Vector3.up * top * 0.6f, new Vector3(0.7f, top, 0.7f),
                                     new Color(1f, 0.45f, 0.05f), new Color(1f, 0.85f, 0.3f), 4);
        }
        if (Time.time >= nextTick)
        {
            nextTick = Time.time + 0.5f;
            health.TakeHit(new HitInfo { damage = dps * 0.5f, point = transform.position + Vector3.up, source = source, noFlinch = true });
        }
    }
}
