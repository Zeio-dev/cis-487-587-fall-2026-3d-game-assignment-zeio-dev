using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The screen shown after stepping through the exit portal.
///
/// YOUR PICTURE: save a PNG as  Assets/_Game/Resources/Screens/Exit_Screen.png  (any size; it's shown full-screen,
/// keeping its shape, on black). It's picked up automatically, in the editor and in builds. You can also drag any
/// sprite into "Screen Image" on this component. Until there is a picture, a "DUNGEON CLEARED" placeholder shows.
///
/// Made automatically by Game HUD; the Exit Portal calls ExitScreen.Show().
/// </summary>
[AddComponentMenu("UI/Exit Screen")]
public class ExitScreen : MonoBehaviour
{
    public const string ResourcePath = "Screens/Exit_Screen";

    [Tooltip("The picture to show. Empty = Assets/_Game/Resources/Screens/Exit_Screen.png.")]
    public Sprite screenImage;
    [Tooltip("Show the picture stretched to fill the screen instead of keeping its shape.")]
    public bool stretchToFill = false;
    [Min(0.05f)] public float fadeSeconds = 1.2f;
    [Tooltip("Seconds before the buttons appear.")]
    [Min(0f)] public float buttonsDelay = 2f;
    public bool showButtons = true;

    public static bool Showing { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Showing = false;

    GameObject root, buttons;
    CanvasGroup group, buttonsGroup;
    float since = -1f;

    public static void Ensure(Transform hud)
    {
        if (hud.GetComponentInChildren<ExitScreen>(true)) return;
        var go = new GameObject("Exit Screen", typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(hud, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        go.AddComponent<ExitScreen>();
    }

    /// <summary>Fades the exit screen in (makes its own canvas if there's no HUD).</summary>
    public static void Show()
    {
        var s = FindAnyObjectByType<ExitScreen>(FindObjectsInactive.Include);
        if (!s)
        {
            var c = new GameObject("Exit Screen Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            c.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            c.GetComponent<Canvas>().sortingOrder = 500;
            var sc = c.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920f, 1080f);
            Ensure(c.transform);
            s = c.GetComponentInChildren<ExitScreen>();
        }
        s.gameObject.SetActive(true);
        s.Open();
    }

    private void OnDestroy() { if (since >= 0f) Showing = false; }

    void Open()
    {
        if (!root) Build();
        Showing = true;
        since = 0f;
        root.SetActive(true);
        if (buttons) buttons.SetActive(false);
        transform.SetAsLastSibling();
        if (PauseMenu.IsPaused) Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Update()
    {
        if (since < 0f) return;
        since += Time.unscaledDeltaTime;
        group.alpha = Mathf.Clamp01(since / fadeSeconds);
        if (buttons && since >= buttonsDelay)
        {
            if (!buttons.activeSelf) buttons.SetActive(true);
            buttonsGroup.alpha = Mathf.Clamp01((since - buttonsDelay) / 0.5f);
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    Sprite Picture()
    {
        if (screenImage) return screenImage;
        var sp = Resources.Load<Sprite>(ResourcePath);
        if (sp) return sp;
        var tex = Resources.Load<Texture2D>(ResourcePath);       // imported as a plain texture: make a sprite of it
        return tex ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f)) : null;
    }

    void Build()
    {
        root = UiKit.Fill("Overlay", transform).gameObject;
        group = root.AddComponent<CanvasGroup>();
        UiKit.Image((RectTransform)root.transform, Color.black, raycast: true);    // blocks clicks to the game

        var pic = Picture();
        if (pic)
        {
            var img = UiKit.Image(UiKit.Fill("Picture", root.transform), Color.white);
            img.sprite = pic;
            img.preserveAspect = !stretchToFill;
        }
        else
        {
            // placeholder until the PNG is added
            var t = UiKit.Text(UiKit.Box("Title", root.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1400f, 160f)),
                               "DUNGEON CLEARED", 110, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.4f));
            var o = t.GetComponent<Outline>(); o.effectDistance = new Vector2(4f, -4f);
            UiKit.Text(UiKit.Box("Hint", root.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(1400f, 50f)),
                       "(Put your picture at Assets/_Game/Resources/Screens/Exit_Screen.png)", 24, TextAnchor.MiddleCenter,
                       new Color(0.7f, 0.7f, 0.75f), bold: false);
        }

        if (showButtons)
        {
            var b = UiKit.Box("Buttons", root.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(700f, 90f));
            buttons = b.gameObject;
            buttonsGroup = buttons.AddComponent<CanvasGroup>();
#if UNITY_WEBGL && !UNITY_EDITOR
            UiKit.Button(b, "Play Again", new Vector2(0f, 10f), new Vector2(300f, 70f), PlayAgain);   // browsers can't quit
#else
            UiKit.Button(b, "Play Again", new Vector2(-170f, 10f), new Vector2(300f, 70f), PlayAgain);
            UiKit.Button(b, "Quit", new Vector2(170f, 10f), new Vector2(300f, 70f), Quit);
#endif
        }
        root.SetActive(false);
    }

    void PlayAgain()
    {
        Showing = false;
        Time.timeScale = 1f;
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) { SceneManager.LoadScene(scene.buildIndex); return; }
#if UNITY_EDITOR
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
