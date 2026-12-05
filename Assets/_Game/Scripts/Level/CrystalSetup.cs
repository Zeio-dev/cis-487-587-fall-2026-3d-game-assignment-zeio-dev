using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes every crystal collectible in one go. Add it to Dungeon_Map
/// (Add Component > Level > Crystal Setup) and it will:
///  - add Crystal Pickup to every object whose name starts with Name Prefix (COLLECTIBLE_Crystal_01, _02, ...)
///  - add Player Magic (the gauge) to the Player
///  - keep every crystal's Magic Amount / Collect Radius in sync with the values here
/// Runs as soon as it's added in the Editor (so you can tweak single crystals afterwards) and again when the game
/// starts, so crystals you add or duplicate later are picked up too.
/// </summary>
[AddComponentMenu("Level/Crystal Setup")]
public class CrystalSetup : MonoBehaviour
{
    [Tooltip("Every object whose name starts with this becomes a collectible crystal.")]
    public string namePrefix = "COLLECTIBLE_Crystal";

    [Header("Applied to every crystal")]
    [Tooltip("Magic each crystal restores (the gauge holds 100).")]
    [Min(0f)] public float magicRestore = 25f;
    [Tooltip("Ultimate gauge each crystal fills (the gauge holds 50).")]
    [Min(0f)] public float ultimateFill = 15f;
    [Tooltip("How close the player must get to collect one.")]
    [Min(0.1f)] public float collectRadius = 1.2f;
    [Tooltip("Collect even when the gauge is full (magic wasted). Off = crystals wait until you need them.")]
    public bool collectWhenFull = false;

    [Tooltip("Live readout: crystals found.")]
    [SerializeField] int crystalCount;

    private void Awake() => Apply(runtime: true);

#if UNITY_EDITOR
    private void Reset()
    {
        UnityEditor.EditorApplication.delayCall += () => { if (this) Apply(runtime: false); };
    }

    private void OnValidate()
    {
        if (Application.isPlaying) return;
        UnityEditor.EditorApplication.delayCall += () => { if (this) Apply(runtime: false); };
    }
#endif

    [ContextMenu("Apply To All Crystals")]
    void ApplyNow() => Apply(runtime: Application.isPlaying);

    void Apply(bool runtime)
    {
        List<GameObject> crystals = FindCrystals();
        crystalCount = crystals.Count;
        if (crystals.Count == 0)
        {
            Debug.LogWarning($"[Crystal Setup] No objects starting with '{namePrefix}' found.", this);
            return;
        }

        foreach (var c in crystals)
        {
            var pickup = GetOrAdd<CrystalPickup>(c, runtime);
            if (!Mathf.Approximately(pickup.magicRestore, magicRestore) ||
                !Mathf.Approximately(pickup.ultimateFill, ultimateFill) ||
                !Mathf.Approximately(pickup.collectRadius, collectRadius) ||
                pickup.collectWhenFull != collectWhenFull)
            {
                Record(pickup);
                pickup.magicRestore = magicRestore;
                pickup.ultimateFill = ultimateFill;
                pickup.collectRadius = collectRadius;
                pickup.collectWhenFull = collectWhenFull;
            }
        }

        // Give the player the gauge now, so it shows up in the Inspector to tweak
        var pm = FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
        if (pm) GetOrAdd<PlayerMagic>(pm.gameObject, runtime);
    }

    List<GameObject> FindCrystals()
    {
        var list = new List<GameObject>();
        // Under this object first (Dungeon_Map); if this sits elsewhere, search the whole scene
        var roots = GetComponentsInChildren<Transform>(true);
        foreach (var t in roots)
            if (t.name.StartsWith(namePrefix) && t.GetComponent<MeshRenderer>()) list.Add(t.gameObject);

        if (list.Count == 0)
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith(namePrefix) && t.GetComponent<MeshRenderer>()) list.Add(t.gameObject);
        return list;
    }

    static T GetOrAdd<T>(GameObject go, bool runtime) where T : Component
    {
        if (go.TryGetComponent(out T existing)) return existing;
#if UNITY_EDITOR
        if (!runtime) return UnityEditor.Undo.AddComponent<T>(go);
#endif
        return go.AddComponent<T>();
    }

    static void Record(Object o)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.Undo.RecordObject(o, "Crystal Setup");
            UnityEditor.EditorUtility.SetDirty(o);
        }
#endif
    }
}
