using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The "YOU DIED" screen. When the player dies the screen darkens to red, the title fades in, and a moment later
/// a prompt asks to RESPAWN (button, Enter or R) or RESTART the level.
/// Made automatically by Game HUD when the game starts; talks to Player Death on the player.
/// </summary>
[AddComponentMenu("UI/Death Screen")]
public class DeathScreen : MonoBehaviour
{
    [Tooltip("Seconds after dying before the respawn prompt appears.")]
    [Min(0f)] public float promptDelay = 1.6f;
    public KeyCode[] respawnKeys = { KeyCode.Return, KeyCode.KeypadEnter, KeyCode.R };

    PlayerDeath death;
    GameObject root, prompt;
    Image shade;
    Text title;
    CanvasGroup promptGroup;
    float since = -1f;
    CursorLockMode lockWas;
    bool cursorWas;

    public static void Ensure(Transform hud)
    {
        if (hud.GetComponentInChildren<DeathScreen>(true)) return;
        var go = new GameObject("Death Screen", typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(hud, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        go.AddComponent<DeathScreen>();
    }

    private void Start() => Hook();

    void Hook()
    {
        if (death) return;
        var p = HudUtil.FindPlayer();
        if (!p || !p.GetComponent<Health>()) return;
        death = PlayerDeath.On(p);
        death.Died += OnDied;
        death.Respawned += OnRespawned;
    }

    private void OnDestroy()
    {
        if (death) { death.Died -= OnDied; death.Respawned -= OnRespawned; }
    }

    void OnDied()
    {
        if (!root) Build();
        since = 0f;
        root.SetActive(true);
        prompt.SetActive(false);
        transform.SetAsLastSibling();
        lockWas = Cursor.lockState; cursorWas = Cursor.visible;
    }

    void OnRespawned()
    {
        since = -1f;
        if (root) root.SetActive(false);
        Cursor.lockState = lockWas; Cursor.visible = cursorWas;
    }

    private void Update()
    {
        if (!death) { Hook(); return; }
        if (since < 0f || PauseMenu.IsPaused) return;
        since += Time.unscaledDeltaTime;

        // darken to red, title swells in
        float f = Mathf.Clamp01(since / 1.2f);
        shade.color = new Color(0.18f, 0f, 0f, 0.7f * f);
        var tc = title.color; tc.a = Mathf.Clamp01((since - 0.3f) / 0.8f); title.color = tc;
        title.transform.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((since - 0.3f) / 1.2f));

        if (since >= promptDelay)
        {
            if (!prompt.activeSelf)
            {
                prompt.SetActive(true);
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;   // so the buttons can be clicked
            }
            promptGroup.alpha = Mathf.Clamp01((since - promptDelay) / 0.4f);
            foreach (var k in respawnKeys)
                if (Input.GetKeyDown(k)) { Respawn(); break; }
        }
    }

    void Respawn() { if (death) death.Respawn(); }

    void Restart()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.buildIndex >= 0) { SceneManager.LoadScene(scene.buildIndex); return; }
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#endif
    }

    void Build()
    {
        root = UiKit.Fill("Overlay", transform).gameObject;
        shade = UiKit.Image((RectTransform)root.transform, new Color(0.18f, 0f, 0f, 0f), raycast: true);

        title = UiKit.Text(UiKit.Box("Title", root.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(1200f, 160f)),
                           "YOU DIED", 130, TextAnchor.MiddleCenter, new Color(0.85f, 0.12f, 0.1f, 0f));
        var o = title.GetComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 1f); o.effectDistance = new Vector2(4f, -4f);

        var p = UiKit.Box("Prompt", root.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -90f), new Vector2(720f, 240f));
        prompt = p.gameObject;
        promptGroup = prompt.AddComponent<CanvasGroup>();
        UiKit.Image(p, new Color(0.05f, 0.05f, 0.09f, 0.9f));
        var edge = p.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(0.85f, 0.25f, 0.2f, 0.9f);
        edge.effectDistance = new Vector2(3f, -3f);
        UiKit.Text(UiKit.Box("Question", p, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(680f, 60f)),
                   "Respawn?", 44, TextAnchor.MiddleCenter, Color.white);
        UiKit.Button(p, "Respawn", new Vector2(-150f, 70f), new Vector2(260f, 70f), Respawn);
        UiKit.Button(p, "Restart Level", new Vector2(150f, 70f), new Vector2(260f, 70f), Restart);
        UiKit.Text(UiKit.Box("Hint", p, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(680f, 36f)),
                   "Press Enter or R to respawn", 22, TextAnchor.MiddleCenter, new Color(0.75f, 0.75f, 0.8f), bold: false);
        root.SetActive(false);
    }
}
