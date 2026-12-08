using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Locks the player into the boss arena until the Abyss Drake is defeated:
///   - when the player walks onto Room_05_BossArena_Floor (a little past the entrance),
///       Gate_BossEntrance rises back up (solid again) and Corridor_04_ToBoss_Floor sinks away, so there's no way out
///   - when the Abyss Drake dies, the gate sinks open again, the corridor floor rises back into place
///     and Gate_BossExit (the arena's far gate) sinks open too
///   - if the player dies during the fight, everything resets (gate open, floor back, drake back to full HP),
///     so they can come back from the respawn point and try again
/// Finds every piece by name, so it works on the dungeon map as-is. It's added automatically when the scene has
/// Room_05_BossArena_Floor (or Tools > Game Setup > Add Boss Arena Lock, which also saves it in the scene).
/// If the scene has no AbyssDrake yet, the drake (the Maya model, with HP) is placed on SPAWN_Boss.
/// Its attacks (teleport, meteor rain, abyss orbs) are in AbyssDrakeAI.
/// </summary>
[AddComponentMenu("Level/Boss Arena Lock")]
public class BossArenaLock : MonoBehaviour
{
    [Header("Pieces (found by name when empty)")]
    public Transform arenaFloor;
    public Transform exitFloor;
    public GameObject gate;
    [Tooltip("The arena's far gate: stays shut until the boss is defeated, then sinks open. Empty = Gate_BossExit.")]
    public GameObject exitGate;
    [Tooltip("The boss to defeat. Empty = the object named AbyssDrake (a stand-in is made if there isn't one).")]
    public Health boss;

    [Header("Names")]
    public string arenaFloorName = "Room_05_BossArena_Floor";
    public string exitFloorName = "Corridor_04_ToBoss_Floor";
    public string gateName = "Gate_BossEntrance";
    public string exitGateName = "Gate_BossExit";
    public string bossName = "AbyssDrake";
    public string bossSpawnName = "SPAWN_Boss";

    [Header("Lock")]
    [Tooltip("How far inside the arena floor's edge the player must be before it locks (so the gate never closes on them).")]
    [Min(0f)] public float enterMargin = 2.5f;
    [Tooltip("How far the corridor floor sinks.")]
    [Min(0.5f)] public float floorDrop = 8f;
    [Min(0.1f)] public float floorMoveSeconds = 1.2f;
    [Tooltip("When the player dies mid-fight: open up again and heal the boss to full.")]
    public bool resetOnPlayerDeath = true;

    [Header("Stand-in drake (only if the scene has no AbyssDrake)")]
    [Tooltip("The Abyss Drake model (Assets/_Game/Enemies/Dragon/AbyssDrake.fbx). Filled in automatically in the editor.")]
    public GameObject drakeModel;
    [Min(1f)] public float drakeHealth = 600f;
    [Min(1f)] public float drakeHeight = 5.5f;

    [Header("Events")]
    public UnityEvent onLocked;
    public UnityEvent onUnlocked;

    public bool Locked { get; private set; }
    public bool Defeated { get; private set; }

    Transform player;
    SealedGate sealedGate, exitSealedGate;
    Transform movingFloor;       // a movable copy of the (static-batched) corridor floor
    Vector3 floorUp, floorDown;
    Coroutine floorMove;

    // ===================================================================== auto setup
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        if (FindAnyObjectByType<BossArenaLock>()) return;
        if (!GameObject.Find("Room_05_BossArena_Floor")) return;
        new GameObject("Boss Arena Lock").AddComponent<BossArenaLock>();
    }

#if UNITY_EDITOR
    const string DrakePath = "Assets/_Game/Enemies/Dragon/AbyssDrake.fbx";
    private void OnValidate()
    {
        if (!drakeModel) drakeModel = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DrakePath);
    }
