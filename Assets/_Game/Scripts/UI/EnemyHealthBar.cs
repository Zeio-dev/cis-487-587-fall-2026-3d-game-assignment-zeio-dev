using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Adjustable health bars for an enemy/boss. Put it next to a Health component.
///  - Boss bar: big bar at the top of the screen with the name.
///  - Over-head bar: small bar floating above the enemy.
///  - Bar Count splits the HP into stacked bars (e.g. 3 = "x3": the bar empties three times, changing colour).
///  - A white trail shows the damage you just did, then drains to catch up.
/// Everything (sizes, colours, height, which bars show) is set in the Inspector.
/// The bars are built when the game starts.
/// </summary>
[AddComponentMenu("UI/Enemy Health Bar")]
public class EnemyHealthBar : MonoBehaviour
{
    [Tooltip("Left empty = the Health on this object.")]
    public Health health;
    public string displayName = "Enemy";

    [Header("Bars")]
    [Tooltip("How many stacked bars the HP is split into.")]
    [Range(1, 10)] public int barCount = 1;
    [Tooltip("Bar colours, top (first) bar first. Repeats if there are more bars than colours.")]
    public Color[] barColors =
    {
        new Color(0.92f, 0.22f, 0.15f),
        new Color(1f, 0.55f, 0.12f),
        new Color(1f, 0.82f, 0.25f),
    };
    public Color backColor = new Color(0.06f, 0.06f, 0.08f, 0.9f);
    public Color trailColor = new Color(1f, 1f, 1f, 0.85f);
    [Tooltip("Seconds the white damage trail waits before draining.")]
    [Min(0f)] public float trailDelay = 0.5f;
    [Tooltip("How fast the trail drains (bars per second).")]
    [Min(0.05f)] public float trailSpeed = 0.8f;

    [Header("Boss bar (top of screen)")]
    public bool showBossBar = true;
    [Min(50f)] public float bossBarWidth = 900f;
    [Min(4f)] public float bossBarHeight = 26f;
    [Tooltip("Distance from the top of the screen (UI pixels at 1920x1080).")]
    public float bossBarTopMargin = 70f;
    [Min(8)] public int nameFontSize = 30;

    [Header("Over-head bar")]
    public bool showOverheadBar = true;
    [Tooltip("Metres above the enemy's feet.")]
    public float overheadHeight = 5f;
    public Vector2 overheadSize = new Vector2(160f, 14f);
    [Tooltip("Only show the over-head bar once it has taken damage.")]
    public bool overheadOnlyWhenHurt = false;

    [Header("When to show")]
    [Tooltip("Show even before the enemy notices the player (otherwise the enemy script switches it on).")]
    public bool alwaysShow = false;

    class Bar
    {
        public RectTransform root, fill, trail, next;
        public Image fillImg, nextImg;
        public CanvasGroup group;
        public Text count;
    }

    Bar boss, overhead;
    RectTransform canvasRect;
    Text nameText;
    bool engaged;
    float disengageAt = -1f;
    float trail, lastHit;
    bool hurt;

    /// <summary>Turns the bars on/off (off after an optional delay).</summary>
    public void SetEngaged(bool on, float delay = 0f)
    {
        if (on) { engaged = true; disengageAt = -1f; }
        else if (delay <= 0f) engaged = false;
        else disengageAt = Time.time + delay;
    }

    private void Start()
    {
        if (!health) health = GetComponent<Health>();
        if (!health) { Debug.LogWarning("[Enemy Health Bar] No Health found.", this); enabled = false; return; }
        trail = health.Current;
        health.Damaged += _ => { hurt = true; lastHit = Time.time; if (!engaged && !alwaysShow) SetEngaged(true); };
        Build();
    }

