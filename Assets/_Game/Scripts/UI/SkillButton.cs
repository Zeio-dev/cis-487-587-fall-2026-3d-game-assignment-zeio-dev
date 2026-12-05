using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// One round skill button. Press its key (1, 2, 3 by default; same as the Skill keys in Player Input Reader,
/// gamepad included) or click it to use the skill:
///   - it costs Magic Cost from Player Magic (greyed out while you can't afford it)
///   - then a dark wedge sweeps round while it's on Cooldown, with the seconds left in the middle.
/// Put what the skill actually does in On Use (or listen to the Used event from code).
/// While On Use is empty a placeholder sparkle plays around the player so you can see it fire.
/// </summary>
[AddComponentMenu("UI/Skill Button")]
public class SkillButton : MonoBehaviour
{
    [Header("Skill")]
    public string skillName = "Skill";
    [Tooltip("Which Skill input from Player Input Reader triggers it: 0 = key 1, 1 = key 2, 2 = key 3, 3 = key 4.")]
    [Range(0, 3)] public int skillSlot = 0;
    [Tooltip("Used only if the player has no Player Input Reader.")]
    public KeyCode fallbackKey = KeyCode.Alpha1;
    [Min(0f)] public float magicCost = 10f;
    [Tooltip("Seconds before it can be used again.")]
    [Min(0f)] public float cooldown = 3f;

    [Header("What it does")]
    public UnityEvent onUse;
    [Tooltip("While On Use is empty, play a sparkle around the player so you can see the skill fire.")]
    public bool placeholderEffect = true;
    public Color effectColor = new Color(1f, 0.6f, 0.25f);

    [Header("Look")]
    public Color readyTint = Color.white;
    public Color cantAffordTint = new Color(0.4f, 0.4f, 0.45f, 1f);

    [Header("Parts (set up by Game HUD)")]
    public Image icon;
    public Image cooldownOverlay;
    public Text cooldownText;
    public Text keyLabel;
    public Text costLabel;

    /// <summary>Fires after the skill is used successfully.</summary>
    public event Action<SkillButton> Used;

    public bool IsReady => Time.time >= readyAt;
    public float CooldownLeft => Mathf.Max(0f, readyAt - Time.time);

    float readyAt;
    PlayerMagic magic;
    PlayerInputReader reader;
    Transform player;
    float press, deny;
    Vector2 basePos;

    private void Start()
    {
        var p = HudUtil.FindPlayer();
        if (p)
        {
            player = p.transform;
            magic = PlayerMagic.On(p);
            reader = p.GetComponent<PlayerInputReader>();
        }
        if (reader) reader.SkillPressed += OnSkillInput;
        if (TryGetComponent(out Button b)) b.onClick.AddListener(() => TryUse());
        basePos = ((RectTransform)transform).anchoredPosition;
        UpdateLabels();
    }

    private void OnDestroy()
    {
        if (reader) reader.SkillPressed -= OnSkillInput;
    }

    void OnSkillInput(int slot)
    {
        if (slot == skillSlot) TryUse();
    }

    private void OnValidate() => UpdateLabels();

    /// <summary>Uses the skill if it's off cooldown and affordable. Returns true if it fired.</summary>
    public bool TryUse()
    {
        if (!isActiveAndEnabled) return false;
        if (!IsReady || (player && PlayerStun.IsStunnedNow(player.gameObject)) || (magic && magicCost > 0f && !magic.TrySpend(magicCost)))
        {
            deny = 1f;            // shake: not ready / not enough magic
            return false;
        }

        readyAt = Time.time + cooldown;
        press = 1f;
        onUse?.Invoke();
        Used?.Invoke(this);

        if (placeholderEffect && onUse.GetPersistentEventCount() == 0 && player)
            PlaceholderSparkle.Spawn(player.position + Vector3.up * 0.5f, new Vector3(2.5f, 1f, 2.5f), effectColor, Color.white, 70);
        return true;
    }

    private void Update()
    {
        if (!reader && Input.GetKeyDown(fallbackKey)) TryUse();

        float left = CooldownLeft;
        if (cooldownOverlay) cooldownOverlay.fillAmount = cooldown > 0f ? left / cooldown : 0f;
        if (cooldownText) cooldownText.text = left > 0f ? Mathf.CeilToInt(left).ToString() : "";

        bool affordable = !magic || magic.Current >= magicCost;
        if (icon) icon.color = affordable ? readyTint : cantAffordTint;
        if (costLabel) costLabel.color = affordable ? Color.white : new Color(1f, 0.45f, 0.45f);

        // press = quick squash, deny = little shake
        press = Mathf.MoveTowards(press, 0f, Time.unscaledDeltaTime * 4f);
        deny = Mathf.MoveTowards(deny, 0f, Time.unscaledDeltaTime * 3f);
        transform.localScale = Vector3.one * (1f - 0.15f * Mathf.Sin(press * Mathf.PI));
        ((RectTransform)transform).anchoredPosition =
            basePos + new Vector2(Mathf.Sin(Time.unscaledTime * 60f) * 6f * deny * deny, 0f);
    }

    void UpdateLabels()
    {
        if (keyLabel)
        {
            string k = reader || !Application.isPlaying ? (skillSlot + 1).ToString() : fallbackKey.ToString();
            if (k.StartsWith("Alpha")) k = k.Substring(5);
            keyLabel.text = k;
        }
        if (costLabel) costLabel.text = magicCost > 0f ? Mathf.RoundToInt(magicCost).ToString() : "";
    }

    /// <summary>Starts (or resets) the cooldown without using the skill.</summary>
    public void StartCooldown() => readyAt = Time.time + cooldown;
}
