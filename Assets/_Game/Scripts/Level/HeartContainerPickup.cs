using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A big floating heart. Walk into it to gain an extra heart: the player's max health goes up by one heart
/// (and they're healed to full), and a new heart appears in the heart bar.
/// The Cinder Warden drops one when it's defeated; you can also place one yourself
/// (Add Component > Level > Heart Container Pickup on an empty GameObject).
/// </summary>
[AddComponentMenu("Level/Heart Container Pickup")]
public class HeartContainerPickup : MonoBehaviour
{
    [Header("Pickup")]
    [Tooltip("Extra hearts it gives.")]
    [Range(1, 5)] public int hearts = 1;
    [Tooltip("HP per heart. 0 = use the Heart Health Bar's setting (10 by default).")]
    [Min(0f)] public float healthPerHeart = 0f;
    [Tooltip("Also heal the player to full.")]
    public bool healToFull = true;
    [Tooltip("How close (metres) the player must get.")]
    [Min(0.2f)] public float collectRadius = 1.3f;
    [Tooltip("Seconds after appearing before it can be picked up.")]
    [Min(0f)] public float pickupDelay = 0.8f;
    [Tooltip("Seconds before it appears at all (e.g. let a defeated boss sink away first).")]
    [Min(0f)] public float appearDelay = 0f;

    [Header("Look")]
    [Tooltip("Size of the heart (metres).")]
    [Min(0.1f)] public float size = 1.2f;
    [Tooltip("Height it floats at.")]
    public float floatHeight = 1.3f;
    public float spinSpeed = 120f;
    public Color glowColor = new Color(1f, 0.25f, 0.3f);
    public AudioClip collectSound;
    [Range(0f, 1f)] public float collectVolume = 1f;

    [Header("Events")]
    public UnityEvent onCollected;

    Transform visual;
    Light glow;
    Vector3 baseScale;
    Transform player;
    Vector3 basePos;
    float born;
    bool collected;

    /// <summary>Spawns a heart pickup at a ground position (rises up out of a sparkle).</summary>
    public static HeartContainerPickup Drop(Vector3 groundPos)
    {
        var go = new GameObject("Heart Container");
        go.transform.position = groundPos;
        return go.AddComponent<HeartContainerPickup>();
    }

    private void Start()
    {
        basePos = transform.position;
        born = Time.time + appearDelay;
        var p = HudUtil.FindPlayer();
        if (p) player = p.transform;
    }

    void Appear()
    {
        // the heart itself: the same pixel heart as the HUD, as a spinning billboard-style sprite
        var v = new GameObject("Heart");
        v.transform.SetParent(transform, false);
        var sr = v.AddComponent<SpriteRenderer>();
        sr.sprite = HudArt.HeartFull;
        float px = sr.sprite.rect.width / sr.sprite.pixelsPerUnit;
        baseScale = Vector3.one * (size / Mathf.Max(px, 0.001f));
        v.transform.localScale = baseScale;
        visual = v.transform;

        glow = v.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = glowColor;
        glow.range = 4f;
        glow.intensity = 2.5f;
        glow.shadows = LightShadows.None;

        PlaceholderSparkle.Spawn(basePos + Vector3.up * 0.5f, new Vector3(1f, 1f, 1f), glowColor, Color.white, 50);
    }

    private void Update()
    {
        if (collected) return;
        float age = Time.time - born;
        if (age < 0f) return;                    // not appeared yet
        if (!visual) Appear();

        // rises out of the sparkle, then bobs and spins
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / 0.8f));
        float bob = Mathf.Sin(Time.time * 2.2f) * 0.12f;
        visual.position = basePos + Vector3.up * (floatHeight * rise + bob);
        visual.rotation = Quaternion.Euler(0f, Time.time * spinSpeed, 0f);
        float pulse = 1f + 0.06f * Mathf.Sin(Time.time * 6f);          // gentle heartbeat
        visual.localScale = baseScale * pulse;
        glow.intensity = 2.5f * pulse;

        if (!player || age < pickupDelay) return;
        Vector3 d = player.position - basePos;
        if (Mathf.Abs(d.y) > 3f) return;
        d.y = 0f;
        if (d.magnitude <= collectRadius) Collect();
    }

    void Collect()
    {
        collected = true;
        var health = player.GetComponent<Health>();
        if (!health) health = player.gameObject.AddComponent<Health>();

        float per = healthPerHeart;
        if (per <= 0f)
        {
            var bar = FindAnyObjectByType<HeartHealthBar>();
            per = bar ? bar.healthPerHeart : 10f;
        }
        health.SetMaxHealth(health.Max + per * hearts, refill: healToFull);
        if (!healToFull) health.Heal(per * hearts);          // at least fill the new heart(s)

        if (collectSound) AudioSource.PlayClipAtPoint(collectSound, transform.position, collectVolume);
        PlaceholderSparkle.Spawn(visual.position, Vector3.one * 1.2f, glowColor, new Color(1f, 0.85f, 0.4f), 80);
        onCollected?.Invoke();
        gameObject.SetActive(false);                           // switched off, not deleted
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = glowColor;
        Gizmos.DrawWireSphere(transform.position, collectRadius);
    }
}
