using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// What happens when the player's HP reaches 0: the controls switch off, the character collapses (drops to the
/// knees, then falls forward), any Ice Chamber mirrors shatter and the Death Screen asks you to respawn.
/// Respawn() brings the player back at the respawn point (where they started, or the last checkpoint set with
/// PlayerDeath.SetCheckpoint / the Respawn Point field) with full HP and a few seconds of invulnerability.
/// Added to the player automatically (or Add Component > Player > Player Death).
/// </summary>
[AddComponentMenu("Player/Player Death")]
public class PlayerDeath : MonoBehaviour
{
    [Tooltip("Where to come back. Empty = where the player started the level (or the last checkpoint).")]
    public Transform respawnPoint;
    [Tooltip("HP to come back with (fraction of max).")]
    [Range(0.1f, 1f)] public float respawnHealth = 1f;
    [Tooltip("Refill the magic meter on respawn.")]
    public bool refillMagic = true;
    [Tooltip("Seconds of invulnerability after respawning.")]
    [Min(0f)] public float invulnerableAfter = 2.5f;

    [Header("Events")]
    public UnityEvent onDied;
    public UnityEvent onRespawned;

    public event Action Died;
    public event Action Respawned;

    public bool IsDead { get; private set; }
    public float DiedAt { get; private set; }

    static bool hasCheckpoint;
    static Vector3 checkpointPos;
    static Quaternion checkpointRot;

    /// <summary>Makes the player respawn here from now on (call from a checkpoint trigger).</summary>
    public static void SetCheckpoint(Vector3 position, Quaternion rotation)
    {
        hasCheckpoint = true; checkpointPos = position; checkpointRot = rotation;
    }

    public static PlayerDeath On(GameObject player)
    {
        if (!player.TryGetComponent(out PlayerDeath d)) d = player.AddComponent<PlayerDeath>();
        return d;
    }

    Health health;
    Rigidbody rb;
    KnightRig rig;
    Vector3 startPos;
    Quaternion startRot;
    Behaviour[] controls;
    bool[] wasEnabled;

    private void Awake()
    {
        hasCheckpoint = false;     // a new level / restart starts from the beginning
    }

    private void Start()
    {
        health = GetComponent<Health>();
        rb = GetComponent<Rigidbody>();
        rig = GetComponent<KnightRig>();
        startPos = transform.position;
        startRot = transform.rotation;
        if (health) health.Died += OnDied;
    }

    private void OnDestroy()
    {
        if (health) health.Died -= OnDied;
    }

    // everything that reads the player's keys / moves them
    Behaviour[] Controls() => new Behaviour[]
    {
        GetComponent<PlayerHeal>(), GetComponent<PlayerAbilities>(), GetComponent<PlayerDefense>(), GetComponent<KnightCombat>(),
        GetComponent<PlayerUltimate>(), GetComponent<PlayerMovement>(),
    };

    void OnDied(Health _)
    {
        if (IsDead) return;
        IsDead = true;
        DiedAt = Time.time;

        if (TryGetComponent(out PlayerAbilities abilities)) abilities.BreakMirrors();
        controls = Controls();
        wasEnabled = new bool[controls.Length];
        for (int i = 0; i < controls.Length; i++)
        {
            if (!controls[i]) continue;
            wasEnabled[i] = controls[i].enabled;
            controls[i].enabled = false;          // (their OnDisable ends dashes, shields, the ultimate...)
        }
        if (rb)
        {
            rb.useGravity = true;
            rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, 0f), 0f);
        }
        if (rig) rig.SetDead(true);

        PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(1.4f, 2f, 1.4f), new Color(0.7f, 0.1f, 0.1f), Color.black, 40);
        CameraShake.Shake(0.3f, 0.4f);
        onDied?.Invoke();
        Died?.Invoke();
    }

    private void FixedUpdate()
    {
        // lie still (no sliding around on slopes / from knockback)
        if (IsDead && rb) rb.linearVelocity = new Vector3(0f, Mathf.Min(rb.linearVelocity.y, 0f), 0f);
    }

    /// <summary>Brings the player back at the respawn point.</summary>
    public void Respawn()
    {
        if (!IsDead) return;
        IsDead = false;

        Vector3 pos = respawnPoint ? respawnPoint.position : hasCheckpoint ? checkpointPos : startPos;
        Quaternion rot = respawnPoint ? respawnPoint.rotation : hasCheckpoint ? checkpointRot : startRot;
        if (rb)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = pos;
            rb.rotation = rot;
        }
        transform.SetPositionAndRotation(pos, rot);
        Physics.SyncTransforms();

        if (health)
        {
            health.Revive(respawnHealth);
            health.GrantInvulnerability(invulnerableAfter);
        }
        if (refillMagic && TryGetComponent(out PlayerMagic magic)) magic.Add(100000f);
        if (TryGetComponent(out PlayerStun stun)) stun.Clear();
        if (rig) rig.SetDead(false);

        if (controls != null)
            for (int i = 0; i < controls.Length; i++)
                if (controls[i] && wasEnabled[i]) controls[i].enabled = true;

        var topDown = FindAnyObjectByType<TopDownCamera>();
        if (topDown) topDown.Snap();

        PlaceholderSparkle.Spawn(pos + Vector3.up, new Vector3(1.6f, 2.2f, 1.6f), new Color(1f, 0.9f, 0.5f), Color.white, 80);
        ShockwaveRing.Spawn(pos + Vector3.up * 0.05f, 2.5f, new Color(1f, 0.9f, 0.5f), 0.5f);
        onRespawned?.Invoke();
        Respawned?.Invoke();
    }
}
