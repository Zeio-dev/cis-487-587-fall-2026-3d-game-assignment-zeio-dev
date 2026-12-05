using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// The ultimate gauge (third meter, worth 50). Filled by magic crystals (+15), defeating Rocklings (+5 each)
/// and the Cinder Warden (instantly full). Press TAB when it's full to unleash it:
///   - the player crackles with blue electricity and glows blue
///   - the gauge drains from 50 to 0; while it lasts:
///       unlimited magic, no cooldowns (even after a full-charge fireball),
///       every regular sword hit counts as a HEAVY attack with a 10% chance to stun the enemy.
/// Added to the player automatically (or Add Component > Player > Player Ultimate).
/// </summary>
[AddComponentMenu("Player/Player Ultimate")]
public class PlayerUltimate : MonoBehaviour
{
    [Header("Gauge")]
    [Min(1f)] public float maxUltimate = 50f;
    [Tooltip("Live readout.")]
    [SerializeField] float current;
    [Tooltip("Needs a full gauge to start. Off = can start with any amount.")]
    public bool requireFull = true;

    [Header("While active")]
    public KeyCode activateKey = KeyCode.Tab;
    [Tooltip("Seconds a full gauge lasts once unleashed.")]
    [Min(1f)] public float duration = 15f;
    [Tooltip("Chance (0-1) that a sword hit stuns the enemy while the ultimate is active.")]
    [Range(0f, 1f)] public float stunChance = 0.1f;
    [Tooltip("How long that stun lasts (seconds).")]
    [Min(0f)] public float stunSeconds = 2f;

    [Header("Look")]
    public Color electricColor = new Color(0.35f, 0.75f, 1f);
    [Range(1, 8)] public int boltCount = 5;

    [Header("Events")]
    public UnityEvent onActivated;
    public UnityEvent onEnded;

    public float Current => current;
    public float Max => maxUltimate;
    public float Fraction => current / maxUltimate;
    public bool IsFull => current >= maxUltimate - 0.001f;
    public bool IsActive { get; private set; }
    public bool CanActivate => !IsActive && (requireFull ? IsFull : current > 0f);

    public event Action<bool> ActiveChanged;

    PlayerMagic magic;
    Light glow;
    GameObject aura;
    readonly List<LineRenderer> bolts = new List<LineRenderer>();
    float nextBolt, nextSpark, height = 1.8f;

    private void Start() => magic = PlayerMagic.On(gameObject);

    /// <summary>Adds to the gauge (ignored while it's draining).</summary>
    public void Add(float amount)
    {
        if (amount <= 0f || IsActive) return;
        bool wasFull = IsFull;
        current = Mathf.Min(maxUltimate, current + amount);
        if (!wasFull && IsFull)
            PlaceholderSparkle.Spawn(transform.position + Vector3.up, new Vector3(1.5f, 2f, 1.5f), electricColor, Color.white, 40);
    }

    public void Fill() => Add(maxUltimate);

    /// <summary>Spends gauge on an ability (not while the ultimate is draining). False if there isn't enough.</summary>
    public bool TrySpend(float amount)
    {
        if (IsActive || current + 0.001f < amount) return false;
        current = Mathf.Max(0f, current - amount);
        return true;
    }

    /// <summary>Fills the player's ultimate gauge (from enemies, pickups...).</summary>
    public static void Give(float amount)
    {
        var p = HudUtil.FindPlayer();
        if (p) On(p).Add(amount);
    }

    public static void GiveFull()
    {
        var p = HudUtil.FindPlayer();
        if (p) On(p).Fill();
    }

    /// <summary>True if the player's ultimate is running right now.</summary>
    public static bool ActiveOn(GameObject player) =>
        player && player.TryGetComponent(out PlayerUltimate u) && u.IsActive;

    public static PlayerUltimate On(GameObject player)
    {
        if (!player.TryGetComponent(out PlayerUltimate u)) u = player.AddComponent<PlayerUltimate>();
        return u;
    }

    private void Update()
    {
        if (PauseMenu.IsPaused) return;
        if (!IsActive)
        {
            if (Input.GetKeyDown(activateKey) && CanActivate && !PlayerStun.IsStunnedNow(gameObject)) Activate();
            return;
        }
        current -= maxUltimate / duration * Time.deltaTime;
        if (current <= 0f) { current = 0f; End(); return; }
        Crackle();
    }

