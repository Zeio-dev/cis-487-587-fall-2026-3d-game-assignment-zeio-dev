using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
#endif

/// <summary>
/// Editor-only set-up for Rockling. Add Component > Enemies > Rockling on an empty GameObject and it:
///   - adds the model as a child called "Model" (facing forward, scaled by Size, standing on the floor)
///   - gives it materials with glowing eyes and crystals (Assets/_Game/Enemies/Rockling/Materials)
///   - adds Health, Rockling Rig, a Capsule Collider, a kinematic Rigidbody and a small over-head health bar
///   - stays where you placed it (right-click > Move To Free SPAWN_Enemy_Weak Marker to snap to a marker)
/// Run again any time: right-click the component > Set Up Model + Parts (only adds what's missing;
/// delete the Model child first to rebuild it, e.g. after changing Size).
/// </summary>
public partial class Rockling
{
#if UNITY_EDITOR
    const string Folder = "Assets/_Game/Enemies/Rockling";

    private void Reset()
    {
        EditorApplication.delayCall += () => { if (this && !Application.isPlaying) SetUp(); };
    }

    [ContextMenu("Set Up Model + Parts")]
    void SetUp()
    {
        if (Application.isPlaying) { Debug.Log("Stop Play mode first."); return; }
        if (transform.parent && transform.parent.GetComponentInParent<Rockling>())
        {
            Debug.LogWarning($"[Rockling] '{name}' is inside another Rockling - add this component to the parent only.", this);
            return;
        }
        if (name.StartsWith("GameObject")) { Undo.RecordObject(gameObject, "Rename"); name = "Rockling"; }

        Undo.RecordObject(transform, "Set Up Rockling");
        Vector3 pos = transform.position; Quaternion rot = transform.rotation; Vector3 scl = transform.localScale;
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        transform.localScale = Vector3.one;

        Transform model = transform.Find("Model");
        try
        {
            if (!model) model = AddModel();
            if (!model) return;

            Bounds b = RendererBounds(model.gameObject);
            if (!TryGetComponent(out CapsuleCollider cap))
            {
                cap = Undo.AddComponent<CapsuleCollider>(gameObject);
                float r = Mathf.Max(b.extents.x, b.extents.z) * 0.8f;
                cap.radius = r;
                cap.height = Mathf.Max(b.size.y, r * 2f);
                cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
            }
            if (!TryGetComponent(out Rigidbody rb)) rb = Undo.AddComponent<Rigidbody>(gameObject);
            else Undo.RecordObject(rb, "Set Up Rockling");
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.constraints = RigidbodyConstraints.FreezeAll;

            var rig = GetComponent<RocklingRig>();
            if (!rig) rig = Undo.AddComponent<RocklingRig>(gameObject);
            Undo.RecordObject(rig, "Set Up Rockling");
            rig.model = model;

            if (!TryGetComponent(out EnemyHealthBar bar))
            {
                bar = Undo.AddComponent<EnemyHealthBar>(gameObject);
                bar.displayName = displayName;
                bar.barCount = 1;
                bar.showBossBar = false;                       // fodder: just a small bar over its head
                bar.showOverheadBar = true;
                bar.overheadOnlyWhenHurt = true;
                bar.overheadSize = new Vector2(70f, 8f);
                bar.overheadHeight = b.max.y + 0.35f;
                bar.barColors = new[] { new Color(0.92f, 0.25f, 0.18f) };
            }

            eyeHeight = b.size.y * 0.7f;
            var h = GetComponent<Health>();
            h.SetMaxHealth(maxHealth);
            EditorUtility.SetDirty(h);
        }
        finally
        {
            transform.SetPositionAndRotation(pos, rot);
            transform.localScale = scl;
        }

        // stays exactly where you put it (use right-click > Move To Free SPAWN_Enemy_Weak Marker if you want that)
        EditorUtility.SetDirty(this);
        if (gameObject.scene.IsValid())
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    [ContextMenu("Move To Free SPAWN_Enemy_Weak Marker")]
    void MoveToFreeSpawn()
    {
        var others = FindObjectsByType<Rockling>(FindObjectsInactive.Include);
        for (int i = 1; i <= 30; i++)
        {
            var spawn = GameObject.Find($"SPAWN_Enemy_Weak_{i:00}");
            if (!spawn) continue;
            bool taken = false;
            foreach (var o in others)
                if (o != this && (o.transform.position - spawn.transform.position).sqrMagnitude < 1f) { taken = true; break; }
            if (taken) continue;
            Undo.RecordObject(transform, "Move To Spawn");
            transform.SetPositionAndRotation(spawn.transform.position, Quaternion.identity);
            return;
        }
        Debug.Log("[Rockling] No free SPAWN_Enemy_Weak_XX marker found - place this Rockling yourself.", this);
    }

    Transform AddModel()
    {
        GameObject asset = modelAsset ? modelAsset : AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "/Rockling.fbx");
        if (!asset)
        {
            Debug.LogWarning($"[Rockling] No model: drag one into Model Asset (looked for {Folder}/Rockling.fbx).", this);
            return null;
        }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, transform);
        if (!go) go = Instantiate(asset, transform);
        go.name = "Model";
        Undo.RegisterCreatedObjectUndo(go, "Add Rockling Model");
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;

