using System.Collections;
using UnityEngine;

/// <summary>
/// The exit portal (Portal_Exit). Press Interact (E) next to it: the player is pulled into the portal in a flash of
/// light and the Exit Screen appears (your own PNG, see ExitScreen). Added to "Portal_Exit" automatically
/// (or Add Component > Level > Exit Portal on any object).
/// </summary>
[AddComponentMenu("Level/Exit Portal")]
public class ExitPortal : Interactable
{
    public Color portalColor = new Color(0.4f, 0.75f, 1f);
    [Tooltip("Seconds the player takes to vanish into the portal before the screen appears.")]
    [Min(0f)] public float vanishSeconds = 0.9f;

    const string PortalName = "Portal_Exit";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        var go = GameObject.Find(PortalName);
        if (go && !go.GetComponent<ExitPortal>()) go.AddComponent<ExitPortal>();
    }

    private void Reset() => Defaults();
    private void Awake() { if (promptText == "Press E to interact") Defaults(); }

    void Defaults()
    {
        promptText = "Press E to enter the portal";
        singleUse = true;
        interactRange = 3.2f;
    }

    Bounds PortalBounds()
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(transform.position + Vector3.up * 1.9f, new Vector3(3f, 3.8f, 0.5f));
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    public override Vector3 InteractPosition => PortalBounds().center;

    public override void Interact(GameObject player)
    {
        base.Interact(player);
        StartCoroutine(Enter(player));
    }

    IEnumerator Enter(GameObject player)
    {
        // hand the controls over: the level is finished
        if (player.TryGetComponent(out PlayerAbilities abilities)) abilities.BreakMirrors();
        foreach (var c in new Behaviour[] {
                     player.GetComponent<PlayerHeal>(), abilities, player.GetComponent<PlayerDefense>(),
                     player.GetComponent<KnightCombat>(), player.GetComponent<PlayerUltimate>(), player.GetComponent<PlayerMovement>() })
            if (c) c.enabled = false;
        if (player.TryGetComponent(out Rigidbody rb)) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }

        Bounds b = PortalBounds();
        Vector3 core = b.center;
        var flash = FxUtil.PointLight(transform, portalColor, 10f, 0f);
        flash.transform.position = core;
        PlaceholderSparkle.Spawn(player.transform.position + Vector3.up, new Vector3(1.2f, 2f, 1.2f), portalColor, Color.white, 80);

        // drawn in and shrunk away
        Vector3 from = player.transform.position, scale = player.transform.localScale;
        for (float t = 0f; t < vanishSeconds; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / vanishSeconds);
            player.transform.position = Vector3.Lerp(from, new Vector3(core.x, from.y, core.z), k);
            player.transform.localScale = scale * Mathf.Lerp(1f, 0.05f, k);
            flash.intensity = 8f * k;
            yield return null;
        }
        foreach (var r in player.GetComponentsInChildren<Renderer>()) r.enabled = false;
        player.transform.localScale = scale;
        PlaceholderSparkle.Spawn(core, b.size * 0.8f, portalColor, Color.white, 160);
        CameraShake.Shake(0.15f, 0.3f);

        ExitScreen.Show();
    }
}
