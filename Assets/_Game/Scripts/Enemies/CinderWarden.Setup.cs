using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
#endif

/// <summary>
/// Editor-only set-up for Cinder Warden. When you Add Component > Enemies > Cinder Warden to an empty GameObject,
/// it fills that object in:
///   - adds the model as a child called "Model" (turned to face forward, sized, sitting on the floor)
///   - gives it glowing ember materials (saved in Assets/_Game/Enemies/CinderWarden/Materials)
///   - adds Health, Cinder Warden Rig (animation), a Capsule Collider, a kinematic Rigidbody and Enemy Health Bar
///   - moves to SPAWN_MiniBoss if the object is still sitting at the world origin
/// Anything already there is left alone. Run it again any time: right-click the component > Set Up Model + Parts.
/// To make a reusable prefab afterwards, drag the object from the Hierarchy into the Project window.
/// </summary>
public partial class CinderWarden
{
#if UNITY_EDITOR
    const string DefaultFolder = "Assets/_Game/Enemies/CinderWarden";
    const string DefaultModelPath = DefaultFolder + "/CinderWarden.fbx";

    private void Reset()
    {
        EditorApplication.delayCall += () => { if (this && !Application.isPlaying) SetUp(); };
    }

    bool rebuilding;

    [ContextMenu("Rebuild Model (fixes an invisible / tipped / doubled boss)")]
    void RebuildModel()
    {
        if (Application.isPlaying) { Debug.Log("Stop Play mode first."); return; }
        // stand the Warden itself upright (keep which way it faces)
        Undo.RecordObject(transform, "Rebuild Cinder Warden Model");
        transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        // remove every old model copy, then build a fresh one
        var old = new System.Collections.Generic.List<GameObject>();
        foreach (Transform c in transform) if (c.name.StartsWith("Model")) old.Add(c.gameObject);
        foreach (var o in old) Undo.DestroyObjectImmediate(o);
        rebuilding = true;                                  // stays where it is (no jump to SPAWN_MiniBoss)
        try { SetUp(); } finally { rebuilding = false; }
        Debug.Log($"[Cinder Warden] Rebuilt the model of '{name}' ({old.Count} old model(s) removed).", this);
    }

