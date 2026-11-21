using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click versions of SETUP_GUIDE.md sections 1 (layers) and 2 (player).
/// Menu: Tools > Game Setup. Everything is undoable (Ctrl+Z).
/// </summary>
public static class PlayerSetupWizard
{
    const string DefaultModelPath =
        "Assets/Kevin Iglesias/Human Animations/Unity Demo Scenes/Human Basic Motions/Prefabs/Human_BasicMotionsDummy_M.prefab";

    static readonly (string name, int preferredIndex)[] RequiredLayers =
    {
        ("Player", 8), ("Enemy", 9), ("Environment", 10),
    };

    // Removed in this order (dependents before what they require)
    static readonly string[] ConflictingScripts =
    {
        "ThirdPersonController", "FirstPersonController", "BasicRigidBodyPush",
        "StarterAssetsInputs", "PlayerInput", "HumanBasicMotionsDemo",
    };

    // ------------------------------------------------------------------ Section 1

    [MenuItem("Tools/Game Setup/1. Create Layers + Collision Matrix")]
    public static void SetupLayers()
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("layers");

        foreach (var (layerName, preferred) in RequiredLayers)
        {
            if (LayerMask.NameToLayer(layerName) >= 0) continue;

            int slot = IsEmpty(layers, preferred) ? preferred : -1;
            for (int i = 8; slot < 0 && i < 32; i++) if (IsEmpty(layers, i)) slot = i;
            if (slot < 0) { Debug.LogError($"No free layer slot for '{layerName}'."); continue; }

            layers.GetArrayElementAtIndex(slot).stringValue = layerName;
            Debug.Log($"[Game Setup] Added layer '{layerName}' at index {slot}.");
        }
        tagManager.ApplyModifiedProperties();

        int player = LayerMask.NameToLayer("Player");
        int enemy = LayerMask.NameToLayer("Enemy");
        int env = LayerMask.NameToLayer("Environment");
        if (player < 0 || enemy < 0 || env < 0) return;

