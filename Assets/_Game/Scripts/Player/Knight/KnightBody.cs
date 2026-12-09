using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
#endif

/// <summary>
/// Builds an original low-poly armoured knight (with a sword) as the player's body.
/// Add Component > Player > Knight Body on the Player: it builds the knight under a child called "Knight Model",
/// hides the old capsule, and adds Knight Rig (animation) and Knight Combat (sword + magic attacks).
/// Change the colours here any time; right-click > Rebuild Knight to build it again.
/// Meshes/materials are saved in Assets/_Game/Player/Knight so the scene keeps them.
/// </summary>
[AddComponentMenu("Player/Knight Body")]
public class KnightBody : MonoBehaviour
{
    [Header("Colours")]
    public Color armor = new Color(0.72f, 0.75f, 0.80f);
    public Color darkMetal = new Color(0.20f, 0.22f, 0.27f);
    public Color trim = new Color(0.88f, 0.66f, 0.24f);
    public Color cloth = new Color(0.12f, 0.22f, 0.55f);
    public Color leather = new Color(0.33f, 0.20f, 0.11f);
    public Color blade = new Color(0.86f, 0.89f, 0.94f);
    [Tooltip("Glow behind the visor slit.")]
    public Color visorGlow = new Color(0.45f, 0.85f, 1f);

    [Header("Custom model (optional)")]
    [Tooltip("Use your own character model instead of the built-in knight, e.g. Assets/_Game/Player/Hero/Hero.fbx " +
             "(the Maya-made anime hero). It must use the same joint names: Hips, Torso, Head, Cape, Shoulder_R/L, " +
             "Elbow_R/L, Hand_R/L, Sword, SwordTip, MagicPoint, Leg_R/L, Knee_R/L, Foot_R/L. " +
             "Empty = build the armoured knight. Right-click > Rebuild Knight after changing it.")]
    public GameObject customModel;
    [Tooltip("Turn the custom model if it doesn't face the way you walk (degrees).")]
    public float customModelYaw = 0f;
    [Tooltip("Give the custom model soft matte anime-style materials (same colours as its file).")]
    public bool animeMaterials = true;

    [Header("Fit")]
    [Tooltip("Hide the player's capsule mesh once the knight is built.")]
    public bool hideCapsule = true;
    [Tooltip("Knight height in metres.")]
    [Range(1f, 3f)] public float height = 1.9f;

    [Header("Built parts (filled in automatically)")]
    public Transform model;
    public Transform swordTip;
    public Transform magicPoint;

    const string Folder = "Assets/_Game/Player/Knight";

    // ------------------------------------------------------------------ editor hooks
#if UNITY_EDITOR
    private void Reset()
    {
        EditorApplication.delayCall += () => { if (this && !Application.isPlaying) Build(); };
    }

    private void OnValidate()
    {
        if (Application.isPlaying) return;
        EditorApplication.delayCall += () => { if (this) ApplyColours(); };
    }
#endif

    private void Awake()
    {
        if (!model) model = transform.Find("Knight Model");
        if (!model) Build();                       // added from code at runtime
        else if (Application.isPlaying) AddPlayerParts();   // players built before newer parts existed
    }

    void AddPlayerParts()
    {
        if (!GetComponent<PlayerDefense>()) gameObject.AddComponent<PlayerDefense>();
        if (!GetComponent<PlayerUltimate>()) gameObject.AddComponent<PlayerUltimate>();
        if (!GetComponent<PlayerAbilities>()) gameObject.AddComponent<PlayerAbilities>();
        if (!GetComponent<PlayerHeal>()) gameObject.AddComponent<PlayerHeal>();
        if (!GetComponent<PlayerDeath>()) gameObject.AddComponent<PlayerDeath>();

        // a humanoid model saved without its Humanoid Locomotion: add it (its clips come from the saved clip set)
        if (!GetComponent<HumanoidLocomotion>() && model)
        {
            var anim = model.GetComponentInChildren<Animator>(true);
            if (anim && anim.avatar && anim.avatar.isHuman)
            {
                anim.runtimeAnimatorController = null;
                anim.applyRootMotion = false;
                gameObject.AddComponent<HumanoidLocomotion>().animator = anim;
            }
        }
    }

    [ContextMenu("Rebuild Knight")]
    public void Build()
    {
        var old = transform.Find("Knight Model");
        if (old)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.DestroyObjectImmediate(old.gameObject); else
#endif
            Destroy(old.gameObject);
        }

