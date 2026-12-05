using System.Collections.Generic;
using UnityEngine;

/// <summary>Finds the player's enemies: anything with Health that's alive, not the player and not on the player's side.</summary>
public static class EnemyFinder
{
    static readonly Collider[] buffer = new Collider[256];
    static GameObject cachedPlayer;

    static GameObject Player
    {
        get
        {
            if (!cachedPlayer) cachedPlayer = HudUtil.FindPlayer();
            return cachedPlayer;
        }
    }

    public static bool IsEnemy(Health h)
    {
        if (!h || h.IsDead || h.friendly) return false;
        var p = Player;
        return !p || !h.transform.IsChildOf(p.transform);
    }

    /// <summary>Every enemy whose colliders are within 'radius' of 'centre'.</summary>
    public static List<Health> InRadius(Vector3 centre, float radius)
    {
        var list = new List<Health>();
        int n = Physics.OverlapSphereNonAlloc(centre, radius, buffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var h = buffer[i].GetComponentInParent<Health>();
            if (IsEnemy(h) && !list.Contains(h)) list.Add(h);
        }
        return list;
    }

    /// <summary>The closest enemy within 'radius' (null if none).</summary>
    public static Health Nearest(Vector3 centre, float radius)
    {
        Health best = null;
        float bestD = float.MaxValue;
        foreach (var h in InRadius(centre, radius))
        {
            float d = (h.transform.position - centre).sqrMagnitude;
            if (d < bestD) { bestD = d; best = h; }
        }
        return best;
    }

    /// <summary>The middle of an enemy's body (for aiming / lightning strikes).</summary>
    public static Vector3 Centre(Health h) => KnightCombat.BoundsOf(h.transform).center;

    /// <summary>The floor under a point (ignores anything with Health), or the point itself if there's none.</summary>
    public static Vector3 Ground(Vector3 p, float up = 1.5f, float down = 12f)
    {
        var hits = Physics.RaycastAll(p + Vector3.up * up, Vector3.down, up + down, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue; Vector3 at = p;
        foreach (var hit in hits)
            if (!hit.collider.GetComponentInParent<Health>() && !hit.collider.GetComponentInParent<Rigidbody>() && hit.distance < best)
            { best = hit.distance; at = hit.point; }
        return at;
    }
}
