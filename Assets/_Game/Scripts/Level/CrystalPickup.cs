using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A crystal the player collects by walking into it; fills the player's magic gauge (Player Magic).
/// Put it on each COLLECTIBLE_Crystal (Crystal Setup on Dungeon_Map does that for all of them at once).
/// No collider needed: pickup is checked by distance.
/// Collected crystals fly into the player and are switched off (not deleted).
/// </summary>
[AddComponentMenu("Level/Crystal Pickup")]
public class CrystalPickup : MonoBehaviour
{
    [Header("Pickup")]
    [Tooltip("How much magic this crystal restores (the gauge holds 100).")]
    [Min(0f)] public float magicRestore = 25f;
    [Tooltip("How much it fills the ultimate gauge (which holds 50).")]
    [Min(0f)] public float ultimateFill = 15f;

    [Tooltip("How close (in metres, ignoring height) the player must get to collect it.")]
    [Min(0.1f)] public float collectRadius = 1.2f;

    [Tooltip("Collect even when the gauge is already full (the magic is wasted). Off = the crystal stays until you need it.")]
    public bool collectWhenFull = false;

    [Header("Idle animation")]
    public float spinSpeed = 90f;
    public float bobHeight = 0.15f;
    public float bobSpeed = 2f;

    [Header("Collect animation")]
    [Tooltip("Seconds the crystal takes to fly into the player.")]
    [Min(0f)] public float flyTime = 0.25f;

    [Header("Effects")]
    public AudioClip collectSound;
    [Range(0f, 1f)] public float collectVolume = 0.8f;
    [Tooltip("Spawned where the crystal was. Empty + placeholder ticked = a small built-in blue sparkle.")]
    public GameObject collectEffectPrefab;
    public bool usePlaceholderSparkle = true;
    [Tooltip("Seconds before the spawned effect is destroyed. 0 = never.")]
    public float effectLifetime = 3f;
    public UnityEvent onCollected;

    Transform player;
    PlayerMagic magic;
    PlayerUltimate ultimate;
    Vector3 homePos;
    Vector3 baseScale;
    float bobOffset;
    bool collecting;
    float flyT;
    Vector3 flyFrom;

    private void Start()
    {
        homePos = transform.position;
        baseScale = transform.localScale;
        bobOffset = Random.value * Mathf.PI * 2f; // so the crystals don't all bob in sync

        var p = GameObject.FindGameObjectWithTag("Player");
        if (!p)
        {
            var pm = FindAnyObjectByType<PlayerMovement>();
            if (pm) p = pm.gameObject;
        }
        if (p)
        {
            player = p.transform;
            magic = PlayerMagic.On(p);
            ultimate = PlayerUltimate.On(p);
        }
        else Debug.LogWarning($"{name}: couldn't find the player (tag it 'Player').", this);
    }

    private void Update()
    {
        if (collecting) { FlyToPlayer(); return; }

        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        transform.position = homePos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed + bobOffset) * bobHeight);

        if (!player || !magic) return;
        if (magic.IsFull && !collectWhenFull && (!ultimate || ultimate.IsFull || ultimate.IsActive || ultimateFill <= 0f)) return;

        Vector3 d = player.position - homePos;
        if (Mathf.Abs(d.y) > 2.5f) return;          // on a different floor / jumping way over it
        d.y = 0f;
        if (d.sqrMagnitude <= collectRadius * collectRadius) Collect();
    }

    void Collect()
    {
        collecting = true;
        flyT = 0f;
        flyFrom = transform.position;

        magic.Add(magicRestore);
        if (ultimate) ultimate.Add(ultimateFill);

        if (collectSound) AudioSource.PlayClipAtPoint(collectSound, homePos, collectVolume);
        GameObject fx = null;
        if (collectEffectPrefab) fx = Instantiate(collectEffectPrefab, homePos, Quaternion.identity);
        else if (usePlaceholderSparkle)
            fx = PlaceholderSparkle.Spawn(homePos, Vector3.one * 0.6f, new Color(0.4f, 0.85f, 1f), Color.white, 35);
        if (fx && effectLifetime > 0f) Destroy(fx, effectLifetime);

        onCollected?.Invoke();
        if (flyTime <= 0f) gameObject.SetActive(false);
    }

    void FlyToPlayer()
    {
        flyT += Time.deltaTime / flyTime;
        float e = Mathf.SmoothStep(0f, 1f, flyT);
        Vector3 target = player ? player.position + Vector3.up * 0.5f : flyFrom;
        transform.position = Vector3.Lerp(flyFrom, target, e);
        transform.localScale = Vector3.Lerp(baseScale, baseScale * 0.1f, e);
        transform.Rotate(0f, spinSpeed * 6f * Time.deltaTime, 0f, Space.World);
        if (flyT >= 1f) gameObject.SetActive(false);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.85f, 1f);
        Gizmos.DrawWireSphere(Application.isPlaying ? homePos : transform.position, collectRadius);
    }
}
