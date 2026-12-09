using UnityEngine;

/// <summary>
/// The player's animation clips (idle, walk, run, sprint, fall, roll, kneel) saved as an asset in a Resources folder,
/// so a built game (e.g. the web version) can find them even when they were never saved on the player in the scene.
/// Made automatically by Tools > Web Build (and when the editor opens); Humanoid Locomotion falls back to it.
/// </summary>
public class HumanoidClipSet : ScriptableObject
{
    public const string ResourcePath = "WebBuild/PlayerClips";

    public AnimationClip idle, walk, run, sprint, fall, roll, kneel;

    static HumanoidClipSet cached;

    /// <summary>The saved clip set, or null if it hasn't been made yet.</summary>
    public static HumanoidClipSet Load()
    {
        if (!cached) cached = Resources.Load<HumanoidClipSet>(ResourcePath);
        return cached;
    }
}