    void Build()
    {
        var cgo = new GameObject($"{displayName} Health Bars", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        cgo.transform.SetParent(transform, false);
        cgo.layer = 5;
        var canvas = cgo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;                                  // under the player HUD
        var scaler = cgo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRect = (RectTransform)cgo.transform;

        if (showBossBar)
        {
            boss = MakeBar("Boss Bar", canvasRect, new Vector2(bossBarWidth, bossBarHeight), 3f);
            boss.root.anchorMin = boss.root.anchorMax = new Vector2(0.5f, 1f);
            boss.root.pivot = new Vector2(0.5f, 1f);
            boss.root.anchoredPosition = new Vector2(0f, -bossBarTopMargin);

            nameText = MakeText("Name", boss.root, nameFontSize, TextAnchor.LowerLeft);
            var nrt = nameText.rectTransform;
            nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(0f, 1f);
            nrt.anchoredPosition = new Vector2(2f, nameFontSize + 4f);
            nrt.sizeDelta = new Vector2(bossBarWidth, nameFontSize + 6f);

            boss.count = MakeText("Count", boss.root, Mathf.RoundToInt(nameFontSize * 0.8f), TextAnchor.LowerRight);
            var crt = boss.count.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(-2f, nameFontSize + 4f);
            crt.sizeDelta = new Vector2(200f, nameFontSize + 6f);
        }

        if (showOverheadBar)
        {
            overhead = MakeBar("Overhead Bar", canvasRect, overheadSize, 2f);
            overhead.root.anchorMin = overhead.root.anchorMax = new Vector2(0.5f, 0.5f);
        }
    }

    private void LateUpdate()
    {
        if (!health) return;
        if (disengageAt > 0f && Time.time >= disengageAt) { engaged = false; disengageAt = -1f; }
        if (nameText) nameText.text = displayName;

        float max = Mathf.Max(1f, health.Max), cur = Mathf.Clamp(health.Current, 0f, max);
        int bars = Mathf.Max(1, barCount);
        float per = max / bars;

        // damage trail: waits, then drains; heals snap
        if (cur >= trail) trail = cur;
        else if (Time.time - lastHit > trailDelay) trail = Mathf.MoveTowards(trail, cur, per * trailSpeed * Time.deltaTime);

        int layer = cur <= 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(cur / per) - 1, 0, bars - 1);   // 0 = bottom bar
        float fillFrac = cur <= 0f ? 0f : Mathf.Clamp01((cur - layer * per) / per);
        float trailFrac = Mathf.Clamp01((trail - layer * per) / per);
        Color fillCol = ColorFor(layer, bars);
        Color nextCol = layer > 0 ? ColorFor(layer - 1, bars) : Color.clear;

        bool show = alwaysShow || engaged;
        Draw(boss, show, fillFrac, trailFrac, fillCol, nextCol, layer + 1, bars);
        bool overheadShow = show && (!overheadOnlyWhenHurt || hurt) && !health.IsDead;
        Draw(overhead, overheadShow, fillFrac, trailFrac, fillCol, nextCol, 0, bars);
        if (overhead != null) PlaceOverhead();
    }

    Color ColorFor(int layer, int bars)
    {
        if (barColors == null || barColors.Length == 0) return Color.red;
        int fromTop = bars - 1 - layer;
        return barColors[fromTop % barColors.Length];
    }

    void Draw(Bar b, bool show, float fill, float trailF, Color fillCol, Color nextCol, int left, int bars)
    {
        if (b == null) return;
        b.group.alpha = Mathf.MoveTowards(b.group.alpha, show ? 1f : 0f, Time.deltaTime * 4f);
        b.fill.anchorMax = new Vector2(fill, 1f);
        b.trail.anchorMax = new Vector2(Mathf.Max(fill, trailF), 1f);
        b.fillImg.color = fillCol;
        b.nextImg.color = nextCol;
        if (b.count) b.count.text = bars > 1 && left > 0 ? $"x{left}" : "";
    }

    void PlaceOverhead()
    {
        var cam = Camera.main;
        if (!cam) return;
        Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * overheadHeight);
        if (sp.z < 0f) { overhead.group.alpha = 0f; return; }
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, sp, null, out Vector2 local);
        overhead.root.anchoredPosition = local;
    }

    // ---------------------------------------------------------------- building
    Bar MakeBar(string name, RectTransform parent, Vector2 size, float border)
    {
        var b = new Bar();
        b.root = Rect(name, parent);
        b.root.sizeDelta = size;
        b.group = b.root.gameObject.AddComponent<CanvasGroup>();
        b.group.alpha = 0f;
        b.group.blocksRaycasts = false;
        b.group.interactable = false;

        var frame = Rect("Frame", b.root);
        Stretch(frame, -border);
        frame.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.85f);
        var back = Rect("Back", b.root);
        Stretch(back, 0f);
        back.gameObject.AddComponent<Image>().color = backColor;

        b.next = Rect("Next Bar", b.root);
        Stretch(b.next, 0f);
        b.nextImg = b.next.gameObject.AddComponent<Image>();

        b.trail = Rect("Trail", b.root);
        Stretch(b.trail, 0f);
        b.trail.gameObject.AddComponent<Image>().color = trailColor;

        b.fill = Rect("Fill", b.root);
        Stretch(b.fill, 0f);
        b.fillImg = b.fill.gameObject.AddComponent<Image>();

        var shine = Rect("Shine", b.root);                     // light strip along the top
        shine.anchorMin = new Vector2(0f, 0.55f); shine.anchorMax = new Vector2(1f, 0.8f);
        shine.offsetMin = shine.offsetMax = Vector2.zero;
        shine.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.15f);

        foreach (var img in b.root.GetComponentsInChildren<Image>()) img.raycastTarget = false;
        return b;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    // fills the parent; the fill/trail then shrink by moving anchorMax.x
    static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0f, 0.5f);
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
    }

    static Text MakeText(string name, Transform parent, int size, TextAnchor align)
    {
        var rt = Rect(name, parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = HudUtil.Font;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var o = rt.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.9f);
        o.effectDistance = new Vector2(2f, -2f);
        return t;
    }
}
