using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Builds the first-person rig from the tutorial:
///
///   CameraHolder
///     PlayerCam      (Camera + PlayerCam script)
///   Player
///     PlayerObj      (Capsule, CapsuleCollider w/ NoFriction)
///     Orientation    (stores the direction you're facing)
///     CameraPos      (where the camera sits)
///
/// Menu: Tools > Game Setup > First-Person Rig. Undoable with Ctrl+Z.
/// </summary>
public static class FirstPersonRigSetup
{
    const string LayerName = "whatIsPlayer";
    const string NoFrictionPath = "Assets/_Game/Materials/NoFriction.physicMaterial";

    [MenuItem("Tools/Game Setup/First-Person Rig (PlayerCam)")]
    public static void Build()
    {
        if (GameObject.Find("CameraHolder"))
        {
            // Rig already built by an earlier version of this tool: just add what's missing
            WireExistingRig();
            return;
        }

        int layer = EnsureLayer(LayerName);
        if (layer < 0) return;
        PhysicsMaterial noFriction = EnsureNoFrictionMaterial();

        Undo.SetCurrentGroupName("Build First-Person Rig");
        int undoGroup = Undo.GetCurrentGroup();

        // ---------------------------------------------------------------- Player
        GameObject player = GameObject.Find("Player");
        Material bodyMaterial = null;
        Vector3 spawn = new Vector3(0f, 1f, 0f);

        if (player)
        {
            spawn = player.transform.position;
            // The old cube becomes an empty root; its visuals/collider move to PlayerObj as a capsule
            var oldRenderer = player.GetComponent<MeshRenderer>();
            if (oldRenderer) bodyMaterial = oldRenderer.sharedMaterial;
            foreach (var c in player.GetComponents<Collider>()) Undo.DestroyObjectImmediate(c);
            if (oldRenderer) Undo.DestroyObjectImmediate(oldRenderer);
            var oldFilter = player.GetComponent<MeshFilter>();
            if (oldFilter) Undo.DestroyObjectImmediate(oldFilter);
        }
        else
        {
            player = new GameObject("Player");
            Undo.RegisterCreatedObjectUndo(player, "Build First-Person Rig");
        }
        Undo.RecordObject(player.transform, "Build First-Person Rig");
        player.transform.SetPositionAndRotation(spawn, Quaternion.identity);
        SetupRigidbody(player);

        // PlayerObj: capsule body
        GameObject playerObj = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        Undo.RegisterCreatedObjectUndo(playerObj, "Build First-Person Rig");
        playerObj.name = "PlayerObj";
        Parent(playerObj, player, Vector3.zero);
        playerObj.layer = layer;
        var capsule = playerObj.GetComponent<CapsuleCollider>();
        capsule.sharedMaterial = noFriction;
        capsule.radius = 0.5f;
        capsule.height = 2f;
        capsule.center = Vector3.zero;
        if (bodyMaterial) playerObj.GetComponent<MeshRenderer>().sharedMaterial = bodyMaterial;

        // Orientation: stores the direction you're facing
        GameObject orientation = new GameObject("Orientation");
        Undo.RegisterCreatedObjectUndo(orientation, "Build First-Person Rig");
        Parent(orientation, player, Vector3.zero);
        orientation.layer = layer;

        // CameraPos: where the camera sits
        GameObject cameraPos = new GameObject("CameraPos");
        Undo.RegisterCreatedObjectUndo(cameraPos, "Build First-Person Rig");
        Parent(cameraPos, player, new Vector3(0f, 0.2f, 0f));
        cameraPos.layer = layer;

        // ---------------------------------------------------------------- Camera
        GameObject cameraHolder = new GameObject("CameraHolder");
        Undo.RegisterCreatedObjectUndo(cameraHolder, "Build First-Person Rig");
        cameraHolder.transform.position = cameraPos.transform.position;

        Camera cam = Camera.main;
        GameObject playerCam;
        if (cam)
        {
            playerCam = cam.gameObject;
            Undo.RecordObject(playerCam, "Build First-Person Rig");
            playerCam.name = "PlayerCam";
        }
        else
        {
            playerCam = new GameObject("PlayerCam", typeof(Camera), typeof(AudioListener));
            Undo.RegisterCreatedObjectUndo(playerCam, "Build First-Person Rig");
            playerCam.tag = "MainCamera";
        }
        Parent(playerCam, cameraHolder, Vector3.zero);

        var camScript = playerCam.GetComponent<PlayerCam>();
        if (!camScript) camScript = Undo.AddComponent<PlayerCam>(playerCam);
        Undo.RecordObject(camScript, "Build First-Person Rig");
        camScript.sensX = 400f;
        camScript.sensY = 400f;
        camScript.orientation = orientation.transform;

        // CameraHolder is separate from Player and follows CameraPos by proxy
        SetupMoveCamera(cameraHolder, cameraPos.transform);

        // Ordering in the Hierarchy to match the tutorial
        cameraHolder.transform.SetSiblingIndex(player.transform.GetSiblingIndex());

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(player.scene);
        Selection.activeGameObject = player;

        Debug.Log("[Game Setup] First-person rig built. Save the scene (Ctrl+S).", player);
    }

