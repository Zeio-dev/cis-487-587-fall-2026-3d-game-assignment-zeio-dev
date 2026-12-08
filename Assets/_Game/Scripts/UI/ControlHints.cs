using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Control tips that pop up (top of the screen) as the battle goes on, each one the first time it matters:
///   start               -> moving, jumping, sprinting, Esc for all controls
///   an enemy gets close -> sword combo, heavy attack, fireball
///   first hit taken     -> shield and dodge
///   first jump          -> air combo
///   hurt                -> hold C to kneel and heal
///   gauge reaches 15/25/35 -> the 1 / 2 / 3 abilities
///   gauge full          -> Tab for the ultimate;  ultimate on -> one ability, 3x stronger, ends it
/// Each tip shows once per play. Made automatically by Game HUD when the game starts.
/// </summary>
[AddComponentMenu("UI/Control Hints")]
public class ControlHints : MonoBehaviour
{
    [Tooltip("Untick to turn the pop-up tips off.")]
    public bool showTips = true;
    [Tooltip("Seconds each tip stays on screen.")]
    [Min(1f)] public float showSeconds = 6f;
    [Tooltip("An enemy this close (metres) brings up the combat tip.")]
    [Min(1f)] public float enemyNear = 20f;

    struct Tip { public string title; public ControlsList.Row[] rows; }

    readonly Queue<Tip> queue = new Queue<Tip>();
    readonly HashSet<string> shown = new HashSet<string>();
    RectTransform card;
    CanvasGroup group;
    float shownFor = -1f, started, airTime;
    GameObject player;
    Health health;
    PlayerMovement movement;
    PlayerUltimate ultimate;
    PlayerAbilities abilities;
    bool hooked;

