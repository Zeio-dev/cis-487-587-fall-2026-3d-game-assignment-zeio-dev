using UnityEngine;

/// <summary>
/// Goes on CameraHolder, which is NOT a child of the Player.
/// Each frame it snaps to CameraPos (a child of the Player), so the camera follows
/// the Rigidbody's position without inheriting its physics jitter or rotation.
/// </summary>
public class MoveCamera : MonoBehaviour
{
    public Transform cameraPosition;

    // LateUpdate runs after the Rigidbody's interpolated position is applied for this frame,
    // so the camera never lags a frame behind the player.
    private void LateUpdate()
    {
        transform.position = cameraPosition.position;
    }
}