        // the rig animates the bones in code, so the imported Animator isn't needed
        foreach (var a in go.GetComponentsInChildren<Animator>(true)) DestroyImmediate(a);
        // skinned meshes: keep drawing even when bones move outside the original bounds
        foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.updateWhenOffscreen = true;

        // size: 0.6 m tall originally, times Size
        Bounds b = RendererBounds(go);
        float wanted = 0.6f * size;
        if (b.size.y > 0.001f) go.transform.localScale *= wanted / b.size.y;

        // face +Z: the jaw is at the front of the body
        Transform jaw = FindPart(go.transform, "Jaw"), body = FindPart(go.transform, "Body");
        if (jaw && body)
        {
            Vector3 front = jaw.position - body.position; front.y = 0f;
            if (front.sqrMagnitude > 0.000001f)
                go.transform.RotateAround(Vector3.zero, Vector3.up, Vector3.SignedAngle(front, Vector3.forward, Vector3.up));
        }

        // centre on the body, feet on the floor
        b = RendererBounds(go);
        go.transform.position -= new Vector3(b.center.x, 0f, b.center.z);
        b = RendererBounds(go);
        go.transform.position += Vector3.up * -b.min.y;

        ApplyMaterials(go);
        return go.transform;
    }

    // Colours from build_rockling.py, remade as URP Lit (eyes and crystals glow)
    static void ApplyMaterials(GameObject model)
    {
        Material stone = Mat("Rock_Stone", new Color(0.36f, 0.31f, 0.27f), 0.1f, Color.black);
        Material dark = Mat("Rock_StoneDark", new Color(0.20f, 0.17f, 0.15f), 0.1f, Color.black);
        Material moss = Mat("Rock_Moss", new Color(0.22f, 0.42f, 0.12f), 0.05f, Color.black);
        Material crystal = Mat("Rock_Crystal", new Color(0.42f, 0.10f, 0.85f), 0.8f, new Color(0.42f, 0.10f, 0.85f) * 0.8f);
        Material eye = Mat("Rock_Eye", new Color(0.85f, 1f, 0.35f), 0.6f, new Color(0.85f, 1f, 0.35f) * 5f);
        Material socket = Mat("Rock_Socket", new Color(0.03f, 0.02f, 0.02f), 0f, Color.black);
        Material tooth = Mat("Rock_Tooth", new Color(0.80f, 0.76f, 0.66f), 0.3f, Color.black);

        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] ? mats[i].name : "";
                mats[i] = n.Contains("Eye") ? eye : n.Contains("Crystal") ? crystal : n.Contains("Moss") ? moss
                        : n.Contains("Dark") ? dark : n.Contains("Socket") ? socket : n.Contains("Tooth") ? tooth : stone;
            }
            r.sharedMaterials = mats;
        }
    }

    static Material Mat(string matName, Color linearColor, float smoothness, Color linearEmission)
    {
        string folder = Folder + "/Materials";
        string path = $"{folder}/{matName}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;

        Directory.CreateDirectory(folder);
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        m = new Material(shader) { name = matName };
        Color c = linearColor.gamma;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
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
