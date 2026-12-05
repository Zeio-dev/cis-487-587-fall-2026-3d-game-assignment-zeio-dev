using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Anything the player can use with the Interact button (E / D-pad Up).
/// Add it to any object (Add Component > Level > Interactable), then use "On Interact" to choose what happens
/// (turn on a light, play an animation, enable an object, call a function...).
///
/// When the player is within Interact Range, the prompt shows and E triggers it.
/// If several are in range, the nearest one wins.
/// KeyPickup and KeyLockedGate are special versions of this.
/// </summary>
[AddComponentMenu("Level/Interactable")]
public class Interactable : MonoBehaviour
{
    public static readonly List<Interactable> All = new List<Interactable>();

    [Header("Interaction")]
    [Tooltip("How close the player has to be to see the prompt and use this.")]
    [Min(0.1f)] public float interactRange = 2.5f;
    [Tooltip("Text shown on screen when the player is in range.")]
    public string promptText = "Press E to interact";
    [Tooltip("Can only be used once (the prompt goes away afterwards).")]
    public bool singleUse = false;

    [Tooltip("Sound played every time the player presses E on this.")]
    public AudioClip interactSound;
    [Range(0f, 1f)] public float interactVolume = 1f;

    [Tooltip("Runs every time the player presses E on this.")]
    public UnityEvent onInteract;

    protected bool used;

    /// <summary>Text to show right now. Return null/empty to show nothing.</summary>
    public virtual string Prompt => promptText;

    /// <summary>False = ignored by the player (e.g. already used).</summary>
    public virtual bool CanInteract => isActiveAndEnabled && !(singleUse && used) && DoesSomething;

    /// <summary>
    /// False for a plain Interactable with nothing hooked up (no On Interact calls, no sound). Such a leftover would
    /// otherwise grab the E press from a real one on the same object (e.g. the Key Pickup on Key_Gold) and do nothing.
    /// </summary>
    public bool DoesSomething =>
        GetType() != typeof(Interactable) || interactSound || (onInteract != null && onInteract.GetPersistentEventCount() > 0);

    /// <summary>The point range is measured from.</summary>
    public virtual Vector3 InteractPosition => transform.position;

    /// <summary>Squared distance (ignoring height) from the player to this. Compared against Interact Range.</summary>
    public virtual float FlatSqrDistance(Vector3 from)
    {
        Vector3 d = InteractPosition - from;
        d.y = 0f;
        return d.sqrMagnitude;
    }

    /// <summary>Called by PlayerInteractor when E is pressed. Versions of this call base.Interact first.</summary>
    public virtual void Interact(GameObject player)
    {
        used = true;
        if (interactSound) AudioSource.PlayClipAtPoint(interactSound, InteractPosition, interactVolume);
        onInteract?.Invoke();
    }

    protected virtual void Start() => FindPlayer(this);

    protected virtual void OnEnable() => All.Add(this);
    protected virtual void OnDisable() => All.Remove(this);

    /// <summary>Finds the Player and makes sure it has a PlayerInteractor (so you don't have to add it by hand).</summary>
    protected static Transform FindPlayer(Object context)
    {
        var p = GameObject.FindGameObjectWithTag("Player");
        if (!p) { Debug.LogWarning($"{context.name}: no object tagged 'Player' found.", context); return null; }
        if (!p.GetComponent<PlayerInteractor>()) p.AddComponent<PlayerInteractor>();
        return p.transform;
    }

    protected virtual void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(InteractPosition, interactRange);
    }
}
