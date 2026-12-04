using UnityEngine;

/// <summary>
/// Stand-in sparkle effect built entirely in code, so it works with no assets.
/// Used by Key Locked Gate when its "Open Effect Prefab" slot is empty.
/// To replace it: make your own particle prefab and drag it into that slot.
/// </summary>
public static class PlaceholderSparkle
{
    static Material material;

    /// <summary>Spawns a one-shot gold/white sparkle burst filling an area of the given size.</summary>
    public static GameObject Spawn(Vector3 position, Vector3 areaSize) =>
        Spawn(position, areaSize, new Color(1f, 0.85f, 0.3f), Color.white, 90);

    /// <summary>Same, with your own colours (random between the two) and particle count.</summary>
    public static GameObject Spawn(Vector3 position, Vector3 areaSize, Color colorA, Color colorB, int count)
    {
        var go = new GameObject("Sparkle (placeholder)");
        go.transform.position = position;

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // must be stopped to change Duration

        var main = ps.main;
        main.duration = 1f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
        main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
        main.gravityModifier = -0.15f;                 // drift gently upward
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        main.stopAction = ParticleSystemStopAction.Destroy; // cleans itself up

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[]
        {
            new ParticleSystem.Burst(0f, (short)count),
            new ParticleSystem.Burst(0.15f, (short)Mathf.Max(1, count * 4 / 9)),
        });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;  // fill the doorway
        shape.scale = new Vector3(Mathf.Max(areaSize.x, 0.5f), Mathf.Max(areaSize.y, 0.5f), Mathf.Max(areaSize.z, 0.5f));

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

        var color = ps.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        color.color = fade;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = GetMaterial();

        ps.Play();
        return go;
    }

    // Soft round dot, made once and reused
    static Material GetMaterial()
    {
        if (material) return material;

        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!shader) shader = Shader.Find("Sprites/Default");
        material = new Material(shader) { name = "Sparkle (placeholder)", mainTexture = tex };

        // URP particle shader: make it transparent + additive so the sparkles glow
        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f);   // Transparent
            material.SetFloat("_Blend", 2f);     // Additive
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", tex);
        return material;
    }
}