    [MenuItem("Tools/Game Setup/Switch to Top-Down Camera")]
    public static void SwitchToTopDown()
    {
        GameObject holder = GameObject.Find("CameraHolder");
        GameObject player = GameObject.Find("Player");
        if (!holder || !player)
        {
            EditorUtility.DisplayDialog("Top-Down Camera", "Needs 'CameraHolder' and 'Player' in the scene. Run First-Person Rig first.", "OK");
            return;
        }

        Undo.SetCurrentGroupName("Switch to Top-Down Camera");
        int undoGroup = Undo.GetCurrentGroup();

        // Turn off the first-person scripts (kept on the objects so you can switch back)
        foreach (var fp in holder.GetComponentsInChildren<PlayerCam>(true)) SetEnabled(fp, false);
        foreach (var mc in holder.GetComponents<MoveCamera>()) SetEnabled(mc, false);

        // The camera sits exactly on CameraHolder; the holder does all positioning/rotating
        Camera cam = holder.GetComponentInChildren<Camera>(true);
        if (cam)
        {
            Undo.RecordObject(cam.transform, "Switch to Top-Down Camera");
            cam.transform.localPosition = Vector3.zero;
            cam.transform.localRotation = Quaternion.identity;
        }

        var topDown = holder.GetComponent<TopDownCamera>();
        if (!topDown) topDown = Undo.AddComponent<TopDownCamera>(holder);
        Undo.RecordObject(topDown, "Switch to Top-Down Camera");
        topDown.enabled = true;
        topDown.target = player.transform;
        topDown.orientation = player.transform.Find("Orientation");
        topDown.cam = cam;
        topDown.Snap();

        // The Mouse Look checkbox / V key that flips between the two cameras
        var switcher = holder.GetComponent<CameraModeSwitcher>();
        if (!switcher) switcher = Undo.AddComponent<CameraModeSwitcher>(holder);
        Undo.RecordObject(switcher, "Switch to Top-Down Camera");
        switcher.mouseLook = false;

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(player.scene);
        Selection.activeGameObject = holder;
        Debug.Log("[Game Setup] Switched to the top-down camera. Tune it on CameraHolder > Top Down Camera, then save (Ctrl+S).", holder);
    }

