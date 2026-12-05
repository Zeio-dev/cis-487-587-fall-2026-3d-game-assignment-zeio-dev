using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// The player's magic gauge. Lives on the Player (added automatically by Crystal Setup / Crystal Pickup,
/// or by hand: Add Component > Player > Player Magic).
/// Crystals fill it; other scripts can spend it with TrySpend(amount) (e.g. a skill).
/// Draws a simple on-screen bar until you make a proper UI.
/// </summary>
[AddComponentMenu("Player/Player Magic")]
public class PlayerMagic : MonoBehaviour
{
    [Header("Gauge")]
    [Min(1f)] public float maxMagic = 100f;
    [Tooltip("Magic at the start of the game.")]
    [Min(0f)] public float startingMagic = 0f;

    [Tooltip("Live readout while playing.")]
    [SerializeField] float currentMagic;

    [Header("On-screen bar (placeholder UI)")]
    public bool showBar = true;
    [Tooltip("Top-left corner of the bar, in pixels from the bottom-left of the screen.")]
    public Vector2 barPosition = new Vector2(20f, 20f);
    public Vector2 barSize = new Vector2(260f, 22f);
    public Color fillColor = new Color(0.2f, 0.7f, 1f);
    public Color fullColor = new Color(0.55f, 0.9f, 1f);
    public Color backColor = new Color(0f, 0f, 0f, 0.6f);

    [Header("Events")]
    [Tooltip("Runs whenever the gauge changes (passes the new value).")]
    public UnityEvent<float> onMagicChanged;
    [Tooltip("Runs when the gauge becomes full.")]
    public UnityEvent onFull;

    public float Current => currentMagic;
    public float Max => maxMagic;
    public float Fraction => maxMagic > 0f ? currentMagic / maxMagic : 0f;
    public bool IsFull => currentMagic >= maxMagic;

    /// <summary>While true (Player Ultimate active) spending magic costs nothing.</summary>
    public bool Unlimited { get; set; }

    /// <summary>Has at least this much magic (always true while Unlimited).</summary>
    public bool Has(float amount) => Unlimited || currentMagic >= amount;

    public event Action<float> MagicChanged;

    // Smoothly animated value for the bar, so gains slide in instead of jumping
    float shown;
    Texture2D white;

    private void Awake()
    {
        currentMagic = Mathf.Clamp(startingMagic, 0f, maxMagic);
        shown = currentMagic;
    }

    /// <summary>Adds magic (clamped to Max). Returns how much was actually added.</summary>
    public float Add(float amount)
    {
        if (amount <= 0f) return 0f;
        bool wasFull = IsFull;
        float before = currentMagic;
        currentMagic = Mathf.Min(maxMagic, currentMagic + amount);
        float added = currentMagic - before;
        if (added > 0f) Changed();
        if (!wasFull && IsFull) onFull?.Invoke();
        return added;
    }

    /// <summary>Spends magic if there's enough. Returns false (and spends nothing) if not.</summary>
    public bool TrySpend(float amount)
    {
        if (Unlimited) return true;                 // ultimate active: magic is free
        if (amount > currentMagic) return false;
        currentMagic -= amount;
        Changed();
        return true;
    }

    /// <summary>
    /// Takes up to 'amount' (for things that cost magic over time). Returns false once the meter is empty.
    /// While Unlimited (ultimate active) nothing is taken.
    /// </summary>
    public bool Drain(float amount)
    {
        if (Unlimited) return true;
        if (amount <= 0f) return currentMagic > 0f;
        if (currentMagic <= 0f) return false;
        currentMagic = Mathf.Max(0f, currentMagic - amount);
        Changed();
        return currentMagic > 0f;
    }

    void Changed()
    {
        onMagicChanged?.Invoke(currentMagic);
        MagicChanged?.Invoke(currentMagic);
    }

    private void Update()
    {
        shown = Mathf.MoveTowards(shown, currentMagic, maxMagic * 1.5f * Time.deltaTime);
    }

    private void OnGUI()
    {
        if (!showBar) return;
        if (!white) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }

        var back = new Rect(barPosition.x, Screen.height - barPosition.y - barSize.y, barSize.x, barSize.y);
        DrawRect(back, backColor);

        const float pad = 3f;
        float fill = maxMagic > 0f ? Mathf.Clamp01(shown / maxMagic) : 0f;
        var bar = new Rect(back.x + pad, back.y + pad, (back.width - pad * 2f) * fill, back.height - pad * 2f);
        DrawRect(bar, IsFull ? fullColor : fillColor);

        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        style.normal.textColor = Color.white;
        GUI.Label(back, $"MAGIC  {Mathf.RoundToInt(currentMagic)} / {Mathf.RoundToInt(maxMagic)}", style);
    }

    void DrawRect(Rect r, Color c)
    {
        Color old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, white);
        GUI.color = old;
    }

    /// <summary>Gets the PlayerMagic on this object, adding one if it isn't there yet.</summary>
    public static PlayerMagic On(GameObject player)
    {
        var m = player.GetComponent<PlayerMagic>();
        return m ? m : player.AddComponent<PlayerMagic>();
    }
}