        var root = new GameObject("Knight Model").transform;
        root.SetParent(transform, false);
        model = root;
        if (customModel) AddCustomModel(root);
        else BuildParts(root);

        // fit: scale to Height, feet on the bottom of the player's collider
        Bounds kb = KnightBounds(root);
        if (kb.size.y > 0.01f) root.localScale = Vector3.one * (height / kb.size.y);
        float feet = FeetY();
        kb = KnightBounds(root);
        root.position += Vector3.up * (feet - kb.min.y);

        // keep the sword a real-world size even if the hand bone it hangs from is scaled (imported rigs often are)
        var sword = swordTip ? swordTip.parent : null;
        if (sword && sword.parent) sword.localScale = Vector3.one * (root.lossyScale.y / Mathf.Max(sword.parent.lossyScale.x, 0.0001f));

        if (hideCapsule) HideCapsule();

        if (!GetComponent<KnightRig>()) Add<KnightRig>();
        if (!GetComponent<KnightCombat>()) Add<KnightCombat>();
        if (!GetComponent<PlayerDefense>()) Add<PlayerDefense>();
        if (!GetComponent<PlayerUltimate>()) Add<PlayerUltimate>();
        if (!GetComponent<PlayerAbilities>()) Add<PlayerAbilities>();
        if (!GetComponent<PlayerHeal>()) Add<PlayerHeal>();
        if (!GetComponent<PlayerDeath>()) Add<PlayerDeath>();
        GetComponent<KnightRig>().model = root;

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Build Knight");
            EditorUtility.SetDirty(this);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            AssetDatabase.SaveAssets();
        }
