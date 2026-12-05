using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Game Setup > Add Boss Arena Lock: puts a Boss Arena Lock in the open scene (saved with it, drake model
/// filled in). Not required for playing in the editor (the lock adds itself), but needed for a standalone build.
/// </summary>
public static class BossArenaSetup
{
    [MenuItem("Tools/Game Setup/Add Boss Arena Lock")]
    public static void Add()
    {
        var existing = Object.FindAnyObjectByType<BossArenaLock>();
        if (existing)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorUtility.DisplayDialog("Boss Arena Lock", "The scene already has a Boss Arena Lock (selected).", "OK");
            return;
        }
        var go = new GameObject("Boss Arena Lock");
        Undo.RegisterCreatedObjectUndo(go, "Add Boss Arena Lock");
        var l = go.AddComponent<BossArenaLock>();
        l.drakeModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Enemies/Dragon/AbyssDrake.fbx");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        Debug.Log("[Game Setup] Boss Arena Lock added. Save the scene (Ctrl+S).", go);
    }
}