#endif

    private void Start()
    {
#if UNITY_EDITOR
        if (!drakeModel) drakeModel = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(DrakePath);
#endif
        if (!arenaFloor) arenaFloor = Find(arenaFloorName);
        if (!exitFloor) exitFloor = Find(exitFloorName);
        if (!gate) { var g = Find(gateName); if (g) gate = g.gameObject; }
        if (gate && !gate.TryGetComponent(out sealedGate)) sealedGate = gate.AddComponent<SealedGate>();
        if (!exitGate) { var g = Find(exitGateName); if (g) exitGate = g.gameObject; }
        if (exitGate && !exitGate.TryGetComponent(out exitSealedGate)) exitSealedGate = exitGate.AddComponent<SealedGate>();
        if (!arenaFloor) { Debug.LogWarning($"[Boss Arena Lock] No '{arenaFloorName}' in the scene.", this); enabled = false; return; }

        if (!boss) boss = FindBoss();
        if (!boss) boss = SpawnStandIn();
        if (boss) boss.Died += OnBossDied;

        // radiant royal hall (white marble, gold emblem, soft white light) and a black, red-eyed drake
        if (!FindAnyObjectByType<ArenaRadiance>())
        {
            var radiance = gameObject.AddComponent<ArenaRadiance>();
            radiance.arenaFloor = arenaFloor;
        }
        if (boss)
        {
            var drakeRoot = boss.GetComponentInParent<AbyssDrakeStandIn>();
            AbyssDrakeLook.Apply(drakeRoot ? drakeRoot.gameObject : boss.gameObject);
            if (!boss.GetComponent<AbyssDrakeAI>()) boss.gameObject.AddComponent<AbyssDrakeAI>();
        }

        var p = HudUtil.FindPlayer();
        if (p)
        {
            player = p.transform;
            var death = PlayerDeath.On(p);
            death.Died += OnPlayerDied;
        }
    }

    static Transform Find(string name)
    {
        var go = GameObject.Find(name);
        return go ? go.transform : null;
    }

    Health FindBoss()
    {
        var go = GameObject.Find(bossName);
        if (!go)
            foreach (var h in FindObjectsByType<Health>())
                if (h.name.StartsWith(bossName)) { go = h.gameObject; break; }
        if (!go)    // a drake model placed in the scene by hand (no Health yet), e.g. "AbyssDrake (1)"
            foreach (var t in FindObjectsByType<Transform>())
                if (t.name.StartsWith(bossName) && (!t.parent || !t.parent.name.StartsWith(bossName))) { go = t.gameObject; break; }
        if (!go) return null;
        var hp = go.GetComponentInChildren<Health>();
        if (!hp) hp = go.GetComponentInParent<Health>();
        // use the drake that's already there instead of spawning a second one
        return hp ? hp : AbyssDrakeStandIn.Adopt(go, drakeHealth);
    }

    // ===================================================================== lock / unlock
    private void Update()
    {
        if (!player) { var p = HudUtil.FindPlayer(); if (p) player = p.transform; return; }
        if (Locked || Defeated) return;
        if (PlayerDeath.On(player.gameObject).IsDead) return;
        if (InsideArena(player.position)) Lock();
    }

    bool InsideArena(Vector3 p)
    {
        Bounds b = BoundsOf(arenaFloor);
        b.Expand(new Vector3(-enterMargin * 2f, 0f, -enterMargin * 2f));
        return p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z
               && p.y > b.min.y - 1f && p.y < b.max.y + 8f;
    }

    static Bounds BoundsOf(Transform t)
    {
        var c = t.GetComponentInChildren<Collider>();
        if (c) return c.bounds;
        var r = t.GetComponentInChildren<Renderer>();
        return r ? r.bounds : new Bounds(t.position, Vector3.one * 20f);
    }

    [ContextMenu("Test: Lock")]
    public void Lock()
    {
        if (Locked || Defeated) return;
        Locked = true;
        if (sealedGate) sealedGate.Close();
        MoveExitFloor(down: true);
        CameraShake.Shake(0.3f, 0.8f);
        onLocked?.Invoke();
    }

    [ContextMenu("Test: Unlock")]
    public void Unlock()
    {
        if (!Locked) return;
        Locked = false;
        if (sealedGate) sealedGate.Open();
        MoveExitFloor(down: false);
        onUnlocked?.Invoke();
    }

    void OnBossDied(Health _)
    {
        Defeated = true;
        Unlock();
        if (exitSealedGate) exitSealedGate.Open();     // the way onward
    }

    void OnPlayerDied()
    {
        if (!resetOnPlayerDeath || !Locked || Defeated) return;
        StartCoroutine(ResetAfterDeath());
    }

    IEnumerator ResetAfterDeath()
    {
        yield return new WaitForSeconds(1f);
        Unlock();
        if (boss && !boss.IsDead) boss.SetMaxHealth(boss.Max, refill: true);   // the drake gets its health back
    }

    // ===================================================================== the corridor floor
    // Floors are static-batched (their visible mesh can't move at runtime), so the first time it moves the floor
    // is swapped for a movable copy with the same mesh, materials and collision.
    void MoveExitFloor(bool down)
    {
        if (!exitFloor) return;
        if (!movingFloor && !MakeMovable()) return;
        if (floorMove != null) StopCoroutine(floorMove);
        floorMove = StartCoroutine(SlideFloor(down ? floorDown : floorUp));
    }

    bool MakeMovable()
    {
        var mc = exitFloor.GetComponent<MeshCollider>();
        var mr = exitFloor.GetComponent<MeshRenderer>();
        Mesh mesh = mc ? mc.sharedMesh : null;
        if (!mesh && exitFloor.TryGetComponent(out MeshFilter mf) && !mf.sharedMesh.name.StartsWith("Combined Mesh")) mesh = mf.sharedMesh;
        if (!mesh || !mr) { Debug.LogWarning("[Boss Arena Lock] The corridor floor has no mesh to move.", exitFloor); return false; }

        var go = new GameObject(exitFloor.name + " (moving)");
        go.transform.SetParent(exitFloor.parent, false);
        go.transform.localPosition = exitFloor.localPosition;
        go.transform.localRotation = exitFloor.localRotation;
        go.transform.localScale = exitFloor.localScale;
        go.layer = exitFloor.gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = mr.sharedMaterials;
        r.shadowCastingMode = mr.shadowCastingMode;
        r.receiveShadows = mr.receiveShadows;
        var col = go.AddComponent<MeshCollider>();
        col.sharedMesh = mesh;
        var body = go.AddComponent<Rigidbody>();      // kinematic: moving it doesn't rebuild the static physics scene
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;

        mr.enabled = false;
        if (mc) mc.enabled = false;
        movingFloor = go.transform;
        floorUp = movingFloor.position;
        floorDown = floorUp + Vector3.down * floorDrop;
        return true;
    }

    IEnumerator SlideFloor(Vector3 to)
    {
        var body = movingFloor.GetComponent<Rigidbody>();
        Vector3 from = movingFloor.position;
        for (float t = 0f; t < floorMoveSeconds; t += Time.deltaTime)
        {
            float k = t / floorMoveSeconds;
            k = k * k * (3f - 2f * k);
            Vector3 p = Vector3.Lerp(from, to, k);
            if (body) body.MovePosition(p); else movingFloor.position = p;
            yield return null;
        }
        if (body) body.MovePosition(to);
        movingFloor.position = to;
        floorMove = null;
    }

    // ===================================================================== stand-in drake
    Health SpawnStandIn()
    {
        if (!drakeModel) { Debug.LogWarning("[Boss Arena Lock] No AbyssDrake in the scene and no drake model to place; the arena will never unlock.", this); return null; }
        Transform spawn = Find(bossSpawnName);
        Vector3 pos = spawn ? spawn.position : BoundsOf(arenaFloor).center;
        pos = EnemyFinder.Ground(pos, 3f, 10f);
        Vector3 toEntrance = (gate ? gate.transform.position : (exitFloor ? exitFloor.position : pos + Vector3.back)) - pos;
        toEntrance.y = 0f;
        Quaternion rot = toEntrance.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toEntrance) : Quaternion.identity;
        return AbyssDrakeStandIn.Create(drakeModel, pos, rot, drakeHeight, drakeHealth, bossName);
    }

    // boss health bar while the fight is on
    private void OnGUI()
    {
        if (!Locked || !boss || boss.IsDead || PauseMenu.IsPaused) return;
        float w = Mathf.Min(720f, Screen.width * 0.5f), h = 22f;
        var r = new Rect((Screen.width - w) * 0.5f, Screen.height - 120f, w, h);
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 20 };
        style.normal.textColor = Color.white;
        bool shielded = boss.TryGetComponent(out AbyssDrakeShield ward) && ward.Active;
        GUI.Label(new Rect(r.x, r.y - 28f, w, 26f), shielded ? $"ABYSS DRAKE  -  SHIELDED {ward.TimeLeft:0.0}" : "ABYSS DRAKE", style);
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                        shielded ? new Color(0.75f, 0.6f, 1f, 0.9f) : new Color(0f, 0f, 0f, 0.7f), 0f, 0f);
        var fill = new Rect(r.x + 3f, r.y + 3f, (w - 6f) * boss.Normalized, h - 6f);
        GUI.DrawTexture(fill, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                        shielded ? new Color(0.35f, 0.3f, 0.45f) : new Color(0.55f, 0.25f, 0.85f), 0f, 0f);
    }
}

