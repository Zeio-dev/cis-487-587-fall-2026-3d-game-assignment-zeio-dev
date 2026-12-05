using UnityEngine;

/// <summary>
/// Earthquake shockwave: glowing rings that race outward along the floor and fade, with dust and sparks
/// kicked up around the edge. Spawned in code (ShockwaveRing.Spawn); cleans itself up.
/// </summary>
[AddComponentMenu("")]   // spawned by Cinder Warden, not added by hand
public class ShockwaveRing : MonoBehaviour
{
    const int Segments = 72;
    LineRenderer[] rings;
    float radius, duration, t;
    Color color;
    static Material mat;

    public static void Spawn(Vector3 groundCenter, float radius, Color color, float duration = 0.6f)
    {
        var go = new GameObject("Earthquake Shockwave");
        go.transform.position = groundCenter + Vector3.up * 0.08f;
        var s = go.AddComponent<ShockwaveRing>();
        s.radius = radius; s.color = color; s.duration = Mathf.Max(0.1f, duration);
        s.rings = new[] { s.MakeRing("Ring Outer", 0.55f), s.MakeRing("Ring Inner", 0.3f) };

        // dust + embers kicked up around the edge of the ring, and cracks of light in the middle
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 2f / 8f;
            Vector3 p = groundCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * 0.8f + Vector3.up * 0.3f;
            PlaceholderSparkle.Spawn(p, new Vector3(radius * 0.5f, 0.4f, radius * 0.5f),
                                     new Color(0.45f, 0.38f, 0.32f), color, 18);
        }
        PlaceholderSparkle.Spawn(groundCenter + Vector3.up * 0.3f, new Vector3(radius * 0.8f, 0.3f, radius * 0.8f),
                                 color, new Color(1f, 0.85f, 0.4f), 60);
    }

    LineRenderer MakeRing(string n, float width)
    {
        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.loop = true;
        lr.useWorldSpace = false;
        lr.positionCount = Segments;
        lr.widthMultiplier = width;
        lr.alignment = LineAlignment.TransformZ;            // lie flat on the floor
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        lr.sharedMaterial = Mat();
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    private void Update()
    {
        t += Time.deltaTime / duration;
        for (int r = 0; r < rings.Length; r++)
        {
            float local = Mathf.Clamp01(t * (r == 0 ? 1f : 1.25f) - r * 0.1f);
            float rad = radius * (1f - (1f - local) * (1f - local));       // fast out, eases at the edge
            float alpha = 1f - local;
            var lr = rings[r];
            lr.startColor = lr.endColor = new Color(color.r, color.g, color.b, alpha);
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, 0f));
            }
        }
        if (t >= 1.3f) Destroy(gameObject);
    }

    static Material Mat()
    {
        if (mat) return mat;
        mat = new Material(Shader.Find("Sprites/Default")) { name = "Shockwave (generated)" };
        return mat;
    }
}
