using UnityEngine;

public class PlayerCam : MonoBehaviour
{
    [Range(10f, 2500f)] public float sensX = 400f;
    [Range(10f, 2500f)] public float sensY = 400f;

    public Transform orientation;

    float xRotation;
    float yRotation;

    // ---- Sensitivity settings menu (Escape) ----
    const string PrefSensX = "MouseSensX";
    const string PrefSensY = "MouseSensY";
    const float MinSens = 10f;
    const float MaxSens = 2500f;

    bool menuOpen;
    bool linkAxes = true;
    float defaultSensX, defaultSensY;

    private void Start()
    {
        // Inspector values are the defaults; a value saved from the in-game menu overrides them
        defaultSensX = sensX;
        defaultSensY = sensY;
        sensX = PlayerPrefs.GetFloat(PrefSensX, sensX);
        sensY = PlayerPrefs.GetFloat(PrefSensY, sensY);
        linkAxes = Mathf.Approximately(sensX, sensY);

        LockCursor();
    }

    private void Update()
    {
        // With a Pause Menu in the scene, Esc belongs to it (its "Mouse Settings" button opens this window)
        if (PauseMenu.Exists)
        {
            if (PauseMenu.IsPaused) return;
        }
        // Otherwise Escape opens/closes the settings menu (and frees the cursor while it's open)
        else if (Input.GetKeyDown(KeyCode.Escape))
            SetMenuOpen(!menuOpen);
        if (!menuOpen && Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
            LockCursor(); // clicked back into the game after the lock was lost

        // Only look around while the cursor is captured, so moving the mouse
        // over the menu or other windows doesn't spin the camera
        if (menuOpen || Cursor.lockState != CursorLockMode.Locked) return;

        // get mouse input
        float mouseX = Input.GetAxisRaw("Mouse X") * Time.deltaTime * sensX;
        float mouseY = Input.GetAxisRaw("Mouse Y") * Time.deltaTime * sensY;

        yRotation += mouseX;

        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -90f, 90f);

        // rotate cam and orientation
        transform.rotation = Quaternion.Euler(xRotation, yRotation, 0);
        orientation.rotation = Quaternion.Euler(0, yRotation, 0);
    }

    // Switched on (e.g. by Camera Mode Switcher): capture the mouse for looking around
    private void OnEnable()
    {
        menuOpen = false;
        LockCursor();
    }

    // Switched off (e.g. back to the top-down camera): give the cursor back and close the menu
    private void OnDisable()
    {
        menuOpen = false;
        UnlockCursor();
    }

    // Alt-Tab / clicking another window drops the lock; grab it again when the game regains focus
    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus && !menuOpen && enabled && !PauseMenu.IsPaused) LockCursor();
    }

    /// <summary>Is the mouse settings window showing?</summary>
    public bool SettingsOpen => menuOpen;

    /// <summary>Opens / closes the mouse settings window (the Pause Menu's "Mouse Settings" button).</summary>
    public void ShowSettings(bool open) => SetMenuOpen(open);

    private void SetMenuOpen(bool open)
    {
        menuOpen = open;
        if (open)
        {
            UnlockCursor();
        }
        else
        {
            PlayerPrefs.SetFloat(PrefSensX, sensX);
            PlayerPrefs.SetFloat(PrefSensY, sensY);
            PlayerPrefs.Save();
            if (!PauseMenu.IsPaused) LockCursor();   // paused: the cursor stays free for the menu
        }
    }

    private void OnGUI()
    {
        if (!menuOpen) return;

        const float w = 360f, h = 230f;
        var rect = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUILayout.BeginArea(rect, "Settings", GUI.skin.window);

        GUILayout.Space(8);
        linkAxes = GUILayout.Toggle(linkAxes, " Same sensitivity for both axes");
        GUILayout.Space(8);

        if (linkAxes)
        {
            sensX = SensSlider("Mouse Sensitivity", sensX);
            sensY = sensX;
        }
        else
        {
            sensX = SensSlider("Horizontal (X)", sensX);
            sensY = SensSlider("Vertical (Y)", sensY);
        }

        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Reset to Default"))
        {
            sensX = defaultSensX;
            sensY = defaultSensY;
            linkAxes = Mathf.Approximately(sensX, sensY);
        }
        if (GUILayout.Button(PauseMenu.Exists ? "Back" : "Resume (Esc)"))
            SetMenuOpen(false);
        GUILayout.EndHorizontal();

        GUILayout.EndArea();
    }

    // The menu shows sensitivity as 0-100; internally that maps linearly onto MinSens-MaxSens
    static float SensSlider(string label, float sens)
    {
        float percent = Mathf.InverseLerp(MinSens, MaxSens, sens) * 100f;
        GUILayout.Label($"{label}: {Mathf.RoundToInt(percent)}");
        percent = Mathf.Round(GUILayout.HorizontalSlider(percent, 0f, 100f));
        GUILayout.Space(10);
        return Mathf.Lerp(MinSens, MaxSens, percent / 100f);
    }

    private void LockCursor()
    {
        // Locked = cursor pinned to the centre of the game window and hidden;
        // the mouse still reports movement, so the camera keeps turning
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
