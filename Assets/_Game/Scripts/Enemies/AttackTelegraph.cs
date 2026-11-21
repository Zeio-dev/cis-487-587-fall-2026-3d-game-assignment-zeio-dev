using UnityEngine;

/// <summary>
/// The red danger zone on the floor that fills up before an enemy attack lands.
/// Outline = full area at low alpha, Fill = grows from 0 to full over the windup.
/// Works with no setup (CreateDefault builds one from quads + generated textures);
/// for nicer art make a prefab with this component and assign Outline/Fill renderers.
/// </summary>
public class AttackTelegraph : MonoBehaviour
{
    [SerializeField] Transform outline;
    [SerializeField] Transform fill;
    [SerializeField] float groundOffset = 0.05f;

    EnemyAI.AttackShape shape;
    float radius;
    Vector2 size;
    float duration;
    float elapsed;

    static Texture2D circleTex;
    static Material outlineMat, fillMat;

    public void Show(EnemyAI.AttackShape shape, float radius, Vector2 size, float duration)
    {
        this.shape = shape; this.radius = radius; this.size = size; this.duration = Mathf.Max(0.01f, duration);
        elapsed = 0f;

        if (shape == EnemyAI.AttackShape.Circle)
            outline.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
        else
            outline.localScale = new Vector3(size.x, size.y, 1f);

        // Default telegraph: pick texture by shape
        var r1 = outline.GetComponent<Renderer>();
        var r2 = fill.GetComponent<Renderer>();
        if (r1 && r1.sharedMaterial == outlineMat && outlineMat != null)
        {
            Texture tex = shape == EnemyAI.AttackShape.Circle ? circleTex : Texture2D.whiteTexture;
            var block = new MaterialPropertyBlock();
            block.SetTexture("_MainTex", tex);
            r1.SetPropertyBlock(block);
            r2.SetPropertyBlock(block);
        }
        UpdateFill(0f);
    }

    public void SetPose(Vector3 groundCenter, Quaternion rotation)
    {
        transform.SetPositionAndRotation(groundCenter + Vector3.up * groundOffset, rotation);
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        UpdateFill(Mathf.Clamp01(elapsed / duration));
    }

    void UpdateFill(float t)
    {
        if (shape == EnemyAI.AttackShape.Circle)
        {
            fill.localScale = new Vector3(radius * 2f * t, radius * 2f * t, 1f);
            fill.localPosition = new Vector3(0f, 0.01f, 0f);
        }
        else
        {
            // Rectangle fills from the enemy's end toward the far end
            fill.localScale = new Vector3(size.x, size.y * t, 1f);
            fill.localPosition = new Vector3(0f, 0.01f, -size.y * 0.5f + size.y * t * 0.5f);
        }
    }

    // ---------------- Zero-setup default ----------------

    public static AttackTelegraph CreateDefault()
    {
        EnsureAssets();
        var root = new GameObject("AttackTelegraph");
        var t = root.AddComponent<AttackTelegraph>();
        t.outline = MakeQuad("Outline", root.transform, outlineMat);
        t.fill = MakeQuad("Fill", root.transform, fillMat);
        return t;
    }

    static Transform MakeQuad(string name, Transform parent, Material mat)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        // IMPORTANT: primitives come with a collider - remove it or the telegraph would block movement
        Destroy(q.GetComponent<Collider>());
        q.transform.SetParent(parent, false);
        q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // lie flat, facing up
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return q.transform;
    }

    static void EnsureAssets()
    {
        if (outlineMat != null) return;

        const int res = 128;
        circleTex = new Texture2D(res, res, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float c = (res - 1) * 0.5f;
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                float a = Mathf.Clamp01((1f - d) * res * 0.5f);   // anti-aliased edge
                circleTex.SetPixel(x, y, new Color(1, 1, 1, a));
            }
        circleTex.Apply();

        // Sprites/Default is unlit + transparent, always included in builds and renders fine in URP
        var shader = Shader.Find("Sprites/Default");
        outlineMat = new Material(shader) { color = new Color(1f, 0.1f, 0.1f, 0.25f), renderQueue = 3000 };
        fillMat = new Material(shader) { color = new Color(1f, 0.15f, 0.1f, 0.45f), renderQueue = 3001 };
    }
}