#endif
    }

    T Add<T>() where T : Component
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) return Undo.AddComponent<T>(gameObject);
#endif
        return gameObject.AddComponent<T>();
    }

    // bottom of the player's colliders (where the feet go)
    float FeetY()
    {
        float min = float.MaxValue;
        foreach (var c in GetComponentsInChildren<Collider>())
            if (!c.isTrigger && !c.transform.IsChildOf(model)) min = Mathf.Min(min, c.bounds.min.y);
        return min < float.MaxValue ? min : transform.position.y - 1f;
    }

    void HideCapsule()
    {
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            if (r.transform.IsChildOf(model)) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh && mf.sharedMesh.name.Contains("Capsule"))
            {
#if UNITY_EDITOR
                if (!Application.isPlaying) Undo.RecordObject(r, "Hide Capsule");
#endif
                r.enabled = false;
            }
        }
    }

    // ------------------------------------------------------------------ the knight (feet at 0, facing +Z, right = +X)
    Material mArmor, mDark, mTrim, mCloth, mLeather, mBlade, mVisor;

    void BuildParts(Transform root)
    {
        mArmor = Mat("Knight_Armor", armor, 0.75f, 0.55f);
        mDark = Mat("Knight_DarkMetal", darkMetal, 0.6f, 0.4f);
        mTrim = Mat("Knight_Trim", trim, 0.9f, 0.6f);
        mCloth = Mat("Knight_Cloth", cloth, 0f, 0.15f);
        mLeather = Mat("Knight_Leather", leather, 0f, 0.25f);
        mBlade = Mat("Knight_Blade", blade, 0.95f, 0.8f);
        mVisor = Mat("Knight_Visor", Color.black, 0f, 0.5f, visorGlow * 3f);

        // ---- hips
        var hips = Joint("Hips", root, new Vector3(0f, 0.98f, 0f));
        Part(hips, LowPolyMesh.Box("K_Pelvis", new Vector3(0.32f, 0.16f, 0.21f), Vector2.one, new Vector2(0.85f, 0.9f), new Vector3(0, -0.02f, 0)), mDark);
        Part(hips, LowPolyMesh.Box("K_Belt", new Vector3(0.36f, 0.06f, 0.25f), new Vector3(0, 0.06f, 0)), mLeather);
        Part(hips, LowPolyMesh.Box("K_Buckle", new Vector3(0.07f, 0.06f, 0.02f), new Vector3(0, 0.06f, 0.13f)), mTrim);
        var tasF = LowPolyMesh.Box("K_TassetFB", new Vector3(0.28f, 0.2f, 0.035f), Vector2.one, new Vector2(1.15f, 1f), Vector3.zero);
        Part(hips, tasF, mArmor, new Vector3(0, -0.12f, 0.12f), new Vector3(-8f, 0, 0));
        Part(hips, tasF, mArmor, new Vector3(0, -0.12f, -0.12f), new Vector3(8f, 0, 0));
        var tasS = LowPolyMesh.Box("K_TassetSide", new Vector3(0.035f, 0.2f, 0.18f), Vector2.one, new Vector2(1f, 1.1f), Vector3.zero);
        Part(hips, tasS, mArmor, new Vector3(0.17f, -0.11f, 0), new Vector3(0, 0, 8f));
        Part(hips, tasS, mArmor, new Vector3(-0.17f, -0.11f, 0), new Vector3(0, 0, -8f));

        // ---- torso
        var torso = Joint("Torso", hips, new Vector3(0f, 0.06f, 0f));
        Part(torso, LowPolyMesh.Prism("K_Abdomen", 8, 0.13f, 0.15f, 0.2f, Vector3.zero, new Vector2(1f, 0.75f)), mDark);
        Part(torso, LowPolyMesh.Box("K_Chest", new Vector3(0.42f, 0.3f, 0.27f), Vector2.one, new Vector2(0.78f, 0.85f), new Vector3(0, 0.32f, 0)), mArmor);
        Part(torso, LowPolyMesh.Box("K_ChestRidge", new Vector3(0.035f, 0.26f, 0.03f), new Vector3(0, 0.32f, 0.128f)), mTrim, default, new Vector3(-4f, 0, 0));
        Part(torso, LowPolyMesh.Prism("K_Gorget", 8, 0.13f, 0.10f, 0.07f, new Vector3(0, 0.46f, 0)), mArmor);

        // ---- head
        var head = Joint("Head", torso, new Vector3(0f, 0.53f, 0f));
        Part(head, LowPolyMesh.Prism("K_Neck", 6, 0.055f, 0.055f, 0.07f, Vector3.zero), mDark);
        Part(head, LowPolyMesh.Prism("K_Helm", 8, 0.12f, 0.125f, 0.2f, new Vector3(0, 0.05f, 0), new Vector2(0.95f, 1.05f)), mArmor);
        Part(head, LowPolyMesh.Ball("K_HelmDome", 0.125f, new Vector3(1f, 0.62f, 1.05f), new Vector3(0, 0.25f, 0)), mArmor);
        Part(head, LowPolyMesh.Box("K_Visor", new Vector3(0.17f, 0.03f, 0.02f), new Vector3(0, 0.18f, 0.124f)), mVisor);
        Part(head, LowPolyMesh.Box("K_FaceRidge", new Vector3(0.025f, 0.09f, 0.02f), new Vector3(0, 0.10f, 0.127f)), mTrim);
        Part(head, LowPolyMesh.Box("K_Crest", new Vector3(0.035f, 0.1f, 0.3f), new Vector2(1f, 0.8f), Vector2.one, new Vector3(0, 0.33f, -0.02f)), mCloth);

        // ---- cape
        var cape = Joint("Cape", torso, new Vector3(0f, 0.45f, -0.145f));
        Part(cape, LowPolyMesh.Box("K_Cape", new Vector3(0.40f, 0.95f, 0.025f), Vector2.one, new Vector2(1.25f, 1f), new Vector3(0, -0.47f, 0)), mCloth);

        // ---- arms (right holds the sword, left casts magic)
        foreach (int side in new[] { 1, -1 })
        {
            string s = side > 0 ? "R" : "L";
            var shoulder = Joint("Shoulder_" + s, torso, new Vector3(0.24f * side, 0.42f, 0f));
            Part(shoulder, LowPolyMesh.Ball("K_Pauldron", 0.12f, new Vector3(1.15f, 0.85f, 1.1f), Vector3.zero), mArmor, new Vector3(0.03f * side, 0.03f, 0));
            Part(shoulder, LowPolyMesh.Prism("K_PauldronRim", 8, 0.135f, 0.13f, 0.03f, Vector3.zero, new Vector2(1.1f, 1.05f)), mTrim, new Vector3(0.03f * side, -0.05f, 0));
            Part(shoulder, LowPolyMesh.Prism("K_UpperArm", 6, 0.055f, 0.06f, 0.26f, new Vector3(0, -0.28f, 0)), mDark);

            var elbow = Joint("Elbow_" + s, shoulder, new Vector3(0f, -0.30f, 0f));
            Part(elbow, LowPolyMesh.Ball("K_ElbowCop", 0.06f, new Vector3(1f, 1f, 1.1f), Vector3.zero), mArmor);
            Part(elbow, LowPolyMesh.Prism("K_Vambrace", 6, 0.055f, 0.065f, 0.22f, new Vector3(0, -0.24f, 0)), mArmor);
            Part(elbow, LowPolyMesh.Prism("K_Cuff", 8, 0.075f, 0.07f, 0.05f, new Vector3(0, -0.27f, 0)), mTrim);

            var hand = Joint("Hand_" + s, elbow, new Vector3(0f, -0.29f, 0f));
            Part(hand, LowPolyMesh.Box("K_Fist", new Vector3(0.08f, 0.09f, 0.09f), new Vector3(0, -0.045f, 0)), mDark);

            if (side > 0) BuildSword(hand, new Vector3(0f, -0.05f, 0f));
            else magicPoint = Joint("MagicPoint", hand, new Vector3(0f, -0.08f, 0.07f));
        }

        // ---- legs
        foreach (int side in new[] { 1, -1 })
        {
            string s = side > 0 ? "R" : "L";
            var leg = Joint("Leg_" + s, hips, new Vector3(0.1f * side, -0.04f, 0f));
            Part(leg, LowPolyMesh.Prism("K_Thigh", 6, 0.07f, 0.085f, 0.40f, new Vector3(0, -0.42f, 0)), mDark);
            Part(leg, LowPolyMesh.Box("K_ThighPlate", new Vector3(0.12f, 0.30f, 0.03f), Vector2.one, new Vector2(0.8f, 1f), new Vector3(0, -0.2f, 0.075f)), mArmor);

            var knee = Joint("Knee_" + s, leg, new Vector3(0f, -0.44f, 0f));
            Part(knee, LowPolyMesh.Ball("K_KneeCop", 0.06f, new Vector3(1f, 1f, 0.9f), new Vector3(0, 0, 0.05f)), mArmor);
            Part(knee, LowPolyMesh.Prism("K_Greave", 6, 0.058f, 0.072f, 0.38f, new Vector3(0, -0.40f, 0)), mArmor);

            var foot = Joint("Foot_" + s, knee, new Vector3(0f, -0.42f, 0f));
            Part(foot, LowPolyMesh.Box("K_Sabaton", new Vector3(0.11f, 0.08f, 0.24f), new Vector2(0.85f, 0.8f), Vector2.one, new Vector3(0, -0.04f, 0.04f)), mArmor);
        }
    }

    // ------------------------------------------------------------------ custom model (e.g. the Maya-made hero)
    void AddCustomModel(Transform root)
    {
        GameObject go = null;
#if UNITY_EDITOR
        if (!Application.isPlaying) go = PrefabUtility.InstantiatePrefab(customModel, root) as GameObject;
#endif
        if (!go) go = Instantiate(customModel, root);
        go.name = customModel.name;
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.Euler(0f, customModelYaw, 0f);

        // a humanoid (e.g. Human Basic Motions' HumanM_Model): keep its Animator and play real animations
        var anim = go.GetComponentInChildren<Animator>(true);
        if (anim && anim.avatar && anim.avatar.isHuman)
        {
            SetUpHumanoid(go, anim);
            return;
        }

        foreach (var a in go.GetComponentsInChildren<Animator>(true))
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) { DestroyImmediate(a); continue; }
#endif
            Destroy(a);
        }

        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "SwordTip") swordTip = t;
            else if (t.name == "MagicPoint") magicPoint = t;
        }
        if (!swordTip || !magicPoint)
            Debug.LogWarning("[Knight Body] The custom model has no 'SwordTip' / 'MagicPoint' joint; attacks will use rough positions.", this);
        if (animeMaterials) AnimeMaterials(go);
    }

    void SetUpHumanoid(GameObject go, Animator anim)
    {
        anim.runtimeAnimatorController = null;
        anim.applyRootMotion = false;

        // sword in the right hand, magic point at the left hand (the rig lines the sword up when the game starts)
        var rightHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        if (rightHand) BuildSword(rightHand, Vector3.zero);
        if (leftHand) magicPoint = Joint("MagicPoint", leftHand, Vector3.zero);

        var loco = GetComponent<HumanoidLocomotion>();
        if (!loco) loco = Add<HumanoidLocomotion>();
        loco.animator = anim;
#if UNITY_EDITOR
        if (!Application.isPlaying) loco.FindPackClips(customModel.name.Contains("HumanF"));
#endif
    }

    // the sword: built along +Y with the grip at the origin
    void BuildSword(Transform parent, Vector3 localPos)
    {
        if (!mLeather) mLeather = Mat("Knight_Leather", leather, 0f, 0.25f);
        if (!mTrim) mTrim = Mat("Knight_Trim", trim, 0.9f, 0.6f);
        if (!mBlade) mBlade = Mat("Knight_Blade", blade, 0.95f, 0.8f);
        var sword = Joint("Sword", parent, localPos);
        sword.localRotation = Quaternion.Euler(90f, 0f, 0f);       // blade points forward when the arm hangs down
        Part(sword, LowPolyMesh.Prism("K_Grip", 6, 0.022f, 0.022f, 0.2f, new Vector3(0, -0.1f, 0)), mLeather);
        Part(sword, LowPolyMesh.Ball("K_Pommel", 0.035f, Vector3.one, new Vector3(0, -0.12f, 0)), mTrim);
        Part(sword, LowPolyMesh.Box("K_Guard", new Vector3(0.26f, 0.035f, 0.05f), new Vector2(0.7f, 1f), Vector2.one, new Vector3(0, 0.1f, 0)), mTrim);
        Part(sword, LowPolyMesh.Blade("K_Blade", 0.9f, 0.07f, 0.018f, 0.14f, new Vector3(0, 0.115f, 0)), mBlade);
        swordTip = Joint("SwordTip", sword, new Vector3(0f, 1.0f, 0f));
    }

    // matte, soft materials using each imported material's colour (metal parts keep a little shine)
    void AnimeMaterials(GameObject go)
    {
        var made = new System.Collections.Generic.Dictionary<string, Material>();
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var src = mats[i];
                if (!src) continue;
                string n = src.name.Replace("M_", "");
                if (!made.TryGetValue(n, out Material m))
                {
                    Color c = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : src.color;
                    bool metal = n.Contains("Gold") || n.Contains("Blade");
                    bool eye = n.Contains("Eye") || n.Contains("Iris") || n.Contains("Pupil");
                    m = Mat("Hero_" + n, c, metal ? 0.7f : 0f, metal ? 0.6f : eye ? 0.7f : 0.12f, default, "Assets/_Game/Player/Hero");
                    made[n] = m;
                }
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
    }

    static Transform Joint(string name, Transform parent, Vector3 localPos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    void Part(Transform parent, Mesh mesh, Material mat, Vector3 localPos = default, Vector3 localEuler = default)
    {
        var go = new GameObject(mesh.name.Replace("K_", ""));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(localEuler);
        go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mesh);
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
    }

    // ------------------------------------------------------------------ assets
    Mesh SaveMesh(Mesh m)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            string path = $"{Folder}/Meshes/{m.name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(m, existing);
                return existing;
            }
            Directory.CreateDirectory($"{Folder}/Meshes");
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
#endif
        return m;
    }

    Material Mat(string name, Color c, float metallic, float smooth, Color emission = default, string folder = Folder)
    {
        Material m = null;
#if UNITY_EDITOR
        string path = $"{folder}/Materials/{name}.mat";
        if (!Application.isPlaying) m = AssetDatabase.LoadAssetAtPath<Material>(path);
#endif
        bool isNew = !m;
        if (isNew)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            m = new Material(shader) { name = name };
        }
        SetColours(m, c, metallic, smooth, emission);
