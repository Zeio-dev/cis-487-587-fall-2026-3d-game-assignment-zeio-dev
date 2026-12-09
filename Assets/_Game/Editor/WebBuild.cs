using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the browser (Web / WebGL) version of the game into the "docs" folder at the top of the repository, ready for
/// GitHub Pages (Settings > Pages > Deploy from a branch > main, /docs).
///
///   Tools > Web Build > Build Web Version (docs folder)   - everything below, then the build
///   Tools > Web Build > Prepare Only (no build)           - settings + assets only
///
/// What "prepare" does:
///   - Compression Format = Disabled (GitHub Pages can't serve Unity's compressed files without it).
///     If any file ends up over GitHub's 100 MB limit it rebuilds with Gzip + Decompression Fallback instead.
///   - Saves the player's animation clips in a Resources asset (HumanoidClipSet) so the build always has them.
///   - Makes small "keeper" materials in Resources for every shader + keyword combo the code creates at runtime
///     (glowing, see-through, additive...). Without them Unity strips those shader variants from builds and the
///     effects show up pink or invisible.
///   - Makes sure SampleScene is in the build.
/// </summary>
[InitializeOnLoad]
public static class WebBuild
{
    const string ResFolder = "Assets/_Game/Resources/WebBuild";
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    const long GitHubFileLimit = 95L * 1024 * 1024;   // GitHub refuses files over 100 MB; keep a margin

    static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
    static string DocsFolder => Path.Combine(ProjectRoot, "docs");

    static WebBuild()
    {
        // make the clip set once, so Play mode and every build have the player's animations
        EditorApplication.delayCall += () =>
        {
            if (!Application.isPlaying && !AssetDatabase.LoadAssetAtPath<HumanoidClipSet>(ClipSetPath)) SaveClipSet();
        };
    }

    // ===================================================================== menus
    [MenuItem("Tools/Web Build/Build Web Version (docs folder)")]
    static void BuildMenu()
    {
        if (!Prepare()) return;
        if (!ClearOldBuild()) return;

        var report = Build();
        if (report == null) return;

        // too big for GitHub? rebuild compressed (the browser decompresses it itself)
        var big = TooBig();
        if (big.Length > 0)
        {
            Debug.LogWarning("[Web Build] Over GitHub's 100 MB limit: " + string.Join(", ", big) + ". Rebuilding with Gzip.");
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            if (!ClearOldBuild()) return;
            report = Build();
            if (report == null) return;
            big = TooBig();
        }

        File.WriteAllText(Path.Combine(DocsFolder, ".nojekyll"), "");   // GitHub Pages: serve files as they are
        PatchIndexHtml();

        long total = Directory.GetFiles(DocsFolder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        string msg = $"Web build finished in the 'docs' folder ({total / (1024f * 1024f):0.#} MB).\n\n";
        if (big.Length > 0)
            msg += "WARNING: still over GitHub's 100 MB file limit: " + string.Join(", ", big) +
                   "\nLower texture sizes or remove unused assets, then build again.\n\n";
        msg += "Next:\n1. Commit and push the docs folder.\n2. On GitHub: Settings > Pages > Deploy from a branch > main, /docs.\n" +
               "3. Wait a minute or two, then open the link shown there.";
        Debug.Log("[Web Build] " + msg);
        EditorUtility.DisplayDialog("Web Build", msg, "OK");
        EditorUtility.RevealInFinder(Path.Combine(DocsFolder, "index.html"));
    }

    [MenuItem("Tools/Web Build/Prepare Only (no build)")]
    static void PrepareMenu()
    {
        if (Prepare())
            EditorUtility.DisplayDialog("Web Build", "Web settings applied, player clips and shader keepers saved in " + ResFolder + ".", "OK");
    }

    // ===================================================================== prepare
    static bool Prepare()
    {
        if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Web Build", "Stop Play mode first.", "OK"); return false; }
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

        EnsureFolder(ResFolder);
        SaveClipSet();
        SaveShaderKeepers();

        FixRenderPipelineAssets();
        if (!FixScene()) return false;

        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.dataCaching = true;
        // behave like the editor: a script error (e.g. a null reference) is logged with its C# stack trace and the
        // game keeps running. The default ("explicitly thrown only") has no null checks, so the same mistake
        // crashes the browser game or silently corrupts memory.
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace;

        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == ScenePath))
        {
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        AssetDatabase.SaveAssets();
        return true;
    }

