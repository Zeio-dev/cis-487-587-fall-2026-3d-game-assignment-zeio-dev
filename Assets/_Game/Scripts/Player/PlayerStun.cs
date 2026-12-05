using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Lets things stun the player (e.g. the Cinder Warden's earthquake). While stunned the player can't move,
/// jump, interact or use skills; stars sparkle over their head and "STUNNED" counts down.
/// Added to the player automatically the first time something stuns them, or add it yourself
/// (Add Component > Player > Player Stun) to change how it looks.
/// </summary>
[AddComponentMenu("Player/Player Stun")]
public class PlayerStun : MonoBehaviour
{
    [Tooltip("Scripts switched off while stunned. Left empty = Player Movement, Player Interactor and any other player controls found.")]
    public List<Behaviour> disableWhileStunned = new List<Behaviour>();

    [Tooltip("Seconds after the stun starts before the player is frozen in place (lets knockback show first).")]
    [Min(0f)] public float freezeDelay = 0.25f;

    [Header("Look")]
    public bool showStars = true;
    public Color starColor = new Color(1f, 0.9f, 0.3f);
    [Tooltip("Metres above the player's feet.")]
    public float starHeight = 2.3f;
    public bool showLabel = true;

    [Header("Events")]
    public UnityEvent onStunned;
    public UnityEvent onRecovered;

    public bool IsStunned => Time.time < stunnedUntil;
    public float TimeLeft => Mathf.Max(0f, stunnedUntil - Time.time);

    float stunnedUntil = -1f, stunStart, nextStar;
    bool wasStunned;
    Rigidbody rb;
    readonly List<Behaviour> switchedOff = new List<Behaviour>();

    private void Awake() => rb = GetComponent<Rigidbody>();

    /// <summary>Stuns for this many seconds (a longer stun replaces a shorter one).</summary>
    public void Stun(float seconds)
    {
        if (seconds <= 0f) return;
        if (!IsStunned) stunStart = Time.time;
        stunnedUntil = Mathf.Max(stunnedUntil, Time.time + seconds);
        if (!wasStunned) Begin();
    }

    /// <summary>While stunned: switch this script off and switch it back on when the stun ends.</summary>
    public void KeepOff(Behaviour b)
    {
        if (!IsStunned || !b) return;
        b.enabled = false;
        if (!switchedOff.Contains(b)) switchedOff.Add(b);
    }

    /// <summary>Ends the stun now.</summary>
    public void Clear() => stunnedUntil = -1f;

    void Begin()
    {
        wasStunned = true;
        if (disableWhileStunned.Count == 0) FindControls();
        switchedOff.Clear();
        foreach (var b in disableWhileStunned)
            if (b && b.enabled) { b.enabled = false; switchedOff.Add(b); }
        onStunned?.Invoke();
    }

    void End()
    {
        wasStunned = false;
        foreach (var b in switchedOff) if (b) b.enabled = true;
        switchedOff.Clear();
        onRecovered?.Invoke();
    }

    void FindControls()
    {
        void Add<T>() where T : Behaviour { var c = GetComponent<T>(); if (c) disableWhileStunned.Add(c); }
        Add<PlayerMovement>();
        Add<PlayerInteractor>();
        Add<PlayerController>();
        Add<PlayerCombat>();
    }

    private void Update()
    {
        if (wasStunned && !IsStunned) { End(); return; }
        if (!IsStunned || !showStars || Time.time < nextStar) return;
        nextStar = Time.time + 0.35f;
        PlaceholderSparkle.Spawn(transform.position + Vector3.up * starHeight, new Vector3(0.9f, 0.15f, 0.9f), starColor, Color.white, 8);
    }

    private void FixedUpdate()
    {
        // hold the player in place (gravity still works)
        if (IsStunned && rb && !rb.isKinematic && Time.time - stunStart >= freezeDelay)
            rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
    }

    private void OnGUI()
    {
        if (!IsStunned || !showLabel) return;
        var cam = Camera.main;
        if (!cam) return;
        Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * (starHeight + 0.5f));
        if (sp.z < 0f) return;
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 18 };
        var r = new Rect(sp.x - 80f, Screen.height - sp.y - 15f, 160f, 30f);
        style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), $"STUNNED {TimeLeft:0.0}", style);
        style.normal.textColor = starColor;
        GUI.Label(r, $"STUNNED {TimeLeft:0.0}", style);
    }

    /// <summary>Gets the PlayerStun on this object, adding one if needed.</summary>
    public static PlayerStun On(GameObject player)
    {
        var s = player.GetComponent<PlayerStun>();
        return s ? s : player.AddComponent<PlayerStun>();
    }

    /// <summary>True if this object has a PlayerStun that is currently stunned.</summary>
    public static bool IsStunnedNow(GameObject player) =>
        player && player.TryGetComponent(out PlayerStun s) && s.IsStunned;
}
