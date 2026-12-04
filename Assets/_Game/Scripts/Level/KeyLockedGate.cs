using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A gate that opens when the player has the right key and uses Interact (E / D-pad Up) near it.
/// Put this on Gate_KeyLocked.
///
/// Only opens if the player is carrying the matching key. The carried key flies into the lock and is used up,
/// then (Open Style) the gate sinks under the floor in a sparkle (default), shrinks away, or slides by "Open Offset".
/// The sparkle is a built-in placeholder until you drag your own prefab into "Open Effect Prefab".
/// Effects: fill in the sound / particle fields, and/or hook anything else up to the events.
/// </summary>
[AddComponentMenu("Level/Key Locked Gate")]
public class KeyLockedGate : Interactable
{
    [Header("Lock")]
    [Tooltip("Must match the Key Id on the KeyPickup that opens this gate.")]
    public string keyId = "Gold";
    [Tooltip("Take the key away from the player when the gate opens.")]
    public bool useUpKey = true;
    [Tooltip("Prompt shown when the player is near but doesn't have the key. Empty = show nothing.")]
    public string lockedPromptText = "Locked - needs the Gold Key";

    [Header("Key insert")]
    [Tooltip("Where the carried key flies to. Empty = Lock Offset from the gate's base (the gold lock).")]
    public Transform lockPoint;
    public Vector3 lockOffset = new Vector3(0f, 1.6f, 0f);
    [Tooltip("Seconds for the key to fly from the player into the lock.")]
    [Min(0f)] public float keyInsertTime = 0.6f;

    public enum OpenStyle { SinkIntoFloor, Disappear, Slide }

    [Header("Opening")]
    [Tooltip("Sink Into Floor = the gate slides down under the map in a sparkle (nothing is deleted, just moved).\n" +
             "Disappear = the gate shrinks away in a sparkle and is switched off.\n" +
             "Slide = the gate moves by Open Offset (e.g. up, portcullis style).")]
    public OpenStyle openStyle = OpenStyle.SinkIntoFloor;

    [Tooltip("Sink Into Floor only: extra distance below the floor so no part of the gate pokes out.")]
    [Min(0f)] public float sinkExtraDepth = 0.5f;

    [Tooltip("Disappear only: seconds the gate takes to shrink away.")]
    [Min(0f)] public float disappearDuration = 0.35f;

    [Header("Opening motion (Sink Into Floor / Slide)")]
    [Tooltip("Slide only: how far (in metres) the gate moves when it opens. Default = up 3.2, clear of the 3 m doorway.")]
    public Vector3 openOffset = new Vector3(0f, 3.2f, 0f);
    [Tooltip("Seconds the gate takes to sink / slide.")]
    [Min(0f)] public float openDuration = 1.5f;
    [Tooltip("Seconds to wait after the key goes in before the gate starts moving (time for an effect to play first).")]
    [Min(0f)] public float openDelay = 0f;
    public AnimationCurve openCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Turn off the gate's colliders as soon as it starts opening, so the player can't get stuck on it.")]
    public bool disableCollidersOnOpen = true;

    [Header("Effects - when it opens")]
    public AudioClip openSound;
    [Range(0f, 1f)] public float openVolume = 1f;
    [Tooltip("Spawned at the gate when it opens. Drag your own sparkle/particle prefab here to replace the placeholder.")]
    public GameObject openEffectPrefab;
    [Tooltip("When Open Effect Prefab is empty, play a simple built-in gold sparkle instead.")]
    public bool usePlaceholderSparkle = true;
    [Tooltip("Where to spawn the effect. Empty = the middle of the gate.")]
    public Transform effectPoint;
    [Tooltip("Seconds before the spawned effect is destroyed. 0 = never.")]
    public float effectLifetime = 5f;
    [Tooltip("Runs when the key reaches the lock (before the gate moves).")]
    public UnityEvent onUnlocked;
    [Tooltip("Runs when the gate has finished moving.")]
    public UnityEvent onFullyOpened;

    [Header("Effects - when it's locked")]
    [Tooltip("Played if the player presses E without the key.")]
    public AudioClip lockedSound;
    [Range(0f, 1f)] public float lockedVolume = 1f;
    [Tooltip("Runs if the player presses E without the key.")]
    public UnityEvent onLockedAttempt;

    public bool IsOpen { get; private set; }

    bool unlocking, started;
    Transform player;
    Vector3 closedPos;
    Bounds closedBounds;

    public override bool CanInteract => base.CanInteract && !IsOpen && !unlocking;
    public override Vector3 InteractPosition => started ? closedPos : transform.position;
    public override string Prompt => PlayerHasKey() ? promptText : lockedPromptText;