    [ContextMenu("Set Up Model + Parts")]
    void SetUp()
    {
        if (Application.isPlaying) { Debug.Log("Stop Play mode first."); return; }
        if (OuterWarden)
        {
            Debug.LogWarning($"[Cinder Warden] Don't add Cinder Warden to '{name}': it's inside '{OuterWarden.name}', " +
                             "which already is the boss. Remove this component (right-click > Remove Component).", this);
            return;
        }
        if (name.StartsWith("GameObject")) { Undo.RecordObject(gameObject, "Rename"); name = "CinderWarden"; }

        // do the maths with this object at the origin, unrotated, then put it back
        Undo.RecordObject(transform, "Set Up Cinder Warden");
        Vector3 pos = transform.position; Quaternion rot = transform.rotation; Vector3 scl = transform.localScale;
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = Vector3.one;

        Transform model = transform.Find("Model");
        bool brandNew = !model;
        try
        {
            if (!model) model = AddModel();
            if (!model) return;

            Bounds b = RendererBounds(model.gameObject);
            if (!TryGetComponent(out CapsuleCollider cap))
            {
                cap = Undo.AddComponent<CapsuleCollider>(gameObject);
                cap.center = new Vector3(0f, b.center.y, 0f);
                cap.height = b.size.y;
                cap.radius = Mathf.Clamp(Mathf.Min(b.extents.x, b.extents.z) * 0.6f, 0.8f, 2f);
            }
            if (!TryGetComponent(out Rigidbody rb)) rb = Undo.AddComponent<Rigidbody>(gameObject);
            else Undo.RecordObject(rb, "Set Up Cinder Warden");
            rb.isKinematic = true;                  // the script moves it; physics must not tip it over
            rb.useGravity = false;
            rb.constraints = RigidbodyConstraints.FreezeAll;

            var rig = GetComponent<CinderWardenRig>();
            if (!rig) rig = Undo.AddComponent<CinderWardenRig>(gameObject);
            Undo.RecordObject(rig, "Set Up Cinder Warden");
            rig.model = model;

            if (!TryGetComponent(out EnemyHealthBar bar))
            {
                bar = Undo.AddComponent<EnemyHealthBar>(gameObject);
                bar.displayName = displayName;
                bar.barCount = 3;
                bar.showBossBar = false;                     // its own bar over its head, nothing at the top of the screen
                bar.showOverheadBar = true;
                bar.overheadSize = new Vector2(180f, 14f);
                bar.overheadHeight = b.max.y + 0.4f;
            }

            var h = GetComponent<Health>();
            h.SetMaxHealth(maxHealth);
            EditorUtility.SetDirty(h);
        }
        finally
        {
            transform.SetPositionAndRotation(pos, rot);
            transform.localScale = scl;
        }

        // first set-up: put it on the mini-boss spawn marker (Create Empty drops objects wherever the view is)
        if (brandNew && !rebuilding)
        {
            var spawn = GameObject.Find("SPAWN_MiniBoss");
            if (spawn) transform.SetPositionAndRotation(spawn.transform.position, Quaternion.identity);
            else Debug.LogWarning("[Cinder Warden] No SPAWN_MiniBoss in the scene: move the Warden into its room yourself.", this);
        }

        EditorUtility.SetDirty(this);
        if (gameObject.scene.IsValid())
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    Transform AddModel()
    {
        GameObject asset = modelAsset ? modelAsset : AssetDatabase.LoadAssetAtPath<GameObject>(DefaultModelPath);
        if (!asset)
        {
            Debug.LogWarning($"[Cinder Warden] No model: drag one into Model Asset (looked for {DefaultModelPath}).", this);
            return null;
        }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, transform);
        if (!go) go = Instantiate(asset, transform);
        go.name = "Model";
        Undo.RegisterCreatedObjectUndo(go, "Add Cinder Warden Model");
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;

        // the rig animates the parts in code, so the imported Animator isn't needed
        foreach (var a in go.GetComponentsInChildren<Animator>(true)) DestroyImmediate(a);

        // size: ~4.4 m tall; fix it if the file came in at the wrong scale
        Bounds b = RendererBounds(go);
        if (b.size.y > 20f || b.size.y < 1f) go.transform.localScale *= 4.4f / Mathf.Max(b.size.y, 0.001f);

        // face +Z: the glowing core is on its front, the furnace ring on its back
        Transform core = FindPart(go.transform, "Core"), ring = FindPart(go.transform, "FurnaceRing");
        if (core && ring)
        {
            Vector3 front = core.position - ring.position; front.y = 0f;
            if (front.sqrMagnitude > 0.0001f)
                go.transform.RotateAround(Vector3.zero, Vector3.up, Vector3.SignedAngle(front, Vector3.forward, Vector3.up));
        }

        // centre on the body, float just above the floor
        Transform body = FindPart(go.transform, "Body");
        b = RendererBounds(go);
        Vector3 c = body ? body.position : b.center;
        go.transform.position -= new Vector3(c.x, 0f, c.z);
        b = RendererBounds(go);
        go.transform.position += Vector3.up * (0.25f - b.min.y);

        ApplyMaterials(go);
        return go.transform;
    }

    // Blender colours from build_warden.py, remade as URP Lit so the ember parts glow
    static void ApplyMaterials(GameObject model)
    {
        Material obsidian = Mat("Warden_Obsidian", new Color(0.045f, 0.05f, 0.075f), 0.45f, 0.1f, Color.black);
        Material basalt = Mat("Warden_Basalt", new Color(0.22f, 0.17f, 0.16f), 0.15f, 0f, Color.black);
        Material ember = Mat("Warden_Ember", new Color(1f, 0.45f, 0.08f), 0.6f, 0f, new Color(1f, 0.32f, 0.03f) * 4f);

        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] ? mats[i].name : "";
                if (n.Contains("Ember")) mats[i] = ember;
                else if (n.Contains("Basalt")) mats[i] = basalt;
                else mats[i] = obsidian;
            }
            r.sharedMaterials = mats;
        }
    }

    static Material Mat(string matName, Color linearColor, float smoothness, float metallic, Color linearEmission)
    {
        string folder = DefaultFolder + "/Materials";
        string path = $"{folder}/{matName}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;                                    // keep any edits you've made

        Directory.CreateDirectory(folder);
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        m = new Material(shader) { name = matName };
        Color col = linearColor.gamma;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
        m.color = col;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (linearEmission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", linearEmission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Bounds RendererBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Transform FindPart(Transform root, string partName)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == partName) return t;
        return null;
    }
#endif
}
