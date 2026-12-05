using System.Collections;
using UnityEngine;

/// <summary>
/// The treasure chest in the reward room (Chest_Reward). Walk up and press Interact (E): the chest jolts open with a
/// golden burst and a heart rises out of it and flies into the player: +1 heart on the health meter, healed to full.
/// Works once. Added to "Chest_Reward" automatically (or Add Component > Level > Reward Chest on any chest).
/// </summary>
[AddComponentMenu("Level/Reward Chest")]
public class RewardChest : Interactable
{
    [Header("Reward")]
    [Tooltip("Extra hearts the chest gives.")]
    [Range(1, 5)] public int hearts = 1;
    [Tooltip("Also heal the player to full.")]
    public bool healToFull = true;
    public Color burstColor = new Color(1f, 0.8f, 0.3f);

    const string ChestName = "Chest_Reward";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        var go = GameObject.Find(ChestName);
        if (go && !go.GetComponent<RewardChest>()) go.AddComponent<RewardChest>();
    }

    private void Reset() => Defaults();
    private void Awake() { if (promptText == "Press E to interact") Defaults(); }

    void Defaults()
    {
        promptText = "Press E to open the chest";
        singleUse = true;
        interactRange = 2.6f;
    }

    Bounds ChestBounds()
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(transform.position + Vector3.up * 0.5f, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    public override Vector3 InteractPosition => ChestBounds().center;

    public override void Interact(GameObject player)
    {
        base.Interact(player);
        StartCoroutine(Open(player));
    }

    IEnumerator Open(GameObject player)
    {
        Bounds b = ChestBounds();
        PlaceholderSparkle.Spawn(b.center + Vector3.up * 0.4f, b.size, burstColor, Color.white, 120);
        CameraShake.Shake(0.12f, 0.25f);

        var light = FxUtil.PointLight(transform, burstColor, 6f, 0f);
        light.transform.position = b.center + Vector3.up * 1f;

        // the chest jolts as the lid bursts open
        Vector3 home = transform.position;
        for (float t = 0f; t < 0.35f; t += Time.deltaTime)
        {
            float k = 1f - t / 0.35f;
            transform.position = home + new Vector3(Mathf.Sin(t * 70f) * 0.05f * k, Mathf.Abs(Mathf.Sin(t * 18f)) * 0.08f * k, 0f);
            light.intensity = 5f * (1f - k * 0.5f);
            yield return null;
        }
        transform.position = home;

        // a heart rises out of the chest and is collected straight away by the player standing there
        var heart = HeartContainerPickup.Drop(new Vector3(b.center.x, b.max.y - 0.2f, b.center.z));
        heart.hearts = hearts;
        heart.healToFull = healToFull;
        heart.collectRadius = interactRange + 2f;
        heart.pickupDelay = 1.1f;
        heart.floatHeight = 1.4f;

        for (float t = 0f; t < 1.5f; t += Time.deltaTime)
        {
            light.intensity = Mathf.Lerp(5f, 1.2f, t / 1.5f);
            yield return null;
        }
    }
}