    // Range is measured from the nearest part of the gate, not its centre,
    // so you can use it from anywhere along its width
    public override float FlatSqrDistance(Vector3 from)
    {
        Bounds b = started ? closedBounds : GateBounds();
        Vector3 nearest = b.ClosestPoint(new Vector3(from.x, b.center.y, from.z));
        Vector3 d = nearest - from;
        d.y = 0f;
        return d.sqrMagnitude;
    }

    void Reset()
    {
        interactRange = 2f;
        promptText = "Press E to interact";
    }

    protected override void Start()
    {
        closedPos = transform.position;
        closedBounds = GateBounds();
        started = true;
        player = FindPlayer(this);
    }

    bool PlayerHasKey()
    {
        var keys = player ? player.GetComponent<PlayerKeys>() : null;
        return keys && keys.Has(keyId);
    }

    Vector3 LockPosition => lockPoint ? lockPoint.position : InteractPosition + lockOffset;

    public override void Interact(GameObject who)
    {
        if (!CanInteract) return;
        player = who.transform;

        if (!PlayerHasKey())
        {
            if (lockedSound) AudioSource.PlayClipAtPoint(lockedSound, closedPos, lockedVolume);
            onLockedAttempt?.Invoke();
            return;
        }

        if (!useUpKey) { Open(); return; }

        KeyPickup key = who.GetComponent<PlayerKeys>().Take(keyId);
        if (key && keyInsertTime > 0f)
        {
            unlocking = true;
            key.InsertInto(LockPosition, keyInsertTime, Open);
        }
        else
        {
            if (key) key.InsertInto(LockPosition, 0f, null);
            Open();
        }
    }

    /// <summary>Opens the gate without a key check (handy to call from other scripts or events).</summary>
    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;

        if (openSound) AudioSource.PlayClipAtPoint(openSound, closedPos, openVolume);
        SpawnOpenEffect();
        onUnlocked?.Invoke();

        StartCoroutine(OpenRoutine());
    }

    void SpawnOpenEffect()
    {
        Bounds b = GateBounds();
        Vector3 pos = effectPoint ? effectPoint.position : b.center;
        Quaternion rot = effectPoint ? effectPoint.rotation : transform.rotation;

        GameObject fx = null;
        if (openEffectPrefab) fx = Instantiate(openEffectPrefab, pos, rot);
        else if (usePlaceholderSparkle) fx = PlaceholderSparkle.Spawn(pos, b.size);

        if (fx && effectLifetime > 0f) Destroy(fx, effectLifetime);
    }

    Bounds GateBounds()
    {
        var renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(transform.position + Vector3.up * 1.5f, new Vector3(4f, 3f, 0.5f));
        Bounds b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    IEnumerator OpenRoutine()
    {
        if (openDelay > 0f) yield return new WaitForSeconds(openDelay);

        if (disableCollidersOnOpen || openStyle == OpenStyle.Disappear)
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

        if (openStyle == OpenStyle.Disappear)
        {
            // Shrink towards the middle of the gate (its pivot is at the bottom, so shift up as it shrinks), then remove it
            Vector3 startScale = transform.localScale;
            Vector3 startPos = transform.position;
            Vector3 toCentre = GateBounds().center - startPos;
            for (float t = 0f; t < disappearDuration; t += Time.deltaTime)
            {
                float s = Mathf.Lerp(1f, 0.05f, Mathf.SmoothStep(0f, 1f, t / disappearDuration));
                transform.localScale = startScale * s;
                transform.position = startPos + toCentre * (1f - s);
                yield return null;
            }
            onFullyOpened?.Invoke();
            gameObject.SetActive(false); // last: this also stops this coroutine
            yield break;
        }

        // Sink: straight down by the gate's own height (+ a margin) so it ends up fully under the floor
        Vector3 offset = openStyle == OpenStyle.SinkIntoFloor
            ? Vector3.down * (closedBounds.max.y - closedPos.y + sinkExtraDepth)
            : openOffset;

        Vector3 openPos = closedPos + offset;
        for (float t = 0f; t < openDuration; t += Time.deltaTime)
        {
            transform.position = Vector3.LerpUnclamped(closedPos, openPos, openCurve.Evaluate(t / openDuration));
            yield return null;
        }
        transform.position = openPos;

        onFullyOpened?.Invoke();
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        Vector3 c = InteractPosition;
        Gizmos.color = Color.green;
        Gizmos.DrawLine(c, c + openOffset);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(LockPosition, 0.2f);
    }
}
