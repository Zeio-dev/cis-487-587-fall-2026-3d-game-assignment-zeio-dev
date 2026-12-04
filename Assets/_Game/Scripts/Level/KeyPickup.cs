using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A key the player picks up with Interact (E / D-pad Up). Put this on Key_Gold.
/// Once picked up it floats over the player (or, with Carry Style = Hidden, disappears into their "pocket")
/// until a KeyLockedGate uses it: then it flies into the lock and is gone.
/// No collider setup needed: range is checked by distance.
/// </summary>
[AddComponentMenu("Level/Key Pickup")]
public class KeyPickup : Interactable
{
    [Header("Key")]
    [Tooltip("Must match the Key Id on the gate it opens.")]
    public string keyId = "Gold";

    [Header("Idle animation")]
    public float spinSpeed = 90f;
    public float bobHeight = 0.15f;
    public float bobSpeed = 2f;

    public enum CarryStyle { FloatAboveHead, Hidden }

    [Header("Carrying")]
    [Tooltip("Float Above Head = the key stays visible, following the player.\n" +
             "Hidden = the key disappears when picked up (it's in your pocket) and only reappears to fly into the lock.")]
    public CarryStyle carryStyle = CarryStyle.FloatAboveHead;

    [Tooltip("Optional: a Transform on the player to hold the key at (e.g. the right hand bone). " +
             "Empty = the key floats at Carry Offset from the player.")]
    public Transform carryPoint;
    [Tooltip("Where the key floats relative to the player's feet when there's no Carry Point. " +
             "Default = just above the head.")]
    public Vector3 carryOffset = new Vector3(0f, 2.4f, 0f);
    [Tooltip("Key size while carried, relative to its size on the ground.")]
    [Min(0.01f)] public float carryScale = 0.5f;
    [Tooltip("How quickly the key catches up with the player. Higher = tighter.")]
    [Min(0.1f)] public float followSharpness = 12f;

    [Header("Effects")]
    [Tooltip("Sound played when picked up.")]
    public AudioClip pickupSound;
    [Range(0f, 1f)] public float pickupVolume = 1f;

    [Tooltip("Spawned where the key was picked up (e.g. a sparkle particle prefab).")]
    public GameObject pickupEffectPrefab;
    [Tooltip("Seconds before the spawned effect is destroyed. 0 = never.")]
    public float effectLifetime = 3f;

    [Tooltip("Anything else to do on pickup: show a message, play an animation, etc.")]
    public UnityEvent onPickedUp;
    [Tooltip("Runs when the key goes into a lock and disappears.")]
    public UnityEvent onUsed;

    enum State { OnGround, Carried, Used }
    State state = State.OnGround;

    Transform player;
    Vector3 groundPos;
    Vector3 baseScale;
    bool started;

    public bool IsCarried => state == State.Carried;

    public override bool CanInteract => base.CanInteract && state == State.OnGround;
    public override Vector3 InteractPosition => started ? groundPos : transform.position;

    void Reset() => promptText = "Press E to interact";

    protected override void Start()
    {
        groundPos = transform.position;
        baseScale = transform.localScale;
        started = true;
        player = FindPlayer(this);
    }

    void Update()
    {
        if (state != State.OnGround) return;
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        transform.position = groundPos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobHeight);
    }

    void LateUpdate()
    {
        // Follow after the player (and its animation) has moved this frame
        if (state != State.Carried || !player) return;

        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);

        Vector3 target = carryPoint
            ? carryPoint.position
            : player.position + carryOffset + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobHeight);

        float k = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, target, k);
        transform.localScale = Vector3.Lerp(transform.localScale, baseScale * carryScale, k);
    }

    public override void Interact(GameObject who)
    {
        if (state != State.OnGround) return;
        player = who.transform;
        state = State.Carried;

        // Unparent so the key isn't moved around by the level object it was placed under
        transform.SetParent(null, true);
        PlayerKeys.On(who).Add(keyId, this);

        // Any other Interactable on the key would now travel with the player and always be "nearest",
        // stealing every E press (e.g. from the gate). Switch them off.
        foreach (var other in GetComponents<Interactable>())
            if (other != this) other.enabled = false;

        if (carryStyle == CarryStyle.Hidden) SetVisible(false);

        if (pickupSound) AudioSource.PlayClipAtPoint(pickupSound, groundPos, pickupVolume);
        if (pickupEffectPrefab)
        {
            var fx = Instantiate(pickupEffectPrefab, groundPos, Quaternion.identity);
            if (effectLifetime > 0f) Destroy(fx, effectLifetime);
        }
        onPickedUp?.Invoke();
    }

    /// <summary>Flies the key into a lock, then hides it. Calls onDone when it arrives.</summary>
    public void InsertInto(Vector3 lockPosition, float duration, Action onDone)
    {
        state = State.Used;
        SetVisible(true); // a hidden key pops out above the player and flies to the lock
        StartCoroutine(InsertRoutine(lockPosition, duration, onDone));
    }

    IEnumerator InsertRoutine(Vector3 lockPosition, float duration, Action onDone)
    {
        Vector3 from = transform.position;
        Vector3 fromScale = transform.localScale;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float e = Mathf.SmoothStep(0f, 1f, t / duration);
            // Arc up a little on the way so it doesn't clip through the player
            transform.position = Vector3.Lerp(from, lockPosition, e) + Vector3.up * (Mathf.Sin(e * Mathf.PI) * 0.6f);
            transform.localScale = Vector3.Lerp(fromScale, fromScale * 0.6f, e);
            transform.Rotate(0f, spinSpeed * 4f * Time.deltaTime, 0f, Space.World);
            yield return null;
        }
        transform.position = lockPosition;

        onUsed?.Invoke();
        onDone?.Invoke();
        gameObject.SetActive(false);
    }

    void SetVisible(bool visible)
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
    }

    protected override void OnDrawGizmosSelected()
    {
        if (state == State.OnGround) base.OnDrawGizmosSelected();
    }
}
