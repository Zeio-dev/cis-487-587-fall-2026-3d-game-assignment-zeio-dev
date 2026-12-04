using UnityEngine;

/// <summary>
/// One component that wires a key to its gate. Add it to Dungeon_Map
/// (Add Component > Level > Key & Gate Setup) and it will:
///  - find Key_Gold, Gate_KeyLocked and the Player automatically
///  - tag the Player as "Player" (the key and gate find the player by that tag)
///  - add Key Pickup to the key and Key Locked Gate to the gate
///  - keep both using the same Key Id
/// It does this as soon as it's added in the Editor (so you can tweak the added components
/// in the Inspector) and again when the game starts, in case anything was missed.
/// </summary>
[AddComponentMenu("Level/Key & Gate Setup")]
public class KeyGateSetup : MonoBehaviour
{
    [Header("What to link")]
    [Tooltip("The key object. Left empty = finds an object named Key Name.")]
    public GameObject key;
    public string keyName = "Key_Gold";

    [Tooltip("The gate it opens. Left empty = finds an object named Gate Name.")]
    public GameObject gate;
    public string gateName = "Gate_KeyLocked";

    [Tooltip("The player. Left empty = the object with Player Movement on it.")]
    public GameObject player;

    [Header("Settings")]
    [Tooltip("Shared by the key and the gate; changing it here updates both.")]
    public string keyId = "Gold";

    [Tooltip("Set the player's Tag to 'Player' (needed for the key and gate to find it).")]
    public bool tagPlayer = true;

    // ---------------------------------------------------------------- runtime backup
    // Awake runs before any Start, so the key/gate scripts added here still start up normally
    private void Awake()
    {
        FindReferences();
        Apply(runtime: true);
    }

    // ---------------------------------------------------------------- editor
#if UNITY_EDITOR
    private void Reset()
    {
        FindReferences();
        // Unity doesn't allow adding components from inside Reset/OnValidate: do it right after
        UnityEditor.EditorApplication.delayCall += () => { if (this) Apply(runtime: false); };
    }

    private void OnValidate()
    {
        if (Application.isPlaying) return;
        UnityEditor.EditorApplication.delayCall += () => { if (this) Apply(runtime: false); };
    }
#endif

    [ContextMenu("Find References + Apply")]
    void FindAndApply()
    {
        FindReferences();
        Apply(runtime: Application.isPlaying);
    }

    void FindReferences()
    {
        if (!key) key = FindByName(keyName);
        if (!gate) gate = FindByName(gateName);
        if (!player)
        {
            var pm = FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
            if (pm) player = pm.gameObject;
        }
    }

    void Apply(bool runtime)
    {
        if (tagPlayer && player && !player.CompareTag("Player"))
        {
            Record(player, "Tag Player");
            player.tag = "Player";
        }

        if (key)
        {
            var pickup = GetOrAdd<KeyPickup>(key, runtime);
            if (pickup.keyId != keyId) { Record(pickup, "Set Key Id"); pickup.keyId = keyId; }
        }
        else Debug.LogWarning($"[Key & Gate Setup] No key found (looked for '{keyName}').", this);

        if (gate)
        {
            var lockedGate = GetOrAdd<KeyLockedGate>(gate, runtime);
            if (lockedGate.keyId != keyId)
            {
                Record(lockedGate, "Set Key Id");
                lockedGate.keyId = keyId;
                lockedGate.lockedPromptText = $"Locked - needs the {keyId} Key";
            }
        }
        else Debug.LogWarning($"[Key & Gate Setup] No gate found (looked for '{gateName}').", this);
    }

    T GetOrAdd<T>(GameObject go, bool runtime) where T : Component
    {
        if (go.TryGetComponent(out T existing)) return existing;
#if UNITY_EDITOR
        if (!runtime) return UnityEditor.Undo.AddComponent<T>(go);
#endif
        return go.AddComponent<T>();
    }

    static void Record(Object o, string label)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.Undo.RecordObject(o, label);
            UnityEditor.EditorUtility.SetDirty(o);
        }
#endif
    }

    // Looks under this object first (e.g. inside Dungeon_Map), then the whole scene
    GameObject FindByName(string n)
    {
        if (string.IsNullOrEmpty(n)) return null;
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == n) return t.gameObject;
        return GameObject.Find(n);
    }
}
