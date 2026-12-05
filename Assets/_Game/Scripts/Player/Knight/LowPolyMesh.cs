using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds simple flat-shaded low-poly shapes in code (the same look as the Blender-made enemies):
/// tapered boxes, faceted prisms/cones, rounded "rock" spheres and a diamond-section sword blade.
/// Every face gets its own vertices so lighting shows crisp facets.
/// </summary>
public static class LowPolyMesh
{
    class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<int> t = new List<int>();
        public void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }

        public Mesh Build(string name)
        {
            // all shapes here are convex: make every triangle face away from the centre
            Vector3 centre = Vector3.zero;
            foreach (var p in v) centre += p;
            centre /= Mathf.Max(1, v.Count);
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, (a + b + c) / 3f - centre) < 0f) { int s = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = s; }
            }
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>Box from y=0 to y=size.y (or centred with 'centred'), top face scaled by topScale, bottom by bottomScale.</summary>
    public static Mesh Box(string name, Vector3 size, Vector2 topScale, Vector2 bottomScale, Vector3 offset, bool centred = true)
    {
        var b = new Builder();
        float y0 = centred ? -size.y * 0.5f : 0f, y1 = y0 + size.y;
        Vector3 C(float sx, float y, float sz, Vector2 s) => offset + new Vector3(sx * size.x * 0.5f * s.x, y, sz * size.z * 0.5f * s.y);
        Vector3 b0 = C(-1, y0, -1, bottomScale), b1 = C(1, y0, -1, bottomScale), b2 = C(1, y0, 1, bottomScale), b3 = C(-1, y0, 1, bottomScale);
        Vector3 t0 = C(-1, y1, -1, topScale), t1 = C(1, y1, -1, topScale), t2 = C(1, y1, 1, topScale), t3 = C(-1, y1, 1, topScale);
        b.Quad(b0, b1, b2, b3); b.Quad(t0, t1, t2, t3);
        b.Quad(b0, b1, t1, t0); b.Quad(b1, b2, t2, t1); b.Quad(b2, b3, t3, t2); b.Quad(b3, b0, t0, t3);
        return b.Build(name);
    }

    public static Mesh Box(string name, Vector3 size, Vector3 offset) => Box(name, size, Vector2.one, Vector2.one, offset);

    /// <summary>Faceted cylinder/cone along Y, from y=0 (radius r0) to y=height (radius r1). r1 = 0 makes a cone.</summary>
    public static Mesh Prism(string name, int sides, float r0, float r1, float height, Vector3 offset, Vector2 squash = default)
    {
        if (squash == default) squash = Vector2.one;
        var b = new Builder();
        var bot = new Vector3[sides]; var top = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = (i + 0.5f) * Mathf.PI * 2f / sides;
            var dir = new Vector3(Mathf.Cos(a) * squash.x, 0f, Mathf.Sin(a) * squash.y);
            bot[i] = offset + dir * r0;
            top[i] = offset + dir * r1 + Vector3.up * height;
        }
        Vector3 cb = offset, ct = offset + Vector3.up * height;
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            if (r1 > 0.0001f) b.Quad(bot[i], bot[j], top[j], top[i]); else b.Tri(bot[i], bot[j], ct);
            b.Tri(cb, bot[j], bot[i]);
            if (r1 > 0.0001f) b.Tri(ct, top[i], top[j]);
        }
        return b.Build(name);
    }

    /// <summary>Faceted ball (icosphere, 1 subdivision), stretched by scale. Jag roughens it like a rock.</summary>
    public static Mesh Ball(string name, float radius, Vector3 scale, Vector3 offset, float jag = 0f, int seed = 1)
    {
        float p = (1f + Mathf.Sqrt(5f)) / 2f;
        var pts = new List<Vector3>
        {
            new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
            new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
            new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
        };
        int[] f =
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
        };
        // one subdivision
        var faces = new List<int>();
        var mid = new Dictionary<long, int>();
        int Mid(int a, int c)
        {
            long key = a < c ? ((long)a << 32) | (uint)c : ((long)c << 32) | (uint)a;
            if (mid.TryGetValue(key, out int i)) return i;
            pts.Add((pts[a] + pts[c]) * 0.5f);
            return mid[key] = pts.Count - 1;
        }
        for (int i = 0; i < f.Length; i += 3)
        {
            int a = f[i], c = f[i + 1], d = f[i + 2];
            int ab = Mid(a, c), bc = Mid(c, d), ca = Mid(d, a);
            faces.AddRange(new[] { a, ab, ca, c, bc, ab, d, ca, bc, ab, bc, ca });
        }
        var rnd = new System.Random(seed);
        for (int i = 0; i < pts.Count; i++)
        {
            float r = radius * (1f + (float)(rnd.NextDouble() * 2 - 1) * jag);
            Vector3 n = pts[i].normalized * r;
            pts[i] = offset + Vector3.Scale(n, scale);
        }
        var b = new Builder();
        for (int i = 0; i < faces.Count; i += 3) b.Tri(pts[faces[i]], pts[faces[i + 1]], pts[faces[i + 2]]);
        return b.Build(name);
    }

    /// <summary>Sword blade along +Y: diamond cross-section (width x thickness), straight edges, pointed tip.</summary>
    public static Mesh Blade(string name, float length, float width, float thickness, float tipLength, Vector3 offset)
    {
        var b = new Builder();
        float body = length - tipLength;
        Vector3 L0 = offset + new Vector3(-width * 0.5f, 0, 0), R0 = offset + new Vector3(width * 0.5f, 0, 0);
        Vector3 F0 = offset + new Vector3(0, 0, thickness * 0.5f), B0 = offset + new Vector3(0, 0, -thickness * 0.5f);
        Vector3 up = Vector3.up * body;
        Vector3 L1 = L0 + up, R1 = R0 + up, F1 = F0 + up, B1 = B0 + up;
        Vector3 tip = offset + Vector3.up * length;
        b.Quad(L0, F0, F1, L1); b.Quad(F0, R0, R1, F1); b.Quad(R0, B0, B1, R1); b.Quad(B0, L0, L1, B1);
        b.Tri(L1, F1, tip); b.Tri(F1, R1, tip); b.Tri(R1, B1, tip); b.Tri(B1, L1, tip);
        b.Quad(L0, F0, R0, B0);
        return b.Build(name);
    }
}
