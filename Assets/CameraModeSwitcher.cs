using UnityEngine;

/// <summary>
/// Goes on CameraHolder. One switch between the two camera styles:
///   Mouse Look OFF -> fixed top-down follow camera (TopDownCamera), cursor free
///   Mouse Look ON  -> first-person mouse look (PlayerCam + MoveCamera), cursor locked
/// Toggle it with the checkbox in the Inspector, or with the Toggle Key while playing.
/// </summary>
[RequireComponent(typeof(TopDownCamera))]
[AddComponentMenu("Camera/Camera Mode Switcher")]
public class CameraModeSwitcher : MonoBehaviour
{
    [Tooltip("OFF = the camera holds a fixed top-down angle and the mouse doesn't move it.\nON = first-person mouse look.")]
    public bool mouseLook = false;

    [Tooltip("Key that flips Mouse Look on/off while playing. Set to None to disable.")]
    public KeyCode toggleKey = KeyCode.V;

    private void Start()
    {
        Apply();
    }

    private void Update()
    {
        if (toggleKey != KeyCode.None && !PauseMenu.IsPaused && Input.GetKeyDown(toggleKey))
        {
            mouseLook = !mouseLook;
            Apply();
        }
    }

#if UNITY_EDITOR
    // Ticking the box in the Inspector applies straight away (deferred: Unity doesn't allow
    // enabling/disabling components from inside OnValidate itself)
    private void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall += () => { if (this) Apply(); };
    }
#endif

    public void Apply()
    {
        var topDown = GetComponent<TopDownCamera>();
        var follow = GetComponent<MoveCamera>();
        var look = GetComponentInChildren<PlayerCam>(true);

        if (!mouseLook)
        {
            // Undo any first-person tilt left on the camera; the holder does all the aiming now
            Camera cam = GetComponentInChildren<Camera>(true);
            if (cam) cam.transform.localRotation = Quaternion.identity;
        }

        if (look) look.enabled = mouseLook;
        if (follow) follow.enabled = mouseLook;
        if (topDown)
        {
            topDown.enabled = !mouseLook;
            if (!mouseLook) topDown.Snap();
        }

#if UNITY_EDITOR
        // Make sure the Editor saves these changes with the scene
        if (!Application.isPlaying)
        {
            if (look) { UnityEditor.EditorUtility.SetDirty(look); UnityEditor.EditorUtility.SetDirty(look.transform); }
            if (follow) UnityEditor.EditorUtility.SetDirty(follow);
            if (topDown) UnityEditor.EditorUtility.SetDirty(topDown);
            UnityEditor.EditorUtility.SetDirty(transform);
        }
#endif
    }
}
