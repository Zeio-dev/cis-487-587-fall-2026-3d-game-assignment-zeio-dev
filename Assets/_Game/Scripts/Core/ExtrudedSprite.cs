using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns a sprite (e.g. the HUD's pixel heart PNG) into a solid 3D object: every opaque pixel becomes a little block,
/// with the picture on the front and back and the edge pixels' colours on the sides - like the image was
/// extruded / cut out of a thick slab. Works whether or not the texture is marked Read/Write.
/// </summary>
public static class ExtrudedSprite
{
    static readonly Dictionary<(Sprite, float), Mesh> meshes = new Dictionary<(Sprite, float), Mesh>();
    static readonly Dictionary<Sprite, Material> materials = new Dictionary<Sprite, Material>();

    /// <summary>
    /// The extruded mesh: 1 unit tall (the sprite's height), centred on the opaque pixels, front facing -Z.
    /// depthPixels = how thick the slab is, in pixels.
    /// </summary>
    public static Mesh Mesh(Sprite sprite, float depthPixels = 4f)
    {
        if (!sprite) return null;
        if (meshes.TryGetValue((sprite, depthPixels), out var cached) && cached) return cached;

        Rect r = sprite.textureRect;
        int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        Color32[] px = ReadPixels(sprite, w, h);
        bool Solid(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && px[y * w + x].a > 127;

        // bounds of the opaque pixels (to centre the result)
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (Solid(x, y)) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); }
        if (maxX < 0) return null;

        float p = 1f / (maxY - minY + 1);                     // one pixel, in units (height = 1)
        float cx = (minX + maxX + 1) * 0.5f, cy = (minY + maxY + 1) * 0.5f;
        float z = depthPixels * p * 0.5f;
        float texW = sprite.texture.width, texH = sprite.texture.height;

        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            normals.Add(n); normals.Add(n); normals.Add(n); normals.Add(n);
            uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
            // wind so the face points along n
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f) tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            else tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
        }

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!Solid(x, y)) continue;
                float x0 = (x - cx) * p, x1 = (x + 1 - cx) * p, y0 = (y - cy) * p, y1 = (y + 1 - cy) * p;
                // the pixel's own patch of the texture (front / back) and its centre (sides: a solid colour)
                Vector2 u00 = new Vector2((r.x + x) / texW, (r.y + y) / texH), u11 = new Vector2((r.x + x + 1) / texW, (r.y + y + 1) / texH);
                Vector2 u10 = new Vector2(u11.x, u00.y), u01 = new Vector2(u00.x, u11.y);
                Vector2 uc = (u00 + u11) * 0.5f;

                Quad(new Vector3(x0, y0, -z), new Vector3(x1, y0, -z), new Vector3(x1, y1, -z), new Vector3(x0, y1, -z), Vector3.back, u00, u10, u11, u01);
                Quad(new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z), Vector3.forward, u00, u10, u11, u01);
                if (!Solid(x - 1, y)) Quad(new Vector3(x0, y0, -z), new Vector3(x0, y1, -z), new Vector3(x0, y1, z), new Vector3(x0, y0, z), Vector3.left, uc, uc, uc, uc);
                if (!Solid(x + 1, y)) Quad(new Vector3(x1, y0, -z), new Vector3(x1, y1, -z), new Vector3(x1, y1, z), new Vector3(x1, y0, z), Vector3.right, uc, uc, uc, uc);
                if (!Solid(x, y - 1)) Quad(new Vector3(x0, y0, -z), new Vector3(x1, y0, -z), new Vector3(x1, y0, z), new Vector3(x0, y0, z), Vector3.down, uc, uc, uc, uc);
                if (!Solid(x, y + 1)) Quad(new Vector3(x0, y1, -z), new Vector3(x1, y1, -z), new Vector3(x1, y1, z), new Vector3(x0, y1, z), Vector3.up, uc, uc, uc, uc);
            }

        var mesh = new Mesh { name = sprite.name + " (extruded)" };
        if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        meshes[(sprite, depthPixels)] = mesh;
        return mesh;
    }

    /// <summary>A lit material showing the sprite's pixels (crisp, no blur), glowing a little in its own colours.</summary>
    public static Material Material(Sprite sprite, float glow = 0.35f)
    {
        if (materials.TryGetValue(sprite, out var m) && m) return m;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        m = new Material(shader) { name = sprite.name + " (extruded)" };
        var tex = sprite.texture;
        tex.filterMode = FilterMode.Point;                   // keep the pixel-art edges sharp
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.7f);
        if (glow > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", tex);
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.white * glow);
        }
        materials[sprite] = m;
        return m;
    }

    // the sprite's pixels, even from a texture that isn't readable (copied through the GPU)
    static Color32[] ReadPixels(Sprite s, int w, int h)
    {
        Rect r = s.textureRect;
        var tex = s.texture;
        if (tex.isReadable)
        {
            var c = tex.GetPixels(Mathf.RoundToInt(r.x), Mathf.RoundToInt(r.y), w, h);
            var res = new Color32[c.Length];
            for (int i = 0; i < c.Length; i++) res[i] = c[i];
            return res;
        }
        var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
        Graphics.Blit(tex, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
        copy.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var px = copy.GetPixels32();
        Object.Destroy(copy);
        return px;
    }
}
