using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Puts a warm point light on every brazier flame. Add it to Dungeon_Map
/// (Add Component > Level > Brazier Lights).
///
/// The braziers are merged into the room meshes, so this finds them by their flame material
/// (anything whose material name contains "Flame"), groups the flame shapes, and creates one
/// light above each, under a child object called "Brazier Lights".
/// The lights are created in the Editor so you can see and tweak them without pressing Play.
/// Change the settings here to update every light at once; they flicker while playing.
/// </summary>
[AddComponentMenu("Level/Brazier Lights")]
public class BrazierLights : MonoBehaviour
{
    [Header("Finding the flames")]
    [Tooltip("Mesh parts using a material whose name contains this count as flames.")]
    public string flameMaterialName = "Flame";

    [Tooltip("How high above the middle of each flame the light sits.")]
    public float heightOffset = 0.4f;

    [Header("Light")]
    public Color color = new Color(1f, 0.55f, 0.25f);
    [Range(0f, 20f)] public float intensity = 3f;
    [Tooltip("How far each light reaches, in metres.")]
    [Range(1f, 30f)] public float range = 7f;
    [Tooltip("Shadows from every brazier look great but cost performance. Off = cheap.")]
    public bool castShadows = false;

    [Header("Flicker (while playing)")]
    public bool flicker = true;
    [Tooltip("How much the brightness wobbles (0 = steady, 1 = a lot).")]
    [Range(0f, 1f)] public float flickerAmount = 0.25f;
    [Range(0.1f, 20f)] public float flickerSpeed = 6f;

    [SerializeField, HideInInspector] List<Light> lights = new List<Light>();

    const string ContainerName = "Brazier Lights";

    // ------------------------------------------------------------------ runtime
    private void Update()
    {
        if (!flicker || !Application.isPlaying) return;

        for (int i = 0; i < lights.Count; i++)
        {
            var l = lights[i];
            if (!l) continue;
            // Each light gets its own noise track (offset by index) so they don't pulse in sync
            float n = Mathf.PerlinNoise(Time.time * flickerSpeed, i * 13.37f) * 2f - 1f;
            l.intensity = intensity * (1f + n * flickerAmount);
        }
    }

    // ------------------------------------------------------------------ editor
#if UNITY_EDITOR
    private void Reset()
    {
        UnityEditor.EditorApplication.delayCall += () => { if (this) Rebuild(); };
    }

    // Settings changed in the Inspector: restyle the existing lights (no rebuild needed)
    private void OnValidate()
    {
        if (Application.isPlaying) return;
        UnityEditor.EditorApplication.delayCall += () => { if (this) ApplySettings(); };
    }

    [ContextMenu("Rebuild Lights")]
    public void Rebuild()
    {
        if (Application.isPlaying) return;

        // Remove the old set
        Transform old = transform.Find(ContainerName);
        if (old) UnityEditor.Undo.DestroyObjectImmediate(old.gameObject);
        lights.Clear();

        List<Vector3> flames = FindFlames();
        if (flames.Count == 0)
        {
            Debug.LogWarning($"[Brazier Lights] No flames found (no material with '{flameMaterialName}' in its name under {name}).", this);
            return;
        }

        var container = new GameObject(ContainerName);
        UnityEditor.Undo.RegisterCreatedObjectUndo(container, "Brazier Lights");
        container.transform.SetParent(transform, false);

        for (int i = 0; i < flames.Count; i++)
        {
            var go = new GameObject($"Brazier Light {i + 1:00}");
            go.transform.SetParent(container.transform, false);
            go.transform.position = flames[i] + Vector3.up * heightOffset;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            lights.Add(l);
        }
        ApplySettings();

        UnityEditor.Undo.RecordObject(this, "Brazier Lights");
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"[Brazier Lights] Placed {flames.Count} lights. Save the scene (Ctrl+S).", this);
    }

    void ApplySettings()
    {
        foreach (var l in lights)
        {
            if (!l) continue;
            UnityEditor.Undo.RecordObject(l, "Brazier Lights");
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            UnityEditor.EditorUtility.SetDirty(l);
        }
    }

    /// <summary>Centre of every separate flame shape found in the meshes under this object.</summary>
    List<Vector3> FindFlames()
    {
        var clusters = new List<Bounds>();
        const float joinDistance = 0.8f; // flame vertices closer than this belong to the same brazier

        foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) continue;
            Mesh mesh = mf.sharedMesh;
            Material[] mats = mr.sharedMaterials;
            Vector3[] verts = null;
            Matrix4x4 toWorld = mr.transform.localToWorldMatrix;

            for (int sub = 0; sub < mesh.subMeshCount && sub < mats.Length; sub++)
            {
                if (!mats[sub] || !mats[sub].name.Contains(flameMaterialName)) continue;
                verts ??= mesh.vertices;

                foreach (int index in mesh.GetIndices(sub))
                {
                    Vector3 p = toWorld.MultiplyPoint3x4(verts[index]);
                    int hit = -1;
                    for (int c = 0; c < clusters.Count; c++)
                    {
                        Vector3 d = clusters[c].center - p;
                        d.y = 0f;
                        if (d.magnitude < joinDistance) { hit = c; break; }
                    }
                    if (hit < 0) clusters.Add(new Bounds(p, Vector3.zero));
                    else { var b = clusters[hit]; b.Encapsulate(p); clusters[hit] = b; }
                }
            }
        }

        var result = new List<Vector3>(clusters.Count);
        foreach (var b in clusters) result.Add(b.center);
        return result;
    }
#endif
}
