using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hit detection via physics overlap queries (no trigger colliders needed on weapons).
/// This is deterministic, frame-rate independent and is how most action games do melee/AoE hits.
/// </summary>
public static class CombatUtil
{
    static readonly Collider[] buffer = new Collider[64];
    static readonly HashSet<Health> hitThisQuery = new HashSet<Health>();

    public static int HitSphere(Vector3 center, float radius, LayerMask mask, HitInfo template,
                                float knockbackForce, GameObject attacker, HashSet<Health> alreadyHit = null)
    {
        int n = Physics.OverlapSphereNonAlloc(center, radius, buffer, mask, QueryTriggerInteraction.Collide);
        return Apply(n, center, template, knockbackForce, attacker, alreadyHit);
    }

    public static int HitBox(Vector3 center, Vector3 halfExtents, Quaternion rotation, LayerMask mask, HitInfo template,
                             float knockbackForce, GameObject attacker, HashSet<Health> alreadyHit = null)
    {
        int n = Physics.OverlapBoxNonAlloc(center, halfExtents, buffer, rotation, mask, QueryTriggerInteraction.Collide);
        return Apply(n, center, template, knockbackForce, attacker, alreadyHit);
    }

    static int Apply(int count, Vector3 origin, HitInfo template, float knockbackForce,
                     GameObject attacker, HashSet<Health> alreadyHit)
    {
        hitThisQuery.Clear();
        int landed = 0;
        Vector3 attackerPos = attacker ? attacker.transform.position : origin;

        for (int i = 0; i < count; i++)
        {
            var hp = buffer[i].GetComponentInParent<Health>();
            if (hp == null || hp.IsDead) continue;
            if (attacker && hp.gameObject == attacker) continue;          // never hit yourself
            if (!hitThisQuery.Add(hp)) continue;                          // multiple colliders, same target
            if (alreadyHit != null && !alreadyHit.Add(hp)) continue;      // multi-frame attack, hit once

            Vector3 dir = hp.transform.position - attackerPos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = attacker ? attacker.transform.forward : Vector3.forward;

            HitInfo hit = template;
            hit.knockback = dir.normalized * knockbackForce;
            hit.point = buffer[i].ClosestPoint(origin);
            hit.source = attacker;

            if (hp.TakeHit(hit)) landed++;
        }
        return landed;
    }
}
