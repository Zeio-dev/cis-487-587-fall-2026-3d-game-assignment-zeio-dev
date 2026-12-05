using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Spawns enemies (e.g. Rocklings) in an area while the player is nearby, and clears them away when the
/// player goes too far, so rooms are empty until you walk into them.
///   - Player comes within Activation Range: after First Spawn Delay, a wave pops out of the ground,
///     then another every Spawn Interval, never more than Max Alive at once (and Total Limit overall, if set).
///   - Player goes further than Despawn Distance: every enemy from this spawner vanishes in a puff and the
///     spawner resets, so the room fills again next time.
/// Add Component > Enemies > Enemy Spawner on an empty GameObject in the room. Drag a Rockling into Enemy:
/// a prefab from the Project window, or a Rockling from the scene (it's hidden when the game starts and used as
/// the original to copy).
/// </summary>
[AddComponentMenu("Enemies/Enemy Spawner")]
public class EnemySpawner : MonoBehaviour
{
    [Header("What to spawn")]
    [Tooltip("The enemy to copy. A prefab from the Project window, or one placed in the scene " +
             "(the scene one is hidden at the start and only used as the original).")]
    public GameObject enemy;

    [Header("Rockling script")]
    [Tooltip("If what's spawned doesn't have a Rockling script yet (e.g. you put the plain Rockling.fbx model in Enemy), " +
             "add one - along with everything it needs (Health, Rockling Rig, collider, health bar).")]
    public bool addRocklingScript = true;
    [Tooltip("Optional: a Rockling whose settings every spawned Rockling copies (speed, headbutts, health, rise...). " +
             "Drag in your Rockling prefab, or a Rockling from the scene (that one is hidden when the game starts). " +
             "Empty = each keeps its own settings.")]
    public Rockling rocklingSettings;

    [Header("Where")]
    [Tooltip("Spawns at a random spot within this distance of the spawner (ignored if Spawn Points are set).")]
    [Min(0f)] public float spawnRadius = 4f;
    [Tooltip("Optional exact spots to spawn at (picked at random). Right-click > Find Spawn Markers Nearby fills this.")]
    public List<Transform> spawnPoints = new List<Transform>();
    [Tooltip("Never spawns closer than this to the player.")]
    [Min(0f)] public float minDistanceFromPlayer = 3f;

    [Header("When")]
    [Tooltip("Starts spawning when the player comes this close to the spawner.")]
    [Min(0f)] public float activationRange = 12f;
    [Tooltip("Seconds after the player arrives before the first wave.")]
    [Min(0f)] public float firstSpawnDelay = 0.5f;
    [Tooltip("Seconds between waves.")]
    [Min(0.1f)] public float spawnInterval = 4f;
    [Tooltip("How many come out per wave.")]
    [Range(1, 20)] public int enemiesPerWave = 2;
    [Tooltip("Most enemies from this spawner alive at the same time.")]
    [Range(1, 50)] public int maxAlive = 5;
    [Tooltip("Most enemies this spawner makes in total (until it resets). 0 = no limit.")]
    [Min(0)] public int totalLimit = 0;

    [Header("Despawn")]
    [Tooltip("If the player gets further than this from the spawner, all its enemies disappear and it resets.")]
    [Min(1f)] public float despawnDistance = 25f;

    [Header("Look")]
    [Tooltip("Rocklings rise up out of the floor with smoke and rocks, the same way the Cinder Warden does " +
             "(timing/effects come from the Rockling's own 'Entrance' settings).")]
    public bool riseFromFloor = true;
    [Tooltip("Other enemy types (without their own rise): smoke and rocks burst where each one appears...")]
    public bool spawnEffect = true;
    [Tooltip("...and it pops up to full size over this many seconds.")]
    [Min(0f)] public float popTime = 0.35f;
    [Tooltip("Spawned enemies notice the player straight away.")]
    public bool alertOnSpawn = true;

    [Header("Events")]
    public UnityEvent onActivated;
    [Tooltip("When Total Limit is set: runs once every enemy it made has been defeated.")]
    public UnityEvent onAllDefeated;

    [Header("Live readout (while playing)")]
    [SerializeField] bool active;
    [SerializeField] int alive;
    [SerializeField] int spawnedTotal;

    readonly List<GameObject> spawned = new List<GameObject>();
    Transform player;
    float timer;
    bool defeatedFired;
    readonly RaycastHit[] hits = new RaycastHit[8];

    private void Awake()
    {
        // a scene enemy is only the original: hide it so it isn't in the level itself
        if (enemy && enemy.scene.IsValid()) enemy.SetActive(false);
        // same for a scene Rockling used only for its settings
        if (rocklingSettings && rocklingSettings.gameObject.scene.IsValid() && !rocklingSettings.transform.IsChildOf(transform))
            rocklingSettings.gameObject.SetActive(false);
    }

    private void Start()
    {
        var p = HudUtil.FindPlayer();
        if (p) player = p.transform;
        if (!enemy) Debug.LogWarning($"[Enemy Spawner] '{name}' has nothing to spawn: drag a Rockling into Enemy.", this);
        timer = firstSpawnDelay;
    }