    [ContextMenu("Test: Fill Gauge")]
    void TestFill() => current = maxUltimate;

    void Activate()
    {
        IsActive = true;
        if (magic) magic.Unlimited = true;
        height = FxUtil.TopOf(transform);

        glow = FxUtil.PointLight(transform, electricColor, 7f, 4f);
        glow.transform.localPosition = Vector3.up * height * 0.55f;
        aura = FxUtil.Shape(PrimitiveType.Sphere, "Ultimate Aura", transform,
                            FxUtil.Unlit(new Color(electricColor.r, electricColor.g, electricColor.b, 0.18f), transparent: true));
        aura.transform.localPosition = Vector3.up * height * 0.5f;
        aura.transform.localScale = new Vector3(1.3f, height * 1.05f, 1.3f);
        for (int i = 0; i < boltCount; i++) bolts.Add(NewBolt(i));

        PlaceholderSparkle.Spawn(transform.position + Vector3.up * height * 0.5f, new Vector3(2.5f, height, 2.5f), electricColor, Color.white, 120);
        CameraShake.Shake(0.25f, 0.35f);
        onActivated?.Invoke();
        ActiveChanged?.Invoke(true);
    }

    /// <summary>Stops the ultimate right away and empties the gauge (e.g. after an ultimate ability is used).</summary>
    public void EndNow()
    {
        if (!IsActive) return;
        current = 0f;
        End();
    }

    void End()
    {
        IsActive = false;
        if (magic) magic.Unlimited = false;
        if (glow) Destroy(glow.gameObject);
        if (aura) Destroy(aura);
        foreach (var b in bolts) if (b) Destroy(b.gameObject);
        bolts.Clear();
        onEnded?.Invoke();
        ActiveChanged?.Invoke(false);
    }

    private void OnDisable() { if (IsActive) End(); }

    LineRenderer NewBolt(int i)
    {
        var go = new GameObject("Electric Bolt " + (i + 1));
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 7;
        lr.widthMultiplier = 0.045f;
        lr.sharedMaterial = FxUtil.Unlit(Color.Lerp(electricColor, Color.white, 0.55f));
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    // jagged lightning arcs that jump around the body, a flickering light and sparks
    void Crackle()
    {
        float t = Time.time;
        float pulse = 0.75f + 0.25f * Mathf.PerlinNoise(t * 12f, 0f);
        if (glow) glow.intensity = 3f + 3f * pulse;
        if (aura) aura.transform.localScale = new Vector3(1.3f, height * 1.05f, 1.3f) * (0.97f + 0.06f * pulse);

        if (t >= nextBolt)
        {
            nextBolt = t + 0.05f;
            Vector3 c = transform.position;
            foreach (var lr in bolts)
            {
                if (!lr) continue;
                lr.enabled = UnityEngine.Random.value < 0.85f;
                float a0 = UnityEngine.Random.value * Mathf.PI * 2f;
                float y0 = UnityEngine.Random.Range(0.1f, height);
                float y1 = Mathf.Clamp(y0 + UnityEngine.Random.Range(-0.9f, 0.9f), 0.05f, height + 0.2f);
                float a1 = a0 + UnityEngine.Random.Range(-1.6f, 1.6f);
                for (int i = 0; i < lr.positionCount; i++)
                {
                    float f = i / (float)(lr.positionCount - 1);
                    float a = Mathf.Lerp(a0, a1, f), r = 0.42f + UnityEngine.Random.Range(-0.12f, 0.2f);
                    lr.SetPosition(i, c + new Vector3(Mathf.Cos(a) * r, Mathf.Lerp(y0, y1, f) + UnityEngine.Random.Range(-0.08f, 0.08f), Mathf.Sin(a) * r));
                }
            }
        }
        if (t >= nextSpark)
        {
            nextSpark = t + 0.1f;
            PlaceholderSparkle.Spawn(transform.position + Vector3.up * height * 0.5f, new Vector3(1.1f, height, 1.1f), electricColor, Color.white, 5);
        }
    }
}
