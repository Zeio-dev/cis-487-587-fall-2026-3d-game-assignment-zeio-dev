using UnityEngine;

/// <summary>
/// Lives on the Player. Finds the nearest Interactable in range, shows its prompt,
/// and uses it when Interact (E / D-pad Up) is pressed.
/// Added automatically by any Interactable at startup; you can also add it by hand to tweak the prompt look.
/// </summary>
[RequireComponent(typeof(PlayerInputReader))]
public class PlayerInteractor : MonoBehaviour
{
    [Header("Prompt look")]
    public int fontSize = 22;
    [Tooltip("Vertical position of the prompt: 0 = top of screen, 1 = bottom.")]
    [Range(0f, 1f)] public float screenHeight = 0.75f;

    public Interactable Current { get; private set; }

    PlayerInputReader input;
    GUIStyle style;

    void Awake() => input = GetComponent<PlayerInputReader>();
    void OnEnable() => input.InteractPressed += OnInteract;
    void OnDisable() => input.InteractPressed -= OnInteract;

    void Update()
    {
        Current = null;
        float best = float.MaxValue;
        Vector3 me = transform.position;

        foreach (var it in Interactable.All)
        {
            if (!it || !it.CanInteract) continue;
            float sq = it.FlatSqrDistance(me);          // ignores height (key floating, gate pivot on floor)
            if (sq <= it.interactRange * it.interactRange && sq < best)
            {
                best = sq;
                Current = it;
            }
        }
    }

    void OnInteract()
    {
        if (Current && Current.CanInteract) Current.Interact(gameObject);
    }

    void OnGUI()
    {
        if (!Current) return;
        string msg = Current.Prompt;
        if (string.IsNullOrEmpty(msg)) return;

        style ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
        style.fontSize = fontSize;
        Vector2 size = style.CalcSize(new GUIContent(msg)) + new Vector2(40f, 16f);
        GUI.Box(new Rect((Screen.width - size.x) / 2f, Screen.height * screenHeight, size.x, size.y), msg, style);
    }
}
