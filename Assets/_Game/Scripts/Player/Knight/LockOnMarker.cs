using UnityEngine;

/// <summary>
/// The lock-on marker shown on the enemy a fireball will fly at: a spinning ring around its feet and a
/// bobbing diamond over its head. Made by Knight Combat; one is reused and simply moved between targets.
/// </summary>
[AddComponentMenu("")]
public class LockOnMarker : MonoBehaviour
{
    Transform target;
    LineRenderer ring;
    Transform diamond;
    float radius = 0.8f, top = 1.5f, popIn;
    const int Points = 40;

    public static LockOnMarker Create(Color color)
    {
        var go = new GameObject("Lock-On Marker");
        var m = go.AddComponent<LockOnMarker>();
        m.ring = go.AddComponent<LineRenderer>();
        m.ring.loop = true;
        m.ring.positionCount = Points;
        m.ring.useWorldSpace = false;
        m.ring.widthMultiplier = 0.06f;
        m.ring.sharedMaterial = FxUtil.Unlit(color);
        m.ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        m.ring.receiveShadows = false;
        m.diamond = FxUtil.Shape(PrimitiveType.Cube, "Diamond", go.transform, FxUtil.Unlit(color)).transform;
        go.SetActive(false);
        return m;
    }

    /// <summary>Shows the marker on this target (null hides it).</summary>
    public void Show(Health h)
    {
        Transform t = h ? h.transform : null;
        if (t == target && gameObject.activeSelf == (t != null)) return;
        target = t;
        if (!t) { gameObject.SetActive(false); return; }
        var b = KnightCombat.BoundsOf(t);
        radius = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z) * 1.1f, 0.5f, 3f);
        top = Mathf.Max(b.max.y - t.position.y, 0.8f) + 0.45f;
        popIn = 0f;
        gameObject.SetActive(true);
    }

    private void LateUpdate()
    {
        if (!target) { gameObject.SetActive(false); return; }
        popIn = Mathf.MoveTowards(popIn, 1f, Time.deltaTime * 6f);
        float s = Mathf.Lerp(1.8f, 1f, popIn * popIn);                 // snaps in from wide to tight
        transform.position = target.position + Vector3.up * 0.06f;
        transform.rotation = Quaternion.Euler(0f, Time.time * 120f, 0f);
        for (int i = 0; i < Points; i++)
        {
            float a = i * Mathf.PI * 2f / Points;
            float r = radius * s * (i % 10 < 5 ? 1f : 0.88f);           // notched ring
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
        }
        diamond.localPosition = Vector3.up * (top + 0.1f * Mathf.Sin(Time.time * 5f));
        diamond.localRotation = Quaternion.Euler(45f, 0f, 45f);
        diamond.localScale = Vector3.one * 0.22f * s;
    }
}
