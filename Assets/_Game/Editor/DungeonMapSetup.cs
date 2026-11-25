using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Places the Blender dungeon blockout (Dungeon_Level.fbx) in the open scene as the playable map:
///  - solid MeshColliders on floors, walls, pillars, gates, chest, portal, key pedestal
///  - no colliders on collectibles / the key (so you walk through them; pickups come later)
///  - TRIGGER_BossRoom becomes an invisible trigger volume
///  - the player is moved to SPAWN_Player, the old test Floor is switched off
/// Menu: Tools > Game Setup > Build Dungeon Map. Undoable (Ctrl+Z).
/// </summary>
public static class DungeonMapSetup
{
    const string LevelPath = "Assets/_Game/Levels/Dungeon/Dungeon_Level.fbx";
    const string MapName = "Dungeon_Map";

    [MenuItem("Tools/Game Setup/Build Dungeon Map")]
    public static void Build()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LevelPath);
        if (!prefab)
        {
            EditorUtility.DisplayDialog("Build Dungeon Map", $"Couldn't find {LevelPath}. Let Unity finish importing, then try again.", "OK");
            return;
        }
        if (GameObject.Find(MapName))
        {
            EditorUtility.DisplayDialog("Build Dungeon Map", $"'{MapName}' is already in the scene. Delete it first to rebuild.", "OK");
            return;
        }

        Undo.SetCurrentGroupName("Build Dungeon Map");
        int undoGroup = Undo.GetCurrentGroup();

        var map = (GameObject)PrefabUtility.InstantiatePrefab(prefab, EditorSceneManager.GetActiveScene());
        Undo.RegisterCreatedObjectUndo(map, "Build Dungeon Map");
        map.name = MapName;
        map.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        int solid = 0, walkThrough = 0;
        foreach (var mf in map.GetComponentsInChildren<MeshFilter>(true))
        {
            GameObject go = mf.gameObject;
            string n = go.name;

            if (n.StartsWith("TRIGGER_"))
            {
                // Editor-only helper volume: invisible, but detects the player walking in
                go.GetComponent<MeshRenderer>().enabled = false;
                var box = Undo.AddComponent<BoxCollider>(go); // auto-fits the mesh
                box.isTrigger = true;
                continue;
            }

            if (n.StartsWith("COLLECTIBLE_") || n.StartsWith("Key_"))
            {
                walkThrough++;
                continue;
            }

            var mc = Undo.AddComponent<MeshCollider>(go);
            mc.sharedMesh = mf.sharedMesh;
            solid++;

            // Floors / walls / decor never move: mark static (batching + lighting). Gates, chest, portal may animate later.
            if (n.EndsWith("_Floor") || n.EndsWith("_Walls") || n.EndsWith("_Decor") || n.Contains("Pedestal"))
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI |
                                                           StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                                                           StaticEditorFlags.ReflectionProbeStatic);
        }

        // The flat test floor from the sample scene would overlap the dungeon
        var oldFloor = GameObject.Find("Floor");
        if (oldFloor)
        {
            Undo.RecordObject(oldFloor, "Build Dungeon Map");
            oldFloor.SetActive(false);
        }

        // Put the player on the start spawn (root sits at capsule centre, capsule is 2 tall)
        var player = GameObject.Find("Player");
        var spawn = FindDeep(map.transform, "SPAWN_Player");
        if (player && spawn)
        {
            Undo.RecordObject(player.transform, "Build Dungeon Map");
            player.transform.position = spawn.position + Vector3.up * 1.1f;
            var rb = player.GetComponent<Rigidbody>();
            if (rb) { rb.linearVelocity = Vector3.zero; }
        }

        // Re-centre the top-down camera on the player's new position
        var holder = GameObject.Find("CameraHolder");
        if (holder && holder.TryGetComponent(out TopDownCamera topDown) && topDown.enabled)
        {
            Undo.RecordObject(holder.transform, "Build Dungeon Map");
            topDown.Snap();
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(map.scene);
        Selection.activeGameObject = map;
        EditorGUIUtility.PingObject(map);

        Debug.Log($"[Game Setup] Dungeon map placed: {solid} solid pieces, {walkThrough} walk-through pickups. " +
                  (player && spawn ? "Player moved to SPAWN_Player. " : "No Player/SPAWN_Player found; place the player yourself. ") +
                  "Save the scene (Ctrl+S).", map);
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            var hit = FindDeep(child, name);
            if (hit) return hit;
        }
        return null;
    }
}
