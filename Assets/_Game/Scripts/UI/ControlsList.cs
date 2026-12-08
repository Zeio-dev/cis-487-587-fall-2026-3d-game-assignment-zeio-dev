using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Every control in the game, read live from the player's components (so if you change a key in the Inspector,
/// the pause menu and the pop-up tips show the new one). Used by Pause Menu and Control Hints.
/// </summary>
public static class ControlsList
{
    public struct Row
    {
        public string keys, action;
        public Row(string keys, string action) { this.keys = keys; this.action = action; }
    }

    public struct Section
    {
        public string title;
        public Row[] rows;
        public Section(string title, params Row[] rows) { this.title = title; this.rows = rows; }
    }

    // live key lookups (fall back to the defaults when a component isn't there)
    /// <summary>The movement keys, e.g. "W A S D".</summary>
    public static string Move => MoveKeys(" ");
    public static string MoveSlash => MoveKeys("/");
    static string MoveKeys(string sep)
    {
        var m = Get<PlayerMovement>();
        return m ? Key(m.upKey) + sep + Key(m.leftKey) + sep + Key(m.downKey) + sep + Key(m.rightKey) : "W" + sep + "A" + sep + "S" + sep + "D";
    }
    public static string Jump => Key(Get<PlayerMovement>()?.jumpKey ?? KeyCode.Space);
    public static string Sprint => Key(Get<PlayerMovement>()?.sprintKey ?? KeyCode.LeftControl);
    public static string Attack => Key(Get<KnightCombat>()?.attackKey ?? KeyCode.Mouse0);
    public static string Fireball => Key(Get<KnightCombat>()?.fireballKey ?? KeyCode.Mouse1);
    public static string Shield => Key(Get<PlayerDefense>()?.shieldKey ?? KeyCode.LeftShift);
    public static string Heal => Key(Get<PlayerHeal>()?.healKey ?? KeyCode.C);
    public static string Ultimate => Key(Get<PlayerUltimate>()?.activateKey ?? KeyCode.Tab);
    public static string Ability(int slot)
    {
        var a = Get<PlayerAbilities>();
        return a ? a.KeyName(slot) : new[] { "1", "2", "3" }[slot];
    }
    public static string AbilityName(int slot)
    {
        var a = Get<PlayerAbilities>();
        return a ? a.abilities[slot].name : new[] { "Thunder", "Fire Bolt", "Ice Chamber" }[slot];
    }
    public static int AbilityCost(int slot)
    {
        var a = Get<PlayerAbilities>();
        return Mathf.RoundToInt(a ? a.Cost(slot) : new[] { 15f, 25f, 35f }[slot]);
    }

    public static Section[] All()
    {
        var list = new List<Section>
        {
            new Section("MOVEMENT",
                new Row(Move, "Move (W forward, S back, A left, D right)"),
                new Row(Jump, "Jump"),
                new Row("Hold " + Shield, "Sprint (while moving; " + Sprint + " also works)")),
            new Section("COMBAT",
                new Row(Attack, "Sword - tap for a 7-hit combo"),
                new Row("Hold " + Attack, "Heavy slam / charged lunge"),
                new Row(Attack + " in the air", "Air combo (up to 5 hits)"),
                new Row(Fireball, "Fireball - hold to charge (auto lock-on)")),
            new Section("DEFENSE",
                new Row("Hold " + Shield, "Shield bubble (standing still)"),
                new Row("Tap " + Shield + " + " + MoveSlash, "Flash step dodge / air dash"),
                new Row("Hold " + Heal, "Kneel and heal (uses magic)")),
            new Section("ULTIMATE",
                new Row(Ultimate, "Unleash the ultimate (full gauge)"),
                new Row(Ability(0), $"{AbilityName(0)} ({AbilityCost(0)} gauge)"),
                new Row(Ability(1), $"{AbilityName(1)} ({AbilityCost(1)} gauge)"),
                new Row(Ability(2), $"{AbilityName(2)} ({AbilityCost(2)} gauge)"),
                new Row("In ultimate", "ONE ability at 3x - ends the ultimate")),
        };
        var other = new List<Row> { new Row("Esc", "Pause / controls") };
        var cams = Object.FindAnyObjectByType<CameraModeSwitcher>();
        if (cams && cams.toggleKey != KeyCode.None) other.Add(new Row(Key(cams.toggleKey), "Switch camera"));
        list.Add(new Section("OTHER", other.ToArray()));
        return list.ToArray();
    }

    static T Get<T>() where T : Component
    {
        var p = HudUtil.FindPlayer();
        return p && p.TryGetComponent(out T c) ? c : null;
    }

    /// <summary>A key as players say it: "Left Shift", "Right Click", "3"...</summary>
    public static string Key(KeyCode k)
    {
        switch (k)
        {
            case KeyCode.LeftShift: return "Left Shift";
            case KeyCode.RightShift: return "Right Shift";
            case KeyCode.LeftControl: return "Left Ctrl";
            case KeyCode.RightControl: return "Right Ctrl";
            case KeyCode.LeftAlt: return "Left Alt";
            case KeyCode.Mouse0: return "Left Click";
            case KeyCode.Mouse1: return "Right Click";
            case KeyCode.Mouse2: return "Middle Click";
            case KeyCode.Escape: return "Esc";
            case KeyCode.Return: return "Enter";
            case KeyCode.UpArrow: return "Up";
            case KeyCode.DownArrow: return "Down";
            case KeyCode.LeftArrow: return "Left";
            case KeyCode.RightArrow: return "Right";
        }
        string s = k.ToString();
        return s.StartsWith("Alpha") ? s.Substring(5) : s;
    }
}

/// <summary>Small helpers for building uGUI from code (pause menu, tips).</summary>
public static class UiKit
{
    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static RectTransform Fill(string name, Transform parent)
    {
        var rt = Rect(name, parent);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    /// <summary>A box at 'anchor' of the parent (pivot at its own centre top when topPivot).</summary>
    public static RectTransform Box(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var rt = Rect(name, parent);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    public static Image Image(RectTransform rt, Color c, bool raycast = false)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = raycast;
        return img;
    }

    public static Text Text(RectTransform rt, string text, int size, TextAnchor align, Color c, bool bold = true)
    {
        var t = rt.gameObject.AddComponent<Text>();
        t.font = HudUtil.Font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.alignment = align;
        t.color = c;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var o = rt.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.8f);
        o.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }

    /// <summary>A key "chip": a rounded-looking dark box with the key name in it.</summary>
    public static RectTransform KeyChip(Transform parent, string key, Vector2 pos, float width, float height, int fontSize)
    {
        var chip = Box("Key", parent, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, new Vector2(width, height));
        Image(chip, new Color(0.16f, 0.24f, 0.38f, 0.95f));
        var edge = chip.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(0.55f, 0.75f, 1f, 0.9f);
        edge.effectDistance = new Vector2(2f, -2f);
        Text(Fill("Text", chip), key, fontSize, TextAnchor.MiddleCenter, Color.white);
        return chip;
    }

    public static Button Button(Transform parent, string label, Vector2 pos, Vector2 size, System.Action onClick)
    {
        var rt = Box(label, parent, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), pos, size);
        var img = Image(rt, new Color(0.2f, 0.32f, 0.52f, 1f), raycast: true);
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        var colors = b.colors;
        colors.highlightedColor = new Color(1.25f, 1.25f, 1.3f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.85f);
        colors.fadeDuration = 0.05f;
        b.colors = colors;
        b.onClick.AddListener(() => onClick());
        Text(Fill("Label", rt), label, 28, TextAnchor.MiddleCenter, Color.white);
        return b;
    }
}
