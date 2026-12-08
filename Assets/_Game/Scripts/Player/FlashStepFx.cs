using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The flash step's look: a glowing see-through afterimage of the player left where they stood, and a streak of
/// light from there to where they landed. Both fade out on their own.
/// </summary>
[AddComponentMenu("")]
public class FlashStepFx : MonoBehaviour
{
    float life, age;
    Material mat;
    Color color;
    LineRenderer line;
    float width;
    readonly List<Mesh> baked = new List<Mesh>();

    static Material TransparentCopy(Color c)
    {
        var m = new Material(FxUtil.Unlit(c, transparent: true)) { name = "Flash Step Afterimage (instance)" };
        return m;
    }

    /// <summary>A frozen, glowing copy of how the player looks right now, fading over 'seconds'.</summary>
    public static void Afterimage(Transform player, Color c, float seconds)
    {
        var go = new GameObject("Flash Step Afterimage");
        var fx = go.AddComponent<FlashStepFx>();
        fx.life = seconds; fx.color = new Color(c.r, c.g, c.b, 0.55f);
        fx.mat = TransparentCopy(fx.color);

        foreach (var r in player.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            Mesh mesh; Vector3 scale;
            if (r is SkinnedMeshRenderer smr) { mesh = new Mesh(); smr.BakeMesh(mesh, true); fx.baked.Add(mesh); scale = Vector3.one; }
            else if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh) { mesh = mf.sharedMesh; scale = r.transform.lossyScale; }
            else continue;
            var part = new GameObject(r.name);
            part.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
            part.transform.localScale = scale;
            part.transform.SetParent(go.transform, true);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = part.AddComponent<MeshRenderer>();
            var mats = new Material[Mathf.Max(1, mesh.subMeshCount)];
            for (int i = 0; i < mats.Length; i++) mats[i] = fx.mat;
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
    }

    /// <summary>A bright streak of light between two points that thins out and fades fast.</summary>
    public static void Streak(Vector3 from, Vector3 to, Color c)
    {
        if ((to - from).sqrMagnitude < 0.04f) return;
        var go = new GameObject("Flash Step Streak");
        var fx = go.AddComponent<FlashStepFx>();
        fx.life = 0.22f; fx.color = c; fx.width = 0.9f;
        fx.line = go.AddComponent<LineRenderer>();
        fx.line.useWorldSpace = true;
        fx.line.positionCount = 2;
        fx.line.SetPosition(0, from);
        fx.line.SetPosition(1, to);
        fx.line.material = new Material(Shader.Find("Sprites/Default"));
        fx.line.shadowCastingMode = ShadowCastingMode.Off;
        fx.line.numCapVertices = 4;
        fx.line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.15f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0.5f));
        fx.Apply(0f);

        // a soft flash at the landing spot
        var l = FxUtil.PointLight(go.transform, c, 4f, 3f);
        l.transform.position = to;
    }

    private void Update()
    {
        age += Time.deltaTime;
        float k = Mathf.Clamp01(age / life);
        Apply(k);
        if (age >= life) Destroy(gameObject);
    }

    void Apply(float k)
    {
        if (line)
        {
            line.widthMultiplier = width * (1f - k);
            var a = new Color(1f, 1f, 1f, 0.9f * (1f - k));
            var b = new Color(color.r, color.g, color.b, 0.8f * (1f - k));
            line.startColor = b; line.endColor = a;      // brighter at the landing end
            var l = GetComponentInChildren<Light>();
            if (l) l.intensity = 3f * (1f - k);
        }
        if (mat)
        {
            var c = new Color(color.r, color.g, color.b, color.a * (1f - k) * (1f - k));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            mat.color = c;
        }
    }

    private void OnDestroy()
    {
        foreach (var m in baked) if (m) Destroy(m);
        if (mat) Destroy(mat);
        if (line && line.material) Destroy(line.material);
    }
}
