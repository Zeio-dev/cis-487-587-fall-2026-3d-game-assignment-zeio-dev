using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The ultimate gauge on the HUD (third meter). Fills from crystals and defeated enemies; when full it pulses
/// and shows "TAB"; while the ultimate is active it crackles and drains.
/// Game HUD adds it automatically (above the hearts / magic panel), or Add Component > UI > Ultimate Meter Bar
/// on any UI object.
/// </summary>
[AddComponentMenu("UI/Ultimate Meter Bar")]
[RequireComponent(typeof(RectTransform))]
public class UltimateMeterBar : MonoBehaviour
{
    [Tooltip("Left empty = the player's Player Ultimate (added if missing).")]
    public PlayerUltimate ultimate;
    public Color fillColor = new Color(0.25f, 0.55f, 1f);
    public Color fullColor = new Color(0.65f, 0.9f, 1f);
    public Color activeColor = new Color(0.5f, 0.95f, 1f);
    [Min(0.1f)] public float fillSpeed = 1.5f;

    [Header("Parts (built automatically)")]
    public Image fill;
    public Text label;

    float shown;

    private void Start()
    {
        if (!ultimate)
        {
            var p = HudUtil.FindPlayer();
            if (p) ultimate = PlayerUltimate.On(p);
        }
        if (!fill) Build();
    }

    /// <summary>Creates the background, fill and label as children.</summary>
    public void Build()
    {
        var back = gameObject.GetComponent<Image>();
        if (!back) back = gameObject.AddComponent<Image>();
        back.sprite = HudArt.MeterBack;
        back.type = Image.Type.Sliced;
        back.color = new Color(0.75f, 0.8f, 1f);
        back.raycastTarget = false;

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image)) { layer = 5 };
        fillGo.transform.SetParent(transform, false);
        var frt = (RectTransform)fillGo.transform;
        frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
        frt.offsetMin = new Vector2(4f, 4f); frt.offsetMax = new Vector2(-4f, -4f);
        fill = fillGo.GetComponent<Image>();
        fill.sprite = HudArt.MeterFill;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.color = fillColor;
        fill.raycastTarget = false;
        fill.fillAmount = 0f;

        var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(Outline)) { layer = 5 };
        textGo.transform.SetParent(transform, false);
        var trt = (RectTransform)textGo.transform;
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = trt.offsetMax = Vector2.zero;
        label = textGo.GetComponent<Text>();
        label.font = HudUtil.Font;
        label.fontSize = 18;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        var o = textGo.GetComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0.1f, 0.9f);
        o.effectDistance = new Vector2(2f, -2f);
    }

    private void Update()
    {
        if (!ultimate || !fill) return;
        float target = ultimate.Fraction;
        shown = ultimate.IsActive ? target : Mathf.MoveTowards(shown, target, fillSpeed * Time.unscaledDeltaTime);
        fill.fillAmount = shown;

        float t = Time.unscaledTime;
        if (ultimate.IsActive)
        {
            fill.color = Color.Lerp(activeColor, Color.white, Mathf.PerlinNoise(t * 20f, 0f) * 0.6f);   // crackle
            label.text = "ULTIMATE!";
        }
        else if (ultimate.IsFull)
        {
            fill.color = Color.Lerp(fillColor, fullColor, 0.5f + 0.5f * Mathf.Sin(t * 6f));
            label.text = "ULTIMATE READY - TAB";
        }
        else
        {
            fill.color = fillColor;
            label.text = $"ULTIMATE  {Mathf.FloorToInt(ultimate.Current)} / {Mathf.RoundToInt(ultimate.Max)}";
        }
        float pop = ultimate.IsFull && !ultimate.IsActive ? 1f + 0.03f * Mathf.Sin(t * 6f) : 1f;
        transform.localScale = Vector3.one * pop;
    }
}
