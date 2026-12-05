using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A row of hearts showing the player's Health. Each heart is worth "Health Per Heart" HP and
/// empties in halves (full -> half -> empty). Hearts shake when lost and pop when healed,
/// and the last heart beats when health is low.
/// Built by Game HUD, or add it yourself to any UI object (Add Component > UI > Heart Health Bar).
/// </summary>
[AddComponentMenu("UI/Heart Health Bar")]
[RequireComponent(typeof(RectTransform))]
public class HeartHealthBar : MonoBehaviour
{
    [Tooltip("Left empty = the Player's Health (added to the player if it has none).")]
    public Health health;

    [Tooltip("HP each heart is worth. Max HP 100 with 10 per heart = 10 hearts.")]
    [Min(1f)] public float healthPerHeart = 10f;

    [Header("Art (drag your own sprites in)")]
    public Sprite fullHeart;
    public Sprite halfHeart;
    public Sprite emptyHeart;
    [Min(4f)] public float heartSize = 40f;
    public float spacing = 4f;

    [Header("Feedback")]
    public bool shakeWhenHurt = true;
    [Tooltip("The last heart beats when this many hearts (or fewer) are left. 0 = off.")]
    [Min(0f)] public float lowHealthHearts = 2f;

    readonly List<Image> hearts = new List<Image>();
    float[] kick = new float[0];        // per-heart animation strength (1 = just changed)
    int lastHalves = -1;
    bool hurt;

    private void Start()
    {
        if (!health)
        {
            var p = HudUtil.FindPlayer();
            if (p) health = p.GetComponent<Health>() ? p.GetComponent<Health>() : p.AddComponent<Health>();
            else Debug.LogWarning("[Heart Health Bar] Couldn't find the player (tag it 'Player').", this);
        }
        Refresh();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying) return;
        UnityEditor.EditorApplication.delayCall += () => { if (this) Refresh(); };
    }
#endif

    /// <summary>Rebuilds the heart images to match Max HP (in the Editor: shows all hearts full).</summary>
    public void Refresh()
    {
        float max = health ? health.Max : 100f;
        SyncHearts(Mathf.Max(1, Mathf.CeilToInt(max / healthPerHeart - 0.001f)));
        lastHalves = -1;
        ShowHalves(Application.isPlaying && health ? CurrentHalves() : hearts.Count * 2);
    }

    private void Update()
    {
        if (!health) return;

        int count = Mathf.Max(1, Mathf.CeilToInt(health.Max / healthPerHeart - 0.001f));
        if (count != hearts.Count)
        {
            int before = hearts.Count;
            SyncHearts(count);
            for (int i = before; i < count; i++) kick[i] = 1.5f;      // a brand-new heart pops in big
        }

        int halves = CurrentHalves();
        if (halves != lastHalves) ShowHalves(halves);

        // animate: hurt hearts shake + shrink back, healed hearts pop
        float t = Time.unscaledTime;
        int lastAlive = Mathf.CeilToInt(halves / 2f) - 1;
        bool low = lowHealthHearts > 0f && health.Current > 0f && health.Current <= lowHealthHearts * healthPerHeart;
        for (int i = 0; i < hearts.Count; i++)
        {
            kick[i] = Mathf.MoveTowards(kick[i], 0f, Time.unscaledDeltaTime * 3f);
            float k = kick[i] * kick[i];
            float scale = 1f + 0.35f * k;
            float shakeX = hurt && shakeWhenHurt ? Mathf.Sin(t * 70f + i) * 4f * k : 0f;
            if (low && i == lastAlive) scale += 0.12f * Mathf.Max(0f, Mathf.Sin(t * 9f));

            var rt = hearts[i].rectTransform;
            rt.localScale = Vector3.one * scale;
            rt.anchoredPosition = new Vector2(HeartX(i) + shakeX, 0f);
        }
    }

    // number of half-hearts the player has (any HP at all shows at least half a heart)
    int CurrentHalves() => Mathf.CeilToInt(health.Current / (healthPerHeart * 0.5f) - 0.001f);

    void ShowHalves(int halves)
    {
        for (int i = 0; i < hearts.Count; i++)
        {
            int h = Mathf.Clamp(halves - i * 2, 0, 2);
            Sprite s = h == 2 ? fullHeart : h == 1 ? halfHeart : emptyHeart;
            if (lastHalves >= 0 && hearts[i].sprite != s) kick[i] = 1f;   // this heart changed
            hearts[i].sprite = s;
        }
        if (lastHalves >= 0) hurt = halves < lastHalves;
        lastHalves = halves;
    }

    // hearts shrink to fit if there are more than the row has room for (e.g. after picking up heart containers)
    float FitSize
    {
        get
        {
            float width = ((RectTransform)transform).rect.width;
            int n = Mathf.Max(1, hearts.Count);
            if (width <= 0f) return heartSize;
            return Mathf.Min(heartSize, (width + spacing) / n - spacing);
        }
    }

    float HeartX(int i) { float s = FitSize; return i * (s + spacing) + s * 0.5f; }

    void SyncHearts(int count)
    {
        hearts.Clear();
        foreach (Transform child in transform)
            if (child.TryGetComponent(out Image img)) hearts.Add(img);

        while (hearts.Count < count)
        {
            var go = new GameObject($"Heart {hearts.Count + 1}", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Add Heart");
#endif
            hearts.Add(go.GetComponent<Image>());
        }

        // extra hearts (Max HP went down) are switched off, not deleted
        for (int i = count; i < hearts.Count; i++) hearts[i].gameObject.SetActive(false);
        if (hearts.Count > count) hearts.RemoveRange(count, hearts.Count - count);

        for (int i = 0; i < hearts.Count; i++)
        {
            var img = hearts[i];
            img.gameObject.SetActive(true);
            img.raycastTarget = false;
            img.preserveAspect = true;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.one * FitSize;
            rt.anchoredPosition = new Vector2(HeartX(i), 0f);
        }
        System.Array.Resize(ref kick, hearts.Count);
    }

    // ---------------------------------------------------------------- testing (right-click the component title)
    [ContextMenu("Test: Take Half A Heart Of Damage")]
    void TestDamage()
    {
        if (!Application.isPlaying || !health) { Debug.Log("Press Play first."); return; }
        health.TakeHit(new HitInfo { damage = healthPerHeart * 0.5f, source = gameObject });
    }

    [ContextMenu("Test: Heal One Heart")]
    void TestHeal()
    {
        if (!Application.isPlaying || !health) { Debug.Log("Press Play first."); return; }
        health.Heal(healthPerHeart);
    }
}
