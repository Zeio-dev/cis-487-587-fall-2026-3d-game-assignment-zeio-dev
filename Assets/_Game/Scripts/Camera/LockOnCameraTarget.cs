using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Keeps a CinemachineTargetGroup containing the player, and adds the locked-on enemy
/// so the top-down camera frames both during lock-on / boss fights.
/// Point your CinemachineCamera's Tracking Target at the Target Group instead of the player.
/// </summary>
public class LockOnCameraTarget : MonoBehaviour
{
    [SerializeField] CinemachineTargetGroup targetGroup;
    [SerializeField] PlayerCombat player;
    [SerializeField] float playerWeight = 2f;   // higher = camera stays closer to the player
    [SerializeField] float targetWeight = 1f;
    [SerializeField] float memberRadius = 1.5f;

    Transform currentTarget;

    void Awake()
    {
        if (!targetGroup) targetGroup = GetComponent<CinemachineTargetGroup>();
        if (!player) player = FindAnyObjectByType<PlayerCombat>();
    }

    void Start()
    {
        if (targetGroup && player && targetGroup.FindMember(player.transform) < 0)
            targetGroup.AddMember(player.transform, playerWeight, memberRadius);
    }

    void OnEnable() { if (player) player.LockTargetChanged += OnLockChanged; }
    void OnDisable() { if (player) player.LockTargetChanged -= OnLockChanged; }

    void OnLockChanged(EnemyAI target)
    {
        if (!targetGroup) return;
        if (currentTarget) targetGroup.RemoveMember(currentTarget);
        currentTarget = target ? target.transform : null;
        if (currentTarget) targetGroup.AddMember(currentTarget, targetWeight, memberRadius);
    }
}