    [MenuItem("Tools/Game Setup/Switch to First-Person Camera")]
    public static void SwitchToFirstPerson()
    {
        GameObject holder = GameObject.Find("CameraHolder");
        if (!holder) return;

        Undo.SetCurrentGroupName("Switch to First-Person Camera");
        int undoGroup = Undo.GetCurrentGroup();

        foreach (var td in holder.GetComponents<TopDownCamera>()) SetEnabled(td, false);
        foreach (var fp in holder.GetComponentsInChildren<PlayerCam>(true)) SetEnabled(fp, true);
        foreach (var mc in holder.GetComponents<MoveCamera>()) SetEnabled(mc, true);
        foreach (var sw in holder.GetComponents<CameraModeSwitcher>())
        {
            Undo.RecordObject(sw, "Switch to First-Person Camera");
            sw.mouseLook = true;
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(holder.scene);
        Debug.Log("[Game Setup] Switched back to the first-person camera. Save the scene (Ctrl+S).", holder);
    }

    static void SetEnabled(Behaviour b, bool on)
    {
        Undo.RecordObject(b, "Switch Camera");
        b.enabled = on;
    }

    static void WireExistingRig()
    {
        GameObject holder = GameObject.Find("CameraHolder");
        GameObject player = GameObject.Find("Player");
        Transform cameraPos = player ? player.transform.Find("CameraPos") : null;
        if (!cameraPos)
        {
            EditorUtility.DisplayDialog("First-Person Rig", "Found CameraHolder but not Player/CameraPos. Delete CameraHolder and run this again to rebuild.", "OK");
            return;
        }

        Undo.SetCurrentGroupName("Wire First-Person Rig");
        int undoGroup = Undo.GetCurrentGroup();

        // CameraHolder must not live under the Player, or it inherits physics jitter/rotation
        if (holder.transform.IsChildOf(player.transform))
            Undo.SetTransformParent(holder.transform, null, "Wire First-Person Rig");

        SetupRigidbody(player);
        SetupMoveCamera(holder, cameraPos);

        // PlayerCam lives inside CameraHolder, centred on it
        GameObject playerCam = GameObject.Find("PlayerCam");
        if (!playerCam && Camera.main) playerCam = Camera.main.gameObject;
        if (playerCam)
        {
            Undo.RecordObject(playerCam, "Wire First-Person Rig");
            playerCam.name = "PlayerCam";
            if (playerCam.transform.parent != holder.transform)
                Parent(playerCam, holder, Vector3.zero);

            var camScript = playerCam.GetComponent<PlayerCam>();
            if (!camScript) camScript = Undo.AddComponent<PlayerCam>(playerCam);
            var orientation = player.transform.Find("Orientation");
            if (orientation && !camScript.orientation)
            {
                Undo.RecordObject(camScript, "Wire First-Person Rig");
                camScript.orientation = orientation;
            }
        }
        else
        {
            Debug.LogWarning("[Game Setup] No camera found to put inside CameraHolder.");
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(player.scene);
        Debug.Log("[Game Setup] Added Rigidbody + MoveCamera to the existing rig. Save the scene (Ctrl+S).", holder);
    }

    static void SetupRigidbody(GameObject player)
    {
        var rb = player.GetComponent<Rigidbody>();
        if (!rb) rb = Undo.AddComponent<Rigidbody>(player);
        Undo.RecordObject(rb, "Build First-Person Rig");
        rb.freezeRotation = true;                              // physics must not tip the player over
        rb.interpolation = RigidbodyInterpolation.Interpolate; // smooth between physics steps -> no camera stutter
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
    }

    static void SetupMoveCamera(GameObject holder, Transform cameraPos)
    {
        var move = holder.GetComponent<MoveCamera>();
        if (!move) move = Undo.AddComponent<MoveCamera>(holder);
        Undo.RecordObject(move, "Build First-Person Rig");
        move.cameraPosition = cameraPos;

        Undo.RecordObject(holder.transform, "Build First-Person Rig");
        holder.transform.position = cameraPos.position;
    }

    static void Parent(GameObject child, GameObject parent, Vector3 localPos)
    {
        Undo.SetTransformParent(child.transform, parent.transform, "Build First-Person Rig");
        Undo.RecordObject(child.transform, "Build First-Person Rig");
        child.transform.localPosition = localPos;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = Vector3.one;
    }

    static int EnsureLayer(string name)
    {
        int existing = LayerMask.NameToLayer(name);
        if (existing >= 0) return existing;

        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("layers");
        for (int i = 8; i < 32; i++)
        {
            var slot = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(slot.stringValue)) continue;
            slot.stringValue = name;
            tagManager.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Game Setup] Added layer '{name}' at index {i}.");
            return i;
        }
        Debug.LogError($"[Game Setup] No free layer slot for '{name}'.");
        return -1;
    }

    static PhysicsMaterial EnsureNoFrictionMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(NoFrictionPath);
        if (mat) return mat;

        if (!AssetDatabase.IsValidFolder("Assets/_Game/Materials"))
            AssetDatabase.CreateFolder("Assets/_Game", "Materials");

        mat = new PhysicsMaterial("NoFriction")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum,
        };
        AssetDatabase.CreateAsset(mat, NoFrictionPath);
        AssetDatabase.SaveAssets();
        return mat;
    }
}