/// <summary>
/// The Abyss Drake's body: the Maya model with HP and a body to hit (its attacks are in AbyssDrakeAI).
/// When defeated it sinks into the floor and drops crystals.
/// </summary>
[AddComponentMenu("")]
public class AbyssDrakeStandIn : MonoBehaviour
{
    Health health;
    float sinkStart = -1f;

    public static Health Create(GameObject model, Vector3 pos, Quaternion rot, float height, float hp, string name)
    {
        var root = new GameObject(name);
        root.transform.SetPositionAndRotation(pos, rot);
        var body = Instantiate(model, root.transform);
        body.name = "Model";
        body.transform.localPosition = Vector3.zero;
        body.transform.localRotation = Quaternion.identity;

        // fit to the height, feet on the floor
        Bounds b = RendererBounds(body.transform, pos);
        if (b.size.y > 0.01f) body.transform.localScale *= height / b.size.y;
        b = RendererBounds(body.transform, pos);
        body.transform.position += Vector3.up * (pos.y - b.min.y);
        return Setup(root, hp);
    }

    /// <summary>Turns a drake model that's already in the scene into the boss (hitbox + HP), keeping its size and place.</summary>
    public static Health Adopt(GameObject drake, float hp) => Setup(drake, hp);

    static Health Setup(GameObject root, float hp)
    {
        Bounds b = RendererBounds(root.transform, root.transform.position);

        // one solid hitbox around the body (a bit narrower than the wingspan)
        if (!root.TryGetComponent(out BoxCollider box)) box = root.AddComponent<BoxCollider>();
        box.center = root.transform.InverseTransformPoint(b.center);
        Vector3 local = root.transform.InverseTransformVector(b.size);
        box.size = new Vector3(Mathf.Abs(local.x) * 0.6f, Mathf.Abs(local.y), Mathf.Abs(local.z) * 0.8f);

        var h = root.AddComponent<Health>();
        h.SetMaxHealth(hp);
        var d = root.AddComponent<AbyssDrakeStandIn>();
        d.health = h;
        h.Died += _ => d.Die();
        h.Damaged += hit => PlaceholderSparkle.Spawn(hit.point, Vector3.one * 0.8f, new Color(0.6f, 0.3f, 0.9f), Color.white, 10);
        if (!root.GetComponent<AbyssDrakeAI>()) root.AddComponent<AbyssDrakeAI>();     // teleports, meteors, abyss orbs
        return h;
    }

    static Bounds RendererBounds(Transform t, Vector3 fallback)
    {
        bool any = false;
        var b = new Bounds(fallback, Vector3.one);
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    void Die()
    {
        sinkStart = Time.time;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        Vector3 c0 = transform.position + Vector3.up * 2f;
        PlaceholderSparkle.Spawn(c0, new Vector3(5f, 4f, 5f), new Color(0.6f, 0.3f, 0.9f), Color.white, 200);
        ShockwaveRing.Spawn(transform.position + Vector3.up * 0.05f, 7f, new Color(0.6f, 0.3f, 0.9f), 0.7f);
        CameraShake.Shake(0.5f, 1f);
        LootCrystal.Roll(transform.position + Vector3.up, 1f, 5);
        PlayerUltimate.GiveFull();
    }

    private void Update()
    {
        if (sinkStart < 0f) return;
        float t = Time.time - sinkStart;
        transform.position += Vector3.down * Time.deltaTime * Mathf.Lerp(0.3f, 2.5f, t / 3f);
        if (t > 4f) Destroy(gameObject);
    }
}
