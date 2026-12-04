using UnityEngine;

/// <summary>
/// Fixed-angle top-down follow camera. Goes on CameraHolder (with the Camera as its child).
/// The camera never rotates; it just follows the player from the same angle and distance.
/// Also points Orientation along the camera's facing, so W = up the screen, D = right, etc.
/// Runs in the Editor too, so you can tune the framing in the Inspector without pressing Play.
/// </summary>
[ExecuteAlways]
[AddComponentMenu("Camera/Top Down Camera")]
public class TopDownCamera : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("What the camera follows (the Player).")]
    public Transform target;

    [Tooltip("Point on the player the camera looks at, relative to the player's position.")]
    public Vector3 targetOffset = new Vector3(0f, 0.5f, 0f);

    [Header("Angle")]
    [Tooltip("How steeply the camera looks down. 90 = straight down, lower = more from the side.")]
    [Range(10f, 90f)] public float pitch = 50f;

    [Tooltip("Which way the camera faces around the world. 0 = looking along +Z, 45 = diagonal.")]
    [Range(-180f, 180f)] public float yaw = 0f;

    [Tooltip("How far the camera sits from the player.")]
    [Range(0.5f, 60f)] public float distance = 16f;

    [Header("Lens")]
    [Tooltip("Lower = flatter, more 'top-down game' look (use with more Distance).")]
    [Range(1f, 90f)] public float fieldOfView = 35f;

    [Tooltip("The Camera to apply Field Of View to. Left empty = the Camera on a child object.")]
    public Camera cam;

    [Header("Follow")]
    [Tooltip("Seconds to catch up with the player. 0 = locked on exactly, higher = looser and smoother.")]
    [Range(0f, 1f)] public float smoothTime = 0.12f;

    [Header("Movement")]
    [Tooltip("The Player's Orientation object. Its yaw is set to match the camera so controls are screen-relative.")]
    public Transform orientation;

    Vector3 followVelocity;

    private void Reset()
    {
        cam = GetComponentInChildren<Camera>();
        var player = GameObject.Find("Player");
        if (player)
        {
            target = player.transform;
            orientation = player.transform.Find("Orientation");
        }
    }

    private void OnEnable()
    {
        Snap();
    }

    private void LateUpdate()
    {
        if (!target) return;

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 desired = DesiredPosition(rotation);

        // In the Editor (not playing) always snap, so Inspector changes show up immediately
        bool smooth = Application.isPlaying && smoothTime > 0f;
        transform.position = smooth
            ? Vector3.SmoothDamp(transform.position, desired, ref followVelocity, smoothTime)
            : desired;
        transform.rotation = rotation;

        if (orientation) orientation.rotation = Quaternion.Euler(0f, yaw, 0f);

        Camera c = cam ? cam : GetComponentInChildren<Camera>();
        if (c && !c.orthographic) c.fieldOfView = fieldOfView;
    }

    /// <summary>Jump straight to the follow position (no smoothing), e.g. after a teleport/respawn.</summary>
    public void Snap()
    {
        if (!target) return;
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        transform.SetPositionAndRotation(DesiredPosition(rotation), rotation);
        followVelocity = Vector3.zero;
    }

    Vector3 DesiredPosition(Quaternion rotation)
    {
        Vector3 focus = target.position + targetOffset;
        return focus - rotation * Vector3.forward * distance;
    }
}