    public static void Ensure(Transform hud)
    {
        if (hud.GetComponentInChildren<ControlHints>(true)) return;
        var go = new GameObject("Control Hints", typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(hud, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        go.AddComponent<ControlHints>();
    }

    private void Start() => started = Time.time;

    void Hook()
    {
        player = HudUtil.FindPlayer();
        if (!player) return;
        hooked = true;
        health = player.GetComponent<Health>();
        movement = player.GetComponent<PlayerMovement>();
        ultimate = player.GetComponent<PlayerUltimate>();
        abilities = player.GetComponent<PlayerAbilities>();
        if (health) health.Damaged += _ => { if (shown.Contains("combat")) Show("defense"); };
        if (ultimate) ultimate.ActiveChanged += on => { if (on) Show("ultimateOn"); };
    }

    private void Update()
    {
        if (!showTips) { if (card) card.gameObject.SetActive(false); return; }
        if (!hooked) { Hook(); if (!hooked) return; }
        if (PauseMenu.IsPaused) { if (group) group.alpha = 0f; return; }

        Watch();
        Animate();
    }

    // ===================================================================== when to show what
    void Watch()
    {
        if (!player) return;
        Vector3 pos = player.transform.position;

        if (Time.time - started > 1f) Show("basics");
        if (EnemyFinder.Nearest(pos, enemyNear)) Show("combat");
        if (shown.Contains("combat") && Time.time - started > 20f && LastShownAgo("combat") > 15f) Show("defense");

        bool inAir = movement && !movement.IsGrounded;
        airTime = inAir ? airTime + Time.deltaTime : 0f;
        if (airTime > 0.25f && shown.Contains("combat")) Show("air");

        if (health && !health.IsDead && health.Current <= health.Max * 0.75f) Show("heal");

        if (ultimate)
        {
            if (!ultimate.IsActive)
            {
                var unlocked = new List<int>();
                for (int i = 0; i < 3; i++)
                    if (!shown.Contains("ability" + i) && ultimate.Current + 0.01f >= ControlsList.AbilityCost(i)) unlocked.Add(i);
                if (unlocked.Count > 0) ShowAbilities(unlocked);
            }
            if (ultimate.IsFull) Show("ultimate");
        }
    }

    readonly Dictionary<string, float> shownAt = new Dictionary<string, float>();
    float LastShownAgo(string id) => shownAt.TryGetValue(id, out float t) ? Time.time - t : float.MaxValue;

    void Show(string id)
    {
        if (!shown.Add(id)) return;
        shownAt[id] = Time.time;
        string atk = ControlsList.Attack;
        switch (id)
        {
            case "basics":
                Enqueue("CONTROLS",
                    new ControlsList.Row(ControlsList.Move, "Move"),
                    new ControlsList.Row(ControlsList.Jump, "Jump"),
                    new ControlsList.Row("Hold " + ControlsList.Shield, "Sprint (while moving)"),
                    new ControlsList.Row("Esc", "Pause - see every control"));
                break;
            case "combat":
                Enqueue("ENEMY AHEAD!",
                    new ControlsList.Row(atk, "Sword - keep tapping for a 7-hit combo"),
                    new ControlsList.Row("Hold " + atk, "Heavy slam / charged lunge"),
                    new ControlsList.Row(ControlsList.Fireball, "Fireball - hold to charge, auto lock-on"));
                break;
            case "defense":
                Enqueue("DEFEND YOURSELF",
                    new ControlsList.Row("Hold " + ControlsList.Shield, "Shield bubble (stand still)"),
                    new ControlsList.Row("Tap " + ControlsList.Shield + " + " + ControlsList.MoveSlash, "Flash step dodge (air dash in the air)"));
                break;
            case "air":
                Enqueue("AIR COMBAT",
                    new ControlsList.Row(atk + " in the air", "Air combo - up to 5 hits"),
                    new ControlsList.Row(ControlsList.Shield + " + " + ControlsList.MoveSlash, "One air dash per jump"));
                break;
            case "heal":
                Enqueue("HURT?",
                    new ControlsList.Row("Hold " + ControlsList.Heal, "Kneel and heal (uses magic)"));
                break;
            case "ultimate":
                Enqueue("ULTIMATE READY!",
                    new ControlsList.Row(ControlsList.Ultimate, "Unleash it: unlimited magic, no cooldowns"));
                break;
            case "ultimateOn":
                Enqueue("ULTIMATE ACTIVE",
                    new ControlsList.Row($"{ControlsList.Ability(0)} {ControlsList.Ability(1)} {ControlsList.Ability(2)}",
                                         "Pick ONE: free & 3x stronger, but it ends the ultimate"));
                break;
        }
    }

    void ShowAbilities(List<int> slots)
    {
        var rows = new List<ControlsList.Row>();
        foreach (int i in slots)
        {
            shown.Add("ability" + i);
            rows.Add(new ControlsList.Row(ControlsList.Ability(i), $"{ControlsList.AbilityName(i)} ({ControlsList.AbilityCost(i)} gauge)"));
        }
        Enqueue(rows.Count > 1 ? "NEW ABILITIES" : "NEW ABILITY", rows.ToArray());
    }

    void Enqueue(string title, params ControlsList.Row[] rows) => queue.Enqueue(new Tip { title = title, rows = rows });

    // ===================================================================== the card
    void Animate()
    {
        if (shownFor < 0f)
        {
            if (queue.Count == 0) return;
            Build(queue.Dequeue());
            shownFor = 0f;
        }
        shownFor += Time.unscaledDeltaTime;
        // a queued tip shortens the current one so they don't pile up
        float life = queue.Count > 0 ? Mathf.Min(showSeconds, 3.5f) : showSeconds;
        float fadeIn = Mathf.Clamp01(shownFor / 0.25f);
        float fadeOut = Mathf.Clamp01((life - shownFor) / 0.4f);
        group.alpha = Mathf.Min(fadeIn, fadeOut);
        float slide = 1f - fadeIn;
        card.anchoredPosition = new Vector2(0f, -30f + 40f * slide * slide);
        if (shownFor >= life) { Destroy(card.gameObject); card = null; shownFor = -1f; }
    }

    void Build(Tip tip)
    {
        if (card) Destroy(card.gameObject);
        const float w = 700f, rowH = 46f;
        float h = 70f + tip.rows.Length * rowH + 34f;
        card = UiKit.Box("Tip", transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(w, h));
        group = card.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        UiKit.Image(card, new Color(0.05f, 0.08f, 0.15f, 0.88f));
        var edge = card.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color(1f, 0.8f, 0.35f, 0.85f);
        edge.effectDistance = new Vector2(2f, -2f);

        UiKit.Text(UiKit.Box("Title", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(w - 40f, 50f)),
                   tip.title, 32, TextAnchor.MiddleCenter, new Color(1f, 0.84f, 0.4f));
        float y = 66f;
        const float chipW = 210f;
        foreach (var r in tip.rows)
        {
            UiKit.KeyChip(card, r.keys, new Vector2(24f, -y), chipW, rowH - 8f, 21);
            UiKit.Text(UiKit.Box("Action", card, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f + chipW + 16f, -y), new Vector2(w - chipW - 70f, rowH - 8f)),
                       r.action, 23, TextAnchor.MiddleLeft, Color.white, bold: false);
            y += rowH;
        }
        UiKit.Text(UiKit.Box("Footer", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(w - 40f, 28f)),
                   "Esc - all controls", 18, TextAnchor.MiddleCenter, new Color(0.7f, 0.78f, 0.9f), bold: false);
    }
}
