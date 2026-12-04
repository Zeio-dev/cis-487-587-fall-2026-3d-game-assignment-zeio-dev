using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The keys the player is carrying. Lives on the Player.
/// You don't have to add it by hand: KeyPickup adds it the first time the player grabs a key.
/// Keys are identified by a name (e.g. "Gold"), so one gate can need a different key from another.
/// </summary>
public class PlayerKeys : MonoBehaviour
{
    [Tooltip("Keys currently held (shown here so you can watch it in Play mode).")]
    [SerializeField] List<string> keys = new List<string>();

    // The carried key objects, so a gate can take the actual key from the player
    readonly List<KeyPickup> carried = new List<KeyPickup>();

    public event Action<string> KeyAdded;
    public event Action<string> KeyRemoved;

    public bool Has(string keyId) => keys.Contains(keyId);

    public void Add(string keyId, KeyPickup keyObject = null)
    {
        keys.Add(keyId);
        if (keyObject) carried.Add(keyObject);
        KeyAdded?.Invoke(keyId);
    }

    /// <summary>
    /// Removes a key and returns the key object the player was carrying (null if it had none).
    /// </summary>
    public KeyPickup Take(string keyId)
    {
        if (!keys.Remove(keyId)) return null;
        KeyPickup obj = carried.Find(k => k && k.keyId == keyId);
        if (obj) carried.Remove(obj);
        KeyRemoved?.Invoke(keyId);
        return obj;
    }

    /// <summary>Gets the PlayerKeys on this object, adding one if it isn't there yet.</summary>
    public static PlayerKeys On(GameObject player)
    {
        var k = player.GetComponent<PlayerKeys>();
        return k ? k : player.AddComponent<PlayerKeys>();
    }
}
