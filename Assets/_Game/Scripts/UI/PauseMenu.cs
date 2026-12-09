using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Esc (or P) pauses the game: everything stops, the cursor is freed and a panel lists every control
/// (read live from the player, see ControlsList) with Resume / Mouse Settings / Restart / Quit buttons.
/// Made automatically by Game HUD when the game starts.
/// </summary>
[AddComponentMenu("UI/Pause Menu")]
public class PauseMenu : MonoBehaviour
{
    public KeyCode pauseKey = KeyCode.Escape;
    public KeyCode altPauseKey = KeyCode.P;

    /// <summary>True while the game is paused (player scripts ignore input then).</summary>
    public static bool IsPaused { get; private set; }
    /// <summary>True when a pause menu exists (Player Cam then leaves Esc to it).</summary>
    public static bool Exists => instance;

    static PauseMenu instance;
    GameObject root, panel;
    Button settingsButton;
    PlayerCam cam;
    bool settingsOpen;
    CursorLockMode lockWas;
    bool cursorWas;

    public static void Ensure(Transform hud)
    {
        if (instance || hud.GetComponentInChildren<PauseMenu>(true)) return;
        var go = new GameObject("Pause Menu", typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(hud, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        go.AddComponent<PauseMenu>();
    }

    private void Awake()
    {
        instance = this;
        IsPaused = false;
    }

    private void OnDestroy()
    {
        if (instance == this) { instance = null; if (IsPaused) { IsPaused = false; Time.timeScale = 1f; AudioListener.pause = false; } }
    }

    private void Update()
    {
        bool pressed = Input.GetKeyDown(pauseKey) || (altPauseKey != KeyCode.None && Input.GetKeyDown(altPauseKey));
        if (settingsOpen)
        {
            // mouse settings window (drawn by Player Cam) closed itself -> back to the menu
            if (!cam || !cam.SettingsOpen) { settingsOpen = false; if (panel) panel.SetActive(true); }
            else if (pressed) { cam.ShowSettings(false); settingsOpen = false; if (panel) panel.SetActive(true); }
            pressed = false;
        }
        if (ExitScreen.Showing) pressed = false;                        // the level is over: no pause menu on top
        if (pressed) SetPaused(!IsPaused);
        if (IsPaused && Time.timeScale != 0f) Time.timeScale = 0f;     // e.g. a hit-stop ending mid-pause
    }

    public void SetPaused(bool on)
    {
        if (on == IsPaused) return;
        IsPaused = on;
        if (on)
        {
            if (!root) Build();
            lockWas = Cursor.lockState; cursorWas = Cursor.visible;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            cam = FindAnyObjectByType<PlayerCam>();
            if (settingsButton) settingsButton.gameObject.SetActive(cam && cam.isActiveAndEnabled);
            RefreshControls();
            root.SetActive(true);
            panel.SetActive(true);
            transform.SetAsLastSibling();
        }
        else
        {
            if (settingsOpen && cam) cam.ShowSettings(false);
            settingsOpen = false;
            if (root) root.SetActive(false);
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = lockWas; Cursor.visible = cursorWas;
        }
    }

    // ===================================================================== UI
    RectTransform columns;

    void Build()
    {
        var rt = (RectTransform)transform;
        root = UiKit.Fill("Overlay", rt).gameObject;
        UiKit.Image((RectTransform)root.transform, new Color(0.02f, 0.03f, 0.07f, 0.72f), raycast: true);

        var p = UiKit.Box("Panel", root.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1360f, 880f));
        panel = p.gameObject;
        UiKit.Image(p, new Color(0.06f, 0.09f, 0.16f, 0.96f));
        var frame = p.gameObject.AddComponent<Outline>();
        frame.effectColor = new Color(0.45f, 0.7f, 1f, 0.8f);
        frame.effectDistance = new Vector2(3f, -3f);

        UiKit.Text(UiKit.Box("Title", p, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(800f, 80f)),
                   "PAUSED", 64, TextAnchor.MiddleCenter, Color.white);
        UiKit.Text(UiKit.Box("Subtitle", p, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -100f), new Vector2(800f, 36f)),
                   "CONTROLS", 28, TextAnchor.MiddleCenter, new Color(1f, 0.82f, 0.35f));

        columns = UiKit.Box("Controls", p, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1280f, 590f));

        float y = 30f;
#if UNITY_WEBGL && !UNITY_EDITOR
        // in a browser the game can't close itself, so no Quit button
        UiKit.Button(p, "Resume", new Vector2(-300f, y), new Vector2(260f, 64f), () => SetPaused(false));
        settingsButton = UiKit.Button(p, "Mouse Settings", new Vector2(0f, y), new Vector2(260f, 64f), OpenSettings);
        UiKit.Button(p, "Restart", new Vector2(300f, y), new Vector2(260f, 64f), Restart);
#else
        UiKit.Button(p, "Resume", new Vector2(-450f, y), new Vector2(260f, 64f), () => SetPaused(false));
        settingsButton = UiKit.Button(p, "Mouse Settings", new Vector2(-150f, y), new Vector2(260f, 64f), OpenSettings);
        UiKit.Button(p, "Restart", new Vector2(150f, y), new Vector2(260f, 64f), Restart);
        UiKit.Button(p, "Quit", new Vector2(450f, y), new Vector2(260f, 64f), Quit);
#endif
        root.SetActive(false);
    }

    // two columns: Movement / Combat / Other on the left, Defense / Ultimate on the right
    void RefreshControls()
    {
        for (int i = columns.childCount - 1; i >= 0; i--) Destroy(columns.GetChild(i).gameObject);
        var sections = ControlsList.All();
        float[] colY = { 0f, 0f };
        const float colW = 620f, chipW = 220f, rowH = 40f;
        foreach (var s in sections)
        {
            int col = s.title == "DEFENSE" || s.title == "ULTIMATE" ? 1 : 0;
            float x = col * (colW + 40f);
            UiKit.Text(UiKit.Box(s.title, columns, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -colY[col]), new Vector2(colW, 34f)),
                       s.title, 24, TextAnchor.MiddleLeft, new Color(0.55f, 0.8f, 1f));
            colY[col] += 40f;
            foreach (var r in s.rows)
            {
                UiKit.KeyChip(columns, r.keys, new Vector2(x, -colY[col]), chipW, rowH - 6f, 20);
                UiKit.Text(UiKit.Box("Action", columns, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x + chipW + 16f, -colY[col]), new Vector2(colW - chipW - 16f, rowH - 6f)),
                           r.action, 22, TextAnchor.MiddleLeft, Color.white, bold: false);
                colY[col] += rowH;
            }
            colY[col] += 14f;
        }
    }

    void OpenSettings()
    {
        if (!cam) return;
        settingsOpen = true;
        panel.SetActive(false);
        cam.ShowSettings(true);
    }

    void Restart()
    {
        SetPaused(false);
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) { SceneManager.LoadScene(scene.buildIndex); return; }
#if UNITY_EDITOR
        // not in Build Settings: still works in the editor
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#endif
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