    private void Update()
    {
        if (!player || !enemy) return;

        // forget enemies that died (they switch themselves off) or were removed
        for (int i = spawned.Count - 1; i >= 0; i--)
        {
            var e = spawned[i];
            if (e && e.activeSelf) continue;
            if (e) Destroy(e);
            spawned.RemoveAt(i);
        }
        alive = spawned.Count;

        float dist = Flat(player.position - transform.position);
        bool sameFloor = Mathf.Abs(player.position.y - transform.position.y) < 6f;

        // too far: clear out and reset so the area fills again next visit
        if (dist > despawnDistance || !sameFloor)
        {
            if (active || spawned.Count > 0) DespawnAll();
            return;
        }

        bool inRange = dist <= activationRange && sameFloor;
        if (inRange && !active)
        {
            active = true;
            timer = firstSpawnDelay;
            onActivated?.Invoke();
        }
        if (!active) return;

        if (totalLimit > 0 && spawnedTotal >= totalLimit && spawned.Count == 0 && !defeatedFired)
        {
            defeatedFired = true;
            onAllDefeated?.Invoke();
        }

        if (!inRange) return;                    // keeps its enemies, but only spawns while you're close
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = spawnInterval;

        int room = maxAlive - spawned.Count;
        if (totalLimit > 0) room = Mathf.Min(room, totalLimit - spawnedTotal);
        int count = Mathf.Min(enemiesPerWave, room);
        for (int i = 0; i < count; i++) SpawnOne();
    }

    // ------------------------------------------------------------------ spawning
    void SpawnOne()
    {
        if (!FindSpot(out Vector3 pos)) return;

        Vector3 look = player.position - pos; look.y = 0f;
        Quaternion rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;

        var go = Instantiate(enemy, pos, rot);
        go.name = enemy.name;

        Rockling r = go.GetComponent<Rockling>();
        if (!r && addRocklingScript)
        {
            // a plain model: build a full Rockling around it
            r = Rockling.BuildAround(go, rocklingSettings, pos, rot);
            go = r.gameObject;
        }
        else
        {
            go.SetActive(true);                  // the scene original is hidden, so its copies start hidden too
            if (r && rocklingSettings) r.CopySettingsFrom(rocklingSettings);
        }
        spawned.Add(go);
        spawnedTotal++;

        if (r)
        {
            // same entrance as the Cinder Warden: slides up out of the floor with smoke and rocks
            if (riseFromFloor) r.RiseFromFloor();
            if (alertOnSpawn) r.Alert();
        }
        else
        {
            // enemies without their own rise: burst + pop up instead
            if (spawnEffect) GroundBurstEffect.Spawn(pos, 0.7f, 0.5f, null, 6);
            if (popTime > 0f) StartCoroutine(Pop(go.transform));
        }
    }

    IEnumerator Pop(Transform t)
    {
        Vector3 full = t.localScale;
        for (float e = 0f; e < popTime && t; e += Time.deltaTime)
        {
            float k = e / popTime;
            t.localScale = full * Mathf.Lerp(0.1f, 1f, 1f - (1f - k) * (1f - k));
            yield return null;
        }
        if (t) t.localScale = full;
    }

    bool FindSpot(out Vector3 pos)
    {
        for (int tries = 0; tries < 12; tries++)
        {
            Vector3 p;
            var points = spawnPoints.FindAll(s => s);
            if (points.Count > 0) p = points[Random.Range(0, points.Count)].position;
            else
            {
                Vector2 c = Random.insideUnitCircle * spawnRadius;
                p = transform.position + new Vector3(c.x, 0f, c.y);
            }
            if (Flat(player.position - p) < minDistanceFromPlayer) continue;   // not on top of the player
            pos = OnFloor(p);
            return true;
        }
        pos = default;
        return false;
    }

    // drop the point onto the floor below/above it
    Vector3 OnFloor(Vector3 p)
    {
        Vector3 from = p + Vector3.up * 3f;
        int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].normal.y < 0.5f) continue;
            if (player && hits[i].collider.transform.IsChildOf(player)) continue;
            if (hits[i].collider.GetComponentInParent<Rockling>()) continue;
            if (hits[i].distance < best) best = hits[i].distance;
        }
        return best < float.MaxValue ? from + Vector3.down * best : p;
    }

    /// <summary>Removes every enemy from this spawner (in a puff) and resets it.</summary>
    public void DespawnAll()
    {
        foreach (var e in spawned)
        {
            if (!e) continue;
            if (e.activeSelf)
                PlaceholderSparkle.Spawn(e.transform.position + Vector3.up * 0.4f, Vector3.one * 0.6f,
                                         new Color(0.5f, 0.46f, 0.42f), Color.white, 15);
            Destroy(e);
        }
        spawned.Clear();
        alive = 0;
        spawnedTotal = 0;
        defeatedFired = false;
        active = false;
        timer = firstSpawnDelay;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    // ------------------------------------------------------------------ editor helpers
    [ContextMenu("Find Spawn Markers Nearby")]
    void FindMarkers()
    {
        spawnPoints.Clear();
        float range = Mathf.Max(spawnRadius, activationRange);
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.name.StartsWith("SPAWN_Enemy") && Flat(t.position - transform.position) <= range)
                spawnPoints.Add(t);
        Debug.Log($"[Enemy Spawner] Found {spawnPoints.Count} SPAWN_Enemy markers within {range:0.#} m.", this);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.9f);
        Gizmos.DrawWireCube(transform.position + Vector3.up * 0.5f, Vector3.one);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 p = transform.position;
        Gizmos.color = new Color(0.2f, 1f, 0.3f); Gizmos.DrawWireSphere(p, activationRange);     // starts here
        Gizmos.color = new Color(1f, 0.25f, 0.2f); Gizmos.DrawWireSphere(p, despawnDistance);    // clears beyond here
        Gizmos.color = Color.yellow;
        if (spawnPoints.Count > 0)
            foreach (var s in spawnPoints) { if (s) { Gizmos.DrawLine(p, s.position); Gizmos.DrawWireSphere(s.position, 0.4f); } }
        else Gizmos.DrawWireSphere(p, spawnRadius);
    }
}
