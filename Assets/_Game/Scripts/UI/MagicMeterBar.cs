using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Segmented magic meter showing the player's Player Magic gauge. Segments fill one after another
/// and slide smoothly; the whole bar glows when full. Replaces Player Magic's placeholder bar.
/// Built by Game HUD, or add it to any UI object (Add Component > UI > Magic Meter Bar).
/// </summary>
[AddComponentMenu("UI/Magic Meter Bar")]
[RequireComponent(typeof(RectTransform))]
public class MagicMeterBar : MonoBehaviour
{
    [Tooltip("Left empty = the Player's Player Magic (added if missing).")]
    public PlayerMagic magic;

    [Header("Segments")]
    [Range(1, 40)] public int segments = 10;
    [Tooltip("Gap between segments, in UI pixels.")]
    [Min(0f)] public float gap = 4f;

    [Header("Art (drag your own sprites in)")]
    public Sprite segmentBack;
    public Sprite segmentFill;
    public Color fillColor = new Color(0.30f, 0.75f, 1f);
    public Color fullColor = new Color(0.75f, 0.95f, 1f);
    [Tooltip("How fast the bar slides to the new value (fractions of the full bar per second).")]
    [Min(0.1f)] public float fillSpeed = 1.5f;

    readonly List<Image> fills = new List<Image>();
    float shown;

    private void Start()
    {
        if (!magic)
        {
            var p = HudUtil.FindPlayer();
            if (p) magic = PlayerMagic.On(p);
            else Debug.LogWarning("[Magic Meter Bar] Couldn't find the player (tag it 'Player').", this);
        }
        if (magic)
        {
            magic.showBar = false;          // this replaces the placeholder bar
            shown = magic.Current;
        }
        Rebuild();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying) return;
        UnityEditor.EditorApplication.delayCall += () => { if (this) Rebuild(); };
    }
#endif

    /// <summary>Re-creates the segment images (call after changing Segments).</summary>
    public void Rebuild()
    {
        var existing = new List<Transform>();
        foreach (Transform child in transform) existing.Add(child);

        fills.Clear();
        for (int i = 0; i < Mathf.Max(segments, existing.Count); i++)
        {
            if (i >= segments) { existing[i].gameObject.SetActive(false); continue; }

            Transform seg = i < existing.Count ? existing[i] : NewChild($"Segment {i + 1}", transform);
            seg.gameObject.SetActive(true);
            var back = seg.GetComponent<Image>();
            back.sprite = segmentBack;
            back.raycastTarget = false;
            Stretch(seg as RectTransform, i);

            Transform fillT = seg.childCount > 0 ? seg.GetChild(0) : NewChild("Fill", seg);
            var fill = fillT.GetComponent<Image>();
            fill.sprite = segmentFill;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.raycastTarget = false;
            fill.color = fillColor;
            var frt = (RectTransform)fillT;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = frt.offsetMax = Vector2.zero;
            fills.Add(fill);
        }
        Draw(Application.isPlaying && magic ? shown : 0f);
    }

    private void Update()
    {
        if (!magic) return;
        if (fills.Count != segments) Rebuild();
        shown = Mathf.MoveTowards(shown, magic.Current, magic.Max * fillSpeed * Time.unscaledDeltaTime);
        Draw(shown);
    }

    void Draw(float value)
    {
        float max = magic ? magic.Max : 100f;
        float perSegment = Mathf.Clamp01(value / max) * fills.Count;   // e.g. 3.4 = three full + 40% of the 4th
        bool full = magic && magic.IsFull && Mathf.Approximately(value, magic.Current);
        Color c = full ? Color.Lerp(fillColor, fullColor, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f)) : fillColor;
        for (int i = 0; i < fills.Count; i++)
        {
            fills[i].fillAmount = Mathf.Clamp01(perSegment - i);
            fills[i].color = c;
        }
    }

    void Stretch(RectTransform rt, int i)
    {
        rt.anchorMin = new Vector2((float)i / segments, 0f);
        rt.anchorMax = new Vector2((float)(i + 1) / segments, 1f);
        rt.offsetMin = new Vector2(i == 0 ? 0f : gap * 0.5f, 0f);
        rt.offsetMax = new Vector2(i == segments - 1 ? 0f : -gap * 0.5f, 0f);
    }

    static Transform NewChild(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Add Segment");
#endif
        return go.transform;
    }

    // ---------------------------------------------------------------- testing
    [ContextMenu("Test: Add 15 Magic")]
    void TestAdd()
    {
        if (!Application.isPlaying || !magic) { Debug.Log("Press Play first."); return; }
        magic.Add(15f);
    }
}