    /// <summary>
    /// Every quality level's URP asset (the web uses the "Mobile" one):
    ///  - Additional Light Shadows ON. With it off, URP never binds the extra lights' shadow map, the lit shaders
    ///    sample a plain colour texture as a shadow map instead, and WebGL refuses to draw (GL_INVALID_OPERATION
    ///    "Mismatch between texture format and sampler type") - the whole world vanishes, only the UI and sky show.
    ///  - Render Scale 1: no upscaling pass (its FSR shader isn't available on WebGL, which also skips post-processing).
    /// </summary>
    static void FixRenderPipelineAssets()
    {
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            var rp = QualitySettings.GetRenderPipelineAssetAt(i);
            if (!rp) continue;
            var so = new SerializedObject(rp);
            bool changed = false;
            var shadows = so.FindProperty("m_AdditionalLightShadowsSupported");
            if (shadows != null && !shadows.boolValue) { shadows.boolValue = true; changed = true; }
            var scale = so.FindProperty("m_RenderScale");
            if (scale != null && !Mathf.Approximately(scale.floatValue, 1f)) { scale.floatValue = 1f; changed = true; }
            // light cookies: WebGL has no single-channel (Grayscale) cookie atlas; use 8-bit colour (ColorHigh)
            var cookie = so.FindProperty("m_AdditionalLightsCookieFormat");
            if (cookie != null && cookie.intValue <= 1) { cookie.intValue = 3; changed = true; }
            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rp);
                Debug.Log($"[Web Build] {rp.name}: Additional Light Shadows on, Render Scale 1, colour light cookies.");
            }
        }
    }

    /// <summary>
    /// Saves into the scene the fixes the game otherwise makes (with a warning) every time it starts:
    /// the player's 'What Is Ground' layers and the Cinder Warden's model placement.
    /// </summary>
    static bool FixScene()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (!File.Exists(Path.Combine(ProjectRoot, ScenePath))) return true;
            scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ScenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
        }

        bool changed = false;
        foreach (var pm in Object.FindObjectsByType<PlayerMovement>(FindObjectsInactive.Include))
        {
            if (pm.whatIsGround.value != 0) continue;
            int playerLayer = LayerMask.NameToLayer("whatIsPlayer");
            Undo.RecordObject(pm, "Fix What Is Ground");
            pm.whatIsGround = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;
            EditorUtility.SetDirty(pm);
            Debug.Log("[Web Build] Player Movement: 'What Is Ground' set to every layer except whatIsPlayer.", pm);
            changed = true;
        }
        foreach (var w in Object.FindObjectsByType<CinderWarden>(FindObjectsInactive.Include))
        {
            if (!w.FixModelInScene()) continue;
            EditorUtility.SetDirty(w);
            Debug.Log($"[Web Build] Cinder Warden '{w.name}': model stood back up on its feet.", w);
            changed = true;
        }

        if (changed && !UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene))
        {
            EditorUtility.DisplayDialog("Web Build", "Couldn't save the scene after fixing it. Save it yourself and build again.", "OK");
            return false;
        }
        return true;
    }

    /// <summary>
    /// The page Unity generates: opt in to automatic saving of persistent data (PlayerPrefs such as mouse settings).
    /// Without it, Unity warns that its old manual sync is deprecated.
    /// </summary>
    static void PatchIndexHtml()
    {
        string path = Path.Combine(DocsFolder, "index.html");
        if (!File.Exists(path)) return;
        string html = File.ReadAllText(path);
        if (html.Contains("autoSyncPersistentDataPath")) return;
        int i = html.IndexOf("var config = {", System.StringComparison.Ordinal);
        if (i < 0) { Debug.LogWarning("[Web Build] Couldn't find the config in index.html; persistent data sync left as is."); return; }
        i += "var config = {".Length;
        html = html.Insert(i, "\n        autoSyncPersistentDataPath: true,");
        File.WriteAllText(path, html);
    }

    static string ClipSetPath => ResFolder + "/PlayerClips.asset";

    /// <summary>Saves the player's clips: from the scene's Humanoid Locomotion if it has them, else from the pack.</summary>
    static void SaveClipSet()
    {
        EnsureFolder(ResFolder);
        var set = AssetDatabase.LoadAssetAtPath<HumanoidClipSet>(ClipSetPath);
        if (!set)
        {
            set = ScriptableObject.CreateInstance<HumanoidClipSet>();
            AssetDatabase.CreateAsset(set, ClipSetPath);
        }

        var loco = Object.FindAnyObjectByType<HumanoidLocomotion>(FindObjectsInactive.Include);
        var body = Object.FindAnyObjectByType<KnightBody>(FindObjectsInactive.Include);
        bool female = !(body && body.customModel && body.customModel.name.Contains("HumanM"));
        var pack = HumanoidLocomotion.PackClips(female);

        set.idle = loco && loco.idle ? loco.idle : pack[0];
        set.walk = loco && loco.walk ? loco.walk : pack[1];
        set.run = loco && loco.run ? loco.run : pack[2];
        set.sprint = loco && loco.sprint ? loco.sprint : pack[3];
        set.fall = loco && loco.fall ? loco.fall : pack[4];
        set.roll = loco && loco.roll ? loco.roll : pack[5];
        set.kneel = loco && loco.kneel ? loco.kneel : pack[6];
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
    }

    /// <summary>One material per shader + keyword combo the game's code makes at runtime, so builds keep them.</summary>
    static void SaveShaderKeepers()
    {
        const string lit = "Universal Render Pipeline/Lit";
        const string unlit = "Universal Render Pipeline/Unlit";
        const string particles = "Universal Render Pipeline/Particles/Unlit";

        Keeper("Lit_Opaque", lit, transparent: false, additive: false, emission: false);
        Keeper("Lit_Opaque_Glow", lit, transparent: false, additive: false, emission: true);
        Keeper("Lit_Transparent", lit, transparent: true, additive: false, emission: false);
        Keeper("Lit_Transparent_Glow", lit, transparent: true, additive: false, emission: true);
        Keeper("Lit_Additive_Glow", lit, transparent: true, additive: true, emission: true);
        Keeper("Unlit_Opaque", unlit, transparent: false, additive: false, emission: false);
        Keeper("Unlit_Transparent", unlit, transparent: true, additive: false, emission: false);
        Keeper("Unlit_Additive", unlit, transparent: true, additive: true, emission: false);
        Keeper("Particles_Transparent", particles, transparent: true, additive: false, emission: false);
        Keeper("Particles_Additive", particles, transparent: true, additive: true, emission: false);
    }

    static void Keeper(string name, string shaderName, bool transparent, bool additive, bool emission)
    {
        var shader = Shader.Find(shaderName);
        if (!shader) { Debug.LogWarning("[Web Build] Shader not found: " + shaderName); return; }

        string path = $"{ResFolder}/Keep_{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.shaderKeywords = new string[0];

        if (emission)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.white);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        if (transparent)
        {
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(m);
    }

    // ===================================================================== build
    static BuildReport Build()
    {
        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = DocsFolder,
            target = BuildTarget.WebGL,
            targetGroup = BuildTargetGroup.WebGL,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
        {
            EditorUtility.DisplayDialog("Web Build", $"The build failed ({report.summary.result}). See the Console for the errors.", "OK");
            return null;
        }
        return report;
    }

    /// <summary>Removes only the files a previous web build made (never anything else in docs).</summary>
    static bool ClearOldBuild()
    {
        if (!Directory.Exists(DocsFolder)) return true;
        bool isOurs = File.Exists(Path.Combine(DocsFolder, "index.html")) || Directory.Exists(Path.Combine(DocsFolder, "Build"))
                      || Directory.GetFileSystemEntries(DocsFolder).Length == 0;
        if (!isOurs)
        {
            EditorUtility.DisplayDialog("Web Build", "There's already a 'docs' folder that isn't a web build. Move or rename it first " +
                                                     "(put your write-ups in a 'Documentation' folder instead).", "OK");
            return false;
        }
        foreach (var d in new[] { "Build", "TemplateData", "StreamingAssets" })
            if (Directory.Exists(Path.Combine(DocsFolder, d))) Directory.Delete(Path.Combine(DocsFolder, d), true);
        foreach (var f in new[] { "index.html", ".nojekyll" })
            if (File.Exists(Path.Combine(DocsFolder, f))) File.Delete(Path.Combine(DocsFolder, f));
        return true;
    }

    static string[] TooBig() =>
        Directory.GetFiles(DocsFolder, "*", SearchOption.AllDirectories)
                 .Where(f => new FileInfo(f).Length > GitHubFileLimit)
                 .Select(f => $"{Path.GetFileName(f)} ({new FileInfo(f).Length / (1024 * 1024)} MB)").ToArray();

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
