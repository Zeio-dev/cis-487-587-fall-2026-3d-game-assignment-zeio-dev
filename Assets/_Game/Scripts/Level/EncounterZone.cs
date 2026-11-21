using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Classic dungeon room: when the player walks in, gates close and the room's enemies wake up
/// (and/or are spawned). When every enemy is dead the gates open and onCleared fires.
///
/// Setup: put a BoxCollider (Is Trigger) covering the room on this object.
/// Enemies placed in the room should have "Start Active" unticked on EnemyAI.
/// Gates = any GameObjects with colliders (walls, barriers); they are enabled while the fight is on.
/// </summary>
[RequireComponent(typeof(Collider))]
public class EncounterZone : MonoBehaviour
{
    [SerializeField] List<EnemyAI> enemies = new List<EnemyAI>();

    [Header("Optional spawning")]
    [SerializeField] EnemyAI[] spawnPrefabs;
    [SerializeField] Transform[] spawnPoints;

    [Header("Gates")]
    [SerializeField] GameObject[] gates;

    public UnityEvent onStarted;
    public UnityEvent onCleared;

    bool started, cleared;
    int alive;

    void Reset() => GetComponent<Collider>().isTrigger = true;

    void Awake()
    {
        SetGates(false);
    }

    // CharacterController counts as a physics body for trigger events, so this fires for the player.
    void OnTriggerEnter(Collider other)
    {
        if (started || !other.CompareTag("Player")) return;
        Begin();
    }

    public void Begin()
    {
        started = true;
        SetGates(true);

        if (spawnPrefabs != null && spawnPoints != null)
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                if (spawnPrefabs.Length == 0) break;
                var prefab = spawnPrefabs[i % spawnPrefabs.Length];
                var e = Instantiate(prefab, spawnPoints[i].position, spawnPoints[i].rotation);
                enemies.Add(e);
            }

        foreach (var e in enemies)
        {
            if (!e) continue;
            alive++;
            e.Health.Died += OnEnemyDied;
            e.Activate(true);
        }

        onStarted?.Invoke();
        if (alive == 0) Clear();
    }

    void OnEnemyDied(Health h)
    {
        h.Died -= OnEnemyDied;
        alive--;
        if (alive <= 0) Clear();
    }

    void Clear()
    {
        if (cleared) return;
        cleared = true;
        SetGates(false);
        onCleared?.Invoke();
    }

    void SetGates(bool closed)
    {
        if (gates == null) return;
        foreach (var g in gates) if (g) g.SetActive(closed);
    }

    void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (!box) return;
        Gizmos.color = cleared ? new Color(0, 1, 0, 0.15f) : new Color(1, 0.3f, 0, 0.15f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(box.center, box.size);
    }
}