        // Written to the settings asset (not just Physics.IgnoreLayerCollision) so it is saved with the project
        var dynamics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset")[0]);
        var matrix = dynamics.FindProperty("m_LayerCollisionMatrix");
        SetCollision(matrix, player, enemy, true);    // player can't walk through enemies
        SetCollision(matrix, player, env, true);
        SetCollision(matrix, enemy, env, true);
        SetCollision(matrix, enemy, enemy, false);    // NavMesh avoidance handles spacing
        dynamics.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
    }

    static void SetCollision(SerializedProperty matrix, int a, int b, bool collide)
    {
        SetBit(matrix.GetArrayElementAtIndex(a), b, collide);
        SetBit(matrix.GetArrayElementAtIndex(b), a, collide);
    }

    static void SetBit(SerializedProperty row, int bit, bool on)
    {
        uint v = row.uintValue;
        v = on ? v | (1u << bit) : v & ~(1u << bit);
        row.uintValue = v;
    }

    static bool IsEmpty(SerializedProperty layers, int i) =>
        string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue);

    // ------------------------------------------------------------------ Section 2

    [MenuItem("Tools/Game Setup/2. Set Up Player (selected model, or default dummy)")]
    public static void SetupPlayer()
    {
        SetupLayers();
        int playerLayer = LayerMask.NameToLayer("Player");
        int enemyLayer = LayerMask.NameToLayer("Enemy");

        Undo.SetCurrentGroupName("Set Up Player");
        int undoGroup = Undo.GetCurrentGroup();

        GameObject root = ResolveRoot();
        if (root == null) return;

        var log = new List<string>();

        // 3. Remove anything that fights PlayerController
        RemoveConflicts(root, log);

        // 1. Name / tag / layer
        Undo.RecordObject(root, "Set Up Player");
        root.name = "Player";
        root.tag = "Player";
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            Undo.RecordObject(t.gameObject, "Set Up Player");
            t.gameObject.layer = playerLayer;
        }

        // 2. Components
        var cc = GetOrAdd<CharacterController>(root);
        FitCharacterController(root, cc);
        GetOrAdd<Health>(root);
        GetOrAdd<PlayerInputReader>(root);
        var controller = GetOrAdd<PlayerController>(root);
        var combat = GetOrAdd<PlayerCombat>(root);

        var so = new SerializedObject(combat);
        so.FindProperty("enemyMask").intValue = 1 << enemyLayer;
        so.ApplyModifiedProperties();

        if (Camera.main)
        {
            so = new SerializedObject(controller);
            so.FindProperty("cameraTransform").objectReferenceValue = Camera.main.transform;
            so.ApplyModifiedProperties();
        }

        // Scripts move the character; root motion would double the movement
        foreach (var anim in root.GetComponentsInChildren<Animator>(true))
        {
            Undo.RecordObject(anim, "Set Up Player");
            anim.applyRootMotion = false;
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);

        Debug.Log("[Game Setup] Player ready." +
                  (log.Count > 0 ? " Removed: " + string.Join(", ", log) : "") +
                  $"\nCharacterController height {cc.height:0.00}, radius {cc.radius:0.00}. Save the scene (Ctrl+S).", root);
    }

    /// <summary>
    /// Selected object tagged Player / already set up  -> configure it.
    /// Selected other scene object                       -> treat it as the model, wrap it in a new "Player" root.
    /// Nothing selected                                  -> existing Player in scene, else spawn the default dummy.
    /// </summary>
    static GameObject ResolveRoot()
    {
        var sel = Selection.activeGameObject;
        bool selInScene = sel && sel.scene.IsValid();

        if (selInScene && (sel.CompareTag("Player") || sel.GetComponent<PlayerController>()))
            return sel;

        if (selInScene)
            return WrapModel(sel);

        var existing = GameObject.FindWithTag("Player");
        if (existing && existing.GetComponent<PlayerController>()) return existing;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultModelPath);
        if (!prefab)
        {
            EditorUtility.DisplayDialog("Set Up Player",
                "Select your character model in the scene first, then run this again.", "OK");
            return null;
        }
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, EditorSceneManager.GetActiveScene());
        Undo.RegisterCreatedObjectUndo(model, "Set Up Player");
        model.transform.position = Vector3.zero;
        return WrapModel(model);
    }

    static GameObject WrapModel(GameObject model)
    {
        // If the model is a nested piece of a prefab, wrap its outermost prefab root instead
        var outer = PrefabUtility.GetOutermostPrefabInstanceRoot(model);
        if (outer) model = outer;

        var root = new GameObject("Player");
        Undo.RegisterCreatedObjectUndo(root, "Set Up Player");
        SceneManagerMoveTo(root, model);
        root.transform.SetPositionAndRotation(model.transform.position, Quaternion.Euler(0f, model.transform.eulerAngles.y, 0f));
        if (model.transform.parent) Undo.SetTransformParent(root.transform, model.transform.parent, "Set Up Player");

        Undo.SetTransformParent(model.transform, root.transform, "Set Up Player");
        Undo.RecordObject(model.transform, "Set Up Player");
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        return root;
    }

    static void SceneManagerMoveTo(GameObject go, GameObject sameSceneAs)
    {
        if (go.scene != sameSceneAs.scene)
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, sameSceneAs.scene);
    }

    static void RemoveConflicts(GameObject root, List<string> log)
    {
        foreach (string typeName in ConflictingScripts)
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m && m.GetType().Name == typeName))
            {
                log.Add($"{typeName} ({mb.gameObject.name})");
                Undo.DestroyObjectImmediate(mb);
            }

        foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true))
        {
            log.Add($"Rigidbody ({rb.gameObject.name})");
            Undo.DestroyObjectImmediate(rb);
        }

        // Colliders on the model would collide with / snag the CharacterController
        foreach (var col in root.GetComponentsInChildren<Collider>(true))
        {
            if (col.gameObject == root) continue;
            log.Add($"{col.GetType().Name} ({col.gameObject.name})");
            Undo.DestroyObjectImmediate(col);
        }

        // A non-CharacterController collider on the root itself (e.g. a CapsuleCollider) is redundant too
        foreach (var col in root.GetComponents<Collider>())
        {
            if (col is CharacterController) continue;
            log.Add($"{col.GetType().Name} ({root.name})");
            Undo.DestroyObjectImmediate(col);
        }
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c ? c : Undo.AddComponent<T>(go);
    }

    /// <summary>Guide values (h 1.8, r 0.35), scaled to the model's real height when it can be measured.</summary>
    static void FitCharacterController(GameObject root, CharacterController cc)
    {
        float height = 1.8f;
        var renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            float measured = b.max.y - root.transform.position.y;
            if (measured > 0.5f && measured < 5f) height = measured;
        }

        Undo.RecordObject(cc, "Set Up Player");
        cc.height = height;
        cc.radius = Mathf.Clamp(height * 0.195f, 0.25f, 0.6f);
        cc.center = new Vector3(0f, height * 0.5f, 0f);
        cc.stepOffset = Mathf.Min(0.3f, height * 0.25f);
        cc.slopeLimit = 45f;
        cc.skinWidth = 0.05f;
        cc.minMoveDistance = 0f;
    }
}
