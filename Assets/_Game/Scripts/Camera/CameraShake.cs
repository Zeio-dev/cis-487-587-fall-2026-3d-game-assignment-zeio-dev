using UnityEngine;

/// <summary>
/// Screen shake that works with any camera script (Top Down Camera, Move Camera...): it adds a small offset
/// after the camera has been positioned, and takes it away again before the next frame.
/// Call CameraShake.Shake(strength, seconds) from anywhere; it adds itself to the main camera.
/// Or add it yourself (Add Component > Camera > Camera Shake) to scale every shake with Multiplier.
/// </summary>
[AddComponentMenu("Camera/Camera Shake")]
[DefaultExecutionOrder(1000)]   // LateUpdate after the camera follow scripts
public class CameraShake : MonoBehaviour
{
    [Tooltip("Scales every shake. 0 = shaking off.")]
    [Range(0f, 3f)] public float multiplier = 1f;

    float strength, duration, timeLeft;
    Vector3 applied;

    /// <summary>Shakes the main camera. Strength in metres (0.3 = noticeable, 1 = huge).</summary>
    public static void Shake(float strength, float seconds)
    {
        var cam = Camera.main;
        if (!cam) return;
        var s = cam.GetComponent<CameraShake>();
        if (!s) s = cam.gameObject.AddComponent<CameraShake>();
        s.Add(strength, seconds);
    }

    public void Add(float s, float seconds)
    {
        // keep the stronger of the current and new shake
        if (s * multiplier >= strength * (timeLeft / Mathf.Max(duration, 0.0001f)))
        {
            strength = s * multiplier;
            duration = timeLeft = Mathf.Max(0.01f, seconds);
        }
    }

    private void Update()
    {
        // undo last frame's offset before the camera scripts run
        transform.localPosition -= applied;
        applied = Vector3.zero;
    }

    private void LateUpdate()
    {
        if (timeLeft <= 0f) return;
        timeLeft -= Time.deltaTime;
        float fade = Mathf.Clamp01(timeLeft / duration);
        float t = Time.time * 30f;
        applied = new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, Mathf.PerlinNoise(t, t) - 0.5f)
                  * (2f * strength * fade * fade);
        transform.localPosition += applied;
    }

    private void OnDisable()
    {
        transform.localPosition -= applied;
        applied = Vector3.zero;
    }
}
