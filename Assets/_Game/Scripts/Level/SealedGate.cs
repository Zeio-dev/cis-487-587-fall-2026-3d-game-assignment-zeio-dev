using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A gate with no key and no "Press E" prompt: it stays shut until something calls Open()
/// (e.g. the Cinder Warden when it's defeated, an Enemy Spawner's On All Defeated, or any UnityEvent).
/// Opens exactly like the key gate: a sparkle, then it slides straight down under the floor (nothing is deleted).
/// Add Component > Level > Sealed Gate on the gate (the Cinder Warden adds it to Gate_BossEntrance by itself).
/// </summary>
[AddComponentMenu("Level/Sealed Gate")]
public class SealedGate : MonoBehaviour
{
    [Tooltip("Seconds to wait after Open() is called before the gate moves.")]
    [Min(0f)] public float openDelay = 0.8f;
    [Tooltip("Seconds the gate takes to sink.")]
    [Min(0.05f)] public float openDuration = 1.5f;
    [Tooltip("Extra distance below the floor so no part of the gate pokes out.")]
    [Min(0f)] public float sinkExtraDepth = 0.5f;
    public AnimationCurve openCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Sparkle when it starts opening.")]
    public bool sparkle = true;
    [Tooltip("Ground shake while it sinks (0 = none).")]
    [Range(0f, 1f)] public float shake = 0.15f;
    public AudioClip openSound;
    [Range(0f, 1f)] public float openVolume = 1f;

    [Header("Events")]
    public UnityEvent onOpening;
    public UnityEvent onFullyOpened;

    public bool IsOpen { get; private set; }

    Vector3 closedPosition;
    bool knowsClosed;

    private void Awake()
    {
        closedPosition = transform.position;
        knowsClosed = true;
    }

    /// <summary>Opens the gate (does nothing if it's already open).</summary>
    public void Open()
    {
        if (IsOpen || !isActiveAndEnabled) return;
        IsOpen = true;
        StopAllCoroutines();
        StartCoroutine(OpenRoutine());
    }

    /// <summary>Raises the gate back up and makes it solid again (e.g. to lock the player into a boss arena).</summary>
    public void Close(float seconds = 0.7f)
    {
        if (!isActiveAndEnabled) return;
        IsOpen = false;
        StopAllCoroutines();
        StartCoroutine(CloseRoutine(seconds));
    }

    IEnumerator CloseRoutine(float seconds)
    {
        if (!knowsClosed) yield break;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = true;
        Vector3 from = transform.position;
        if (shake > 0f) CameraShake.Shake(shake * 1.5f, seconds);
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            transform.position = Vector3.LerpUnclamped(from, closedPosition, openCurve.Evaluate(t / seconds));
            yield return null;
        }
        transform.position = closedPosition;
        Bounds b = GateBounds();
        if (sparkle) PlaceholderSparkle.Spawn(b.center, b.size);
    }

    IEnumerator OpenRoutine()
    {
        if (openDelay > 0f) yield return new WaitForSeconds(openDelay);

        Bounds b = GateBounds();
        if (sparkle) PlaceholderSparkle.Spawn(b.center, b.size);
        if (openSound) AudioSource.PlayClipAtPoint(openSound, b.center, openVolume);
        if (shake > 0f) CameraShake.Shake(shake, openDuration);
        onOpening?.Invoke();

        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;   // can walk through straight away

        Vector3 closed = transform.position;
        Vector3 open = closed + Vector3.down * (b.max.y - closed.y + sinkExtraDepth);
        for (float t = 0f; t < openDuration; t += Time.deltaTime)
        {
            transform.position = Vector3.LerpUnclamped(closed, open, openCurve.Evaluate(t / openDuration));
            yield return null;
        }
        transform.position = open;
        onFullyOpened?.Invoke();
    }

    Bounds GateBounds()
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(transform.position + Vector3.up * 1.5f, new Vector3(4f, 3f, 0.5f));
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    [ContextMenu("Test: Open")]
    void TestOpen()
    {
        if (!Application.isPlaying) { Debug.Log("Press Play first."); return; }
        Open();
    }
}
