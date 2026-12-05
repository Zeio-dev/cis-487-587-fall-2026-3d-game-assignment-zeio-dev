using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// One round skill button. Press its key (1 / 2 / 3 for the ability slots, set in Player Abilities; gamepad Y / B / LB)
/// or click it to use the skill.
///
/// ULTIMATE ABILITY slots (Ultimate Ability ticked, the default): slot 1 = Thunder, 2 = Fire Bolt, 3 = Ice Chamber
/// (see Player Abilities on the player). They cost ultimate gauge (15 / 25 / 35); a dark wedge shrinks as the gauge
/// fills toward the cost. While the ultimate runs they're free, marked ULT, and fire their 3x version.
///
/// Plain skill slots (Ultimate Ability unticked): cost Magic Cost from Player Magic and have a Cooldown; put what
/// the skill does in On Use.
///
/// YOUR OWN ICON: drag any PNG into Assets/_Game/UI/Art/Skill Icons (it imports as a sprite automatically),
/// then drag it onto Custom Icon. Round Icon clips it to the circle.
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

    [Header("Ultimate ability")]
    [Tooltip("This button uses ultimate ability number Skill Slot + 1 (Thunder / Fire Bolt / Ice Chamber) from Player Abilities, " +
             "paid with ultimate gauge. Untick for a plain magic skill.")]
    public bool ultimateAbility = true;

    [Header("Icon")]
    [Tooltip("Your own picture for this slot (any PNG; put it in Assets/_Game/UI/Art/Skill Icons so it imports as a sprite).")]
    public Sprite customIcon;
    [Tooltip("Clip the custom icon to the round button.")]
    public bool roundIcon = true;

    [Header("Plain skill (Ultimate Ability off)")]
    [Min(0f)] public float magicCost = 10f;
    [Tooltip("Seconds before it can be used again.")]
    [Min(0f)] public float cooldown = 3f;

    [Header("What it does")]
    public UnityEvent onUse;
    [Tooltip("While On Use is empty, play a sparkle around the player so you can see a plain skill fire.")]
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

    /// <summary>How many ultimate-ability buttons are on screen (Player Abilities handles keys itself when 0).</summary>
    public static int AbilityButtons { get; private set; }

    public bool IsReady => Time.time >= readyAt;
    public float CooldownLeft => Mathf.Max(0f, readyAt - Time.time);
    bool IsAbility => ultimateAbility && skillSlot < 3;

    float readyAt;
    PlayerMagic magic;
    PlayerAbilities abilities;
    PlayerInputReader reader;
    Transform player;
    float press, deny;
    Vector2 basePos;
    bool counted;
    static readonly Color UltColor = new Color(0.45f, 0.8f, 1f);

    private void OnEnable() { if (IsAbility && !counted) { counted = true; AbilityButtons++; } }
    private void OnDisable() { if (counted) { counted = false; AbilityButtons--; } }

    private void Start()
    {
        var p = HudUtil.FindPlayer();
        if (p)
        {
            player = p.transform;
            magic = PlayerMagic.On(p);
            reader = p.GetComponent<PlayerInputReader>();
            if (IsAbility)
            {
                abilities = PlayerAbilities.On(p);
                abilities.Used += OnAbilityUsed;
                abilities.Denied += OnAbilityDenied;
                var a = abilities.abilities[skillSlot];
                skillName = a.name;
                gameObject.name = a.name;
                readyTint = a.color;
                effectColor = a.color;
            }
        }
        if (reader) reader.SkillPressed += OnSkillInput;
        if (TryGetComponent(out Button b)) b.onClick.AddListener(() => TryUse());
        basePos = ((RectTransform)transform).anchoredPosition;
        ApplyIcon(runtime: true);
        UpdateLabels();
    }

    private void OnDestroy()
    {
        if (reader) reader.SkillPressed -= OnSkillInput;
        if (abilities) { abilities.Used -= OnAbilityUsed; abilities.Denied -= OnAbilityDenied; }
    }

    // the ability fired (from this button, its key or the gamepad): squash the button
    void OnAbilityUsed(int slot, bool ult)
    {
        if (slot != skillSlot) return;
        press = 1f;
        onUse?.Invoke();
        Used?.Invoke(this);
    }

    void OnAbilityDenied(int slot) { if (slot == skillSlot) deny = 1f; }

    void OnSkillInput(int slot)
    {
        if (slot == skillSlot) TryUse();
    }

    private void OnValidate()
    {
        UpdateLabels();
#if UNITY_EDITOR
        if (!Application.isPlaying)
            UnityEditor.EditorApplication.delayCall += () => { if (this) ApplyIcon(runtime: false); };
#endif
    }

    /// <summary>Uses the skill if it can. Returns true if it fired.</summary>
    public bool TryUse()
    {
        if (!isActiveAndEnabled) return false;

        if (IsAbility)
        {
            if (!abilities) { deny = 1f; return false; }
            return abilities.TryUse(skillSlot);      // press / deny animate from its events
        }

        bool ultimate = player && PlayerUltimate.ActiveOn(player.gameObject);   // ultimate: no cooldowns
        if ((!IsReady && !ultimate) || (player && PlayerStun.IsStunnedNow(player.gameObject)) || (magic && magicCost > 0f && !magic.TrySpend(magicCost)))
        {
            deny = 1f;            // shake: not ready / not enough magic
            return false;
        }

        readyAt = ultimate ? Time.time : Time.time + cooldown;
        press = 1f;
        onUse?.Invoke();
        Used?.Invoke(this);

        if (placeholderEffect && onUse.GetPersistentEventCount() == 0 && player)
            PlaceholderSparkle.Spawn(player.position + Vector3.up * 0.5f, new Vector3(2.5f, 1f, 2.5f), effectColor, Color.white, 70);
        return true;
    }

    private void Update()
    {
        if (PauseMenu.IsPaused) return;
        if (!reader && !IsAbility && Input.GetKeyDown(fallbackKey)) TryUse();   // ability keys are read by Player Abilities

        bool usable;
        if (IsAbility && abilities)
        {
            bool ult = abilities.UltimateOn;
            float left = abilities.CooldownLeft(skillSlot);
            float wedge = left > 0f ? abilities.CooldownFraction(skillSlot) : 1f - abilities.ChargeFraction(skillSlot);
            if (cooldownOverlay) cooldownOverlay.fillAmount = wedge;
            if (cooldownText) cooldownText.text = left > 0f ? Mathf.CeilToInt(left).ToString() : "";
            usable = abilities.CanUse(skillSlot);
            if (costLabel)
            {
                costLabel.text = ult ? "ULT" : Mathf.RoundToInt(abilities.Cost(skillSlot)).ToString();
                costLabel.color = ult ? UltColor : usable ? Color.white : new Color(1f, 0.45f, 0.45f);
            }
        }
        else
        {
            float left = CooldownLeft;
            if (cooldownOverlay) cooldownOverlay.fillAmount = cooldown > 0f ? left / cooldown : 0f;
            if (cooldownText) cooldownText.text = left > 0f ? Mathf.CeilToInt(left).ToString() : "";
            usable = !magic || magic.Has(magicCost);
            if (costLabel) costLabel.color = usable ? Color.white : new Color(1f, 0.45f, 0.45f);
        }
        Color ready = customIcon ? Color.white : readyTint;   // your own picture keeps its colours
        if (icon) icon.color = usable ? ready : cantAffordTint;

        // press = quick squash, deny = little shake
        press = Mathf.MoveTowards(press, 0f, Time.unscaledDeltaTime * 4f);
        deny = Mathf.MoveTowards(deny, 0f, Time.unscaledDeltaTime * 3f);
        transform.localScale = Vector3.one * (1f - 0.15f * Mathf.Sin(press * Mathf.PI));
        ((RectTransform)transform).anchoredPosition =
            basePos + new Vector2(Mathf.Sin(Time.unscaledTime * 60f) * 6f * deny * deny, 0f);
    }

    // custom PNG > built-in ability icon > whatever the HUD put there
    void ApplyIcon(bool runtime)
    {
        if (!icon) return;
        if (customIcon)
        {
            if (icon.sprite != customIcon) icon.sprite = customIcon;
            icon.preserveAspect = true;
            if (runtime && roundIcon) MaskIcon();
        }
        else if (IsAbility && runtime)
            icon.sprite = AbilityIcons.For(skillSlot);
    }

    // puts the icon inside a circular mask the same size as it
    void MaskIcon()
    {
        var rt = icon.rectTransform;
        if (rt.parent && rt.parent.GetComponent<Mask>()) return;
        var maskGo = new GameObject("Icon Mask", typeof(RectTransform));
        var m = (RectTransform)maskGo.transform;
        m.SetParent(rt.parent, false);
        m.SetSiblingIndex(rt.GetSiblingIndex());
        m.anchorMin = rt.anchorMin; m.anchorMax = rt.anchorMax; m.pivot = rt.pivot;
        m.anchoredPosition = rt.anchoredPosition; m.sizeDelta = rt.sizeDelta;
        var img = maskGo.AddComponent<Image>();
        img.sprite = HudArt.Circle;
        img.raycastTarget = false;
        maskGo.AddComponent<Mask>().showMaskGraphic = false;
        rt.SetParent(m, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    void UpdateLabels()
    {
        if (keyLabel)
        {
            string k;
            if (IsAbility) k = abilities ? abilities.KeyName(skillSlot) : new[] { "1", "2", "3" }[skillSlot];
            else k = PlayerAbilities.KeyLabel(reader || !Application.isPlaying ? KeyCode.Alpha1 + skillSlot : fallbackKey);
            keyLabel.text = k;
        }
        if (costLabel && !(IsAbility && Application.isPlaying))
        {
            float cost = IsAbility ? new[] { 15f, 25f, 35f }[skillSlot] : magicCost;
            costLabel.text = cost > 0f ? Mathf.RoundToInt(cost).ToString() : "";
        }
    }

    /// <summary>Starts (or resets) the cooldown without using the skill (plain skills).</summary>
    public void StartCooldown() => readyAt = Time.time + cooldown;
}
