using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Small helpers for effects made in code: glowing / see-through URP materials (cached per colour),
/// a "stars over the head" stun effect and a few shapes.
/// </summary>
public static class FxUtil
{
    static readonly Dictionary<(Color, bool), Material> unlit = new Dictionary<(Color, bool), Material>();
    static readonly Dictionary<Color, Material> lit = new Dictionary<Color, Material>();

    /// <summary>A flat, bright (unlit) material. Transparent uses the colour's alpha.</summary>
    public static Material Unlit(Color c, bool transparent = false)
    {
        if (unlit.TryGetValue((c, transparent), out var m) && m) return m;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader) shader = Shader.Find("Unlit/Color");
        m = new Material(shader) { name = "FX Unlit (generated)" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
        if (transparent) MakeTransparent(m, additive: false);
        unlit[(c, transparent)] = m;
        return m;
    }

    /// <summary>A shaded material that also glows (emission) in its colour.</summary>
    public static Material Glowing(Color c, float glow = 1.2f)
    {
        if (lit.TryGetValue(c, out var m) && m) return m;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        m = new Material(shader) { name = "FX Glowing (generated)" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.75f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * glow);
        lit[c] = m;
        return m;
    }

    static void MakeTransparent(Material m, bool additive)
    {
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        m.SetInt("_ZWrite", 0);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
    }

    /// <summary>A primitive with no collider and no shadows, using the given material.</summary>
    public static GameObject Shape(PrimitiveType type, string name, Transform parent, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.Destroy(go.GetComponent<Collider>());
        if (parent) go.transform.SetParent(parent, false);
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }

    /// <summary>A point light (no shadows).</summary>
    public static Light PointLight(Transform parent, Color c, float range, float intensity)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(parent, false);
        var l = go.AddComponent<Light>();
        l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
        return l;
    }

    /// <summary>Height of the top of something's renderers above its position (fallback 1.5).</summary>
    public static float TopOf(Transform t)
    {
        float top = 0f;
        foreach (var r in t.GetComponentsInChildren<Renderer>())
            if (!(r is ParticleSystemRenderer) && !(r is TrailRenderer) && !(r is LineRenderer))
                top = Mathf.Max(top, r.bounds.max.y - t.position.y);
        return top > 0.2f ? top : 1.5f;
    }
}
