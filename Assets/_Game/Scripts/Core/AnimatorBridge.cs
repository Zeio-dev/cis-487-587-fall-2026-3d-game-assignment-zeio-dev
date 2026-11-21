using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Thin Animator wrapper that silently ignores parameters your controller doesn't have.
/// Lets the gameplay code work before animations are hooked up (no console spam).
/// </summary>
public class AnimatorBridge
{
    readonly Animator animator;
    readonly HashSet<int> known = new HashSet<int>();

    public AnimatorBridge(Animator animator)
    {
        this.animator = animator;
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (var p in animator.parameters) known.Add(p.nameHash);
    }

    bool Has(string name, out int hash)
    {
        hash = Animator.StringToHash(name);
        return animator != null && known.Contains(hash);
    }

    public void Trigger(string name) { if (!string.IsNullOrEmpty(name) && Has(name, out int h)) animator.SetTrigger(h); }
    public void ResetTrigger(string name) { if (Has(name, out int h)) animator.ResetTrigger(h); }
    public void SetFloat(string name, float v) { if (Has(name, out int h)) animator.SetFloat(h, v, 0.05f, Time.deltaTime); }
    public void SetBool(string name, bool v) { if (Has(name, out int h)) animator.SetBool(h, v); }
    public void SetInt(string name, int v) { if (Has(name, out int h)) animator.SetInteger(h, v); }
}