#if UNITY_EDITOR
        if (isNew && !Application.isPlaying)
        {
            Directory.CreateDirectory($"{folder}/Materials");
            AssetDatabase.CreateAsset(m, path);
        }
        else if (!Application.isPlaying) EditorUtility.SetDirty(m);
#endif
        return m;
    }

    static void SetColours(Material m, Color c, float metallic, float smooth, Color emission)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (emission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
    }

    // colour changes in the Inspector update the saved materials straight away
    void ApplyColours()
    {
#if UNITY_EDITOR
        void Set(string n, Color c, float met, float sm, Color em = default)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Materials/{n}.mat");
            if (!m) return;
            SetColours(m, c, met, sm, em);
            EditorUtility.SetDirty(m);
        }
        Set("Knight_Armor", armor, 0.75f, 0.55f);
        Set("Knight_DarkMetal", darkMetal, 0.6f, 0.4f);
        Set("Knight_Trim", trim, 0.9f, 0.6f);
        Set("Knight_Cloth", cloth, 0f, 0.15f);
        Set("Knight_Leather", leather, 0f, 0.25f);
        Set("Knight_Blade", blade, 0.95f, 0.8f);
        Set("Knight_Visor", Color.black, 0f, 0.5f, visorGlow * 3f);
#endif
    }

    static Bounds KnightBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
