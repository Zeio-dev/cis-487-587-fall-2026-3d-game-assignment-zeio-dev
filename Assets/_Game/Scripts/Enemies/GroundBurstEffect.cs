using UnityEngine;

/// <summary>
/// Smoke + flying rocks for something bursting out of the ground (the Cinder Warden's entrance).
/// Built entirely in code: a billowing smoke cloud that keeps puffing for a while, plus rock chunks
/// thrown up and out that bounce on the floor and crumble away. Cleans itself up.
/// </summary>
[AddComponentMenu("")]   // spawned in code, not added by hand
public class GroundBurstEffect : MonoBehaviour
{
    static Material smokeMat;

    /// <param name="center">Ground point in the middle of the burst.</param>
    /// <param name="radius">How wide the hole/cloud is.</param>
    /// <param name="seconds">How long the smoke keeps pouring out.</param>
    /// <param name="rockLook">Optional renderer whose mesh + materials the rocks copy.</param>
    /// <param name="rocks">Number of rock chunks.</param>
    public static void Spawn(Vector3 center, float radius, float seconds, MeshRenderer rockLook, int rocks = 16)
    {
        var root = new GameObject("Ground Burst (smoke + rocks)");
        root.transform.position = center;
        root.AddComponent<GroundBurstEffect>();
        MakeSmoke(root.transform, radius, seconds);
        for (int i = 0; i < rocks; i++) Debris.Launch(center, radius, rockLook);
        Destroy(root, seconds + 4f);
    }

    /// <summary>A second, smaller wave of rocks (e.g. halfway through the rise).</summary>
    public static void Rocks(Vector3 center, float radius, MeshRenderer rockLook, int rocks)
    {
        for (int i = 0; i < rocks; i++) Debris.Launch(center, radius, rockLook);
    }

    // ------------------------------------------------------------------ smoke
    static void MakeSmoke(Transform parent, float radius, float seconds)
    {
        var go = new GameObject("Smoke");
        go.transform.SetParent(parent, false);
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // emit upward

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = Mathf.Max(0.1f, seconds);
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(radius * 0.5f, radius * 1.1f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.38f, 0.35f, 0.55f), new Color(0.25f, 0.22f, 0.21f, 0.65f));
        main.gravityModifier = -0.05f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 300;

        var emission = ps.emission;
        emission.rateOverTime = new ParticleSystem.MinMaxCurve(45f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.2f));
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 30) });   // big puff when the ground breaks

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius;
        shape.radiusThickness = 1f;

        var vel = ps.velocityOverLifetime;     // rolls outward as it rises
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.radial = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.4f;
        noise.frequency = 0.5f;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.8f));

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.75f, 0.55f), 0f), new GradientColorKey(Color.white, 0.25f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortMode = ParticleSystemSortMode.Distance;
        r.sharedMaterial = SmokeMaterial();

        ps.Play();
    }

    static Material SmokeMaterial()
    {
        if (smokeMat) return smokeMat;

        // soft, lumpy puff texture
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n - 0.5f, v = (y + 0.5f) / n - 0.5f;
                float d = Mathf.Sqrt(u * u + v * v) * 2f;
                float lump = Mathf.PerlinNoise(x * 0.12f, y * 0.12f) * 0.5f + 0.5f;
                float a = Mathf.Clamp01(1f - d) * lump;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!shader) shader = Shader.Find("Sprites/Default");
        smokeMat = new Material(shader) { name = "Smoke (generated)", mainTexture = tex };
        if (smokeMat.HasProperty("_Surface"))
        {
            smokeMat.SetFloat("_Surface", 1f);   // Transparent
            smokeMat.SetFloat("_Blend", 0f);     // Alpha (normal see-through smoke)
            smokeMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            smokeMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            smokeMat.SetFloat("_ZWrite", 0f);
            smokeMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            smokeMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        if (smokeMat.HasProperty("_BaseMap")) smokeMat.SetTexture("_BaseMap", tex);
        return smokeMat;
    }

    // ------------------------------------------------------------------ rocks
    /// <summary>One rock chunk: flies up and out, bounces on the floor, then crumbles away.</summary>
    [AddComponentMenu("")]
    public class Debris : MonoBehaviour
    {
        Vector3 vel, spinAxis;
        float spin, floorY, life;
        int bounces;
        static Material fallbackMat;

        public static void Launch(Vector3 center, float radius, MeshRenderer look)
        {
            GameObject go;
            float size = Random.Range(0.18f, 0.5f);
            if (look && look.TryGetComponent(out MeshFilter mf) && mf.sharedMesh)
            {
                go = new GameObject("Rock Debris");
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = look.sharedMaterials;
                float m = Mathf.Max(mf.sharedMesh.bounds.size.x, mf.sharedMesh.bounds.size.y, mf.sharedMesh.bounds.size.z);
                go.transform.localScale = Vector3.one * (size / Mathf.Max(m, 0.01f));
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Rock Debris";
                Destroy(go.GetComponent<Collider>());
                go.transform.localScale = new Vector3(Random.Range(0.7f, 1.2f), Random.Range(0.5f, 1f), Random.Range(0.7f, 1.2f)) * size;
                if (!fallbackMat)
                {
                    fallbackMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                    fallbackMat.color = new Color(0.25f, 0.21f, 0.2f);
                }
                go.GetComponent<MeshRenderer>().sharedMaterial = fallbackMat;
            }
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Vector2 c = Random.insideUnitCircle * radius;
            go.transform.position = center + new Vector3(c.x, 0.1f, c.y);
            go.transform.rotation = Random.rotation;

            var d = go.AddComponent<Debris>();
            Vector3 outward = new Vector3(c.x, 0f, c.y).normalized;
            if (outward == Vector3.zero) outward = Random.insideUnitSphere.normalized;
            d.vel = outward * Random.Range(2f, 5f) + Vector3.up * Random.Range(4f, 9f);
            d.spinAxis = Random.onUnitSphere;
            d.spin = Random.Range(200f, 600f);
            d.floorY = center.y;
            d.life = Random.Range(2f, 3f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            vel += Physics.gravity * dt;
            Vector3 p = transform.position + vel * dt;
            if (p.y < floorY && vel.y < 0f)
            {
                p.y = floorY;
                if (bounces++ < 2) { vel = new Vector3(vel.x * 0.5f, -vel.y * 0.35f, vel.z * 0.5f); spin *= 0.5f; }
                else { vel = Vector3.zero; spin = 0f; }
            }
            transform.position = p;
            transform.Rotate(spinAxis, spin * dt, Space.World);

            life -= dt;
            if (life < 0.6f) transform.localScale *= Mathf.Max(0f, 1f - dt * 3f);   // crumble away
            if (life <= 0f) Destroy(gameObject);
        }
    }
}
