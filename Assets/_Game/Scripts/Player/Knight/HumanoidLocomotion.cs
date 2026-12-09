using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Plays real humanoid animations (e.g. the Human Basic Motions pack) on the player model, chosen by how fast
/// the player is actually moving: Idle -> Walk -> Run -> Sprint, and Fall while in the air. Clips blend smoothly
/// and play faster/slower to match the speed so feet don't slide. No Animator Controller needed.
/// Added and filled in by Knight Body when its Custom Model is a humanoid (e.g. HumanM_Model.fbx).
/// The sword/magic attack poses from Knight Rig are layered on top.
/// </summary>
[AddComponentMenu("Player/Humanoid Locomotion")]
public class HumanoidLocomotion : MonoBehaviour
{
    [Tooltip("The model's Animator (humanoid).")]
    public Animator animator;

    [Header("Clips (in-place versions, not [RM])")]
    public AnimationClip idle;
    public AnimationClip walk;
    public AnimationClip run;
    public AnimationClip sprint;
    public AnimationClip fall;
    [Tooltip("Dodge roll (Hero@Roll.fbx, made in Maya). Played by Player Defense when you dodge.")]
    public AnimationClip roll;
    [Tooltip("Healing kneel (Hero@Kneel.fbx, made in Maya). Played while the player holds the Heal key.")]
    public AnimationClip kneel;

    [Header("Speeds (m/s) each clip is made for")]
    [Min(0.1f)] public float walkSpeed = 1.6f;
    [Min(0.1f)] public float runSpeed = 5f;
    [Min(0.1f)] public float sprintSpeed = 8.5f;
    [Tooltip("How quickly the blend follows speed changes.")]
    [Min(1f)] public float blendSharpness = 8f;

    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable[] clips;
    Rigidbody rb;
    PlayerMovement movement;
    float speedSmoothed, air;
    bool built;

    private void Start()
    {
        rb = GetComponentInParent<Rigidbody>();
        movement = GetComponentInParent<PlayerMovement>();
        if (!animator) animator = GetComponentInChildren<Animator>();
#if UNITY_EDITOR
        if (!roll) roll = Clip("Assets/_Game/Player/Animations/Hero@Roll.fbx");   // set up before the roll existed
        if (!kneel) kneel = Clip("Assets/_Game/Player/Animations/Hero@Kneel.fbx");
#endif
        FillMissingClips();
        Build();
    }

    /// <summary>Any empty clip slot is filled from the saved clip set (Resources), so builds always have them.</summary>
    void FillMissingClips()
    {
        var set = HumanoidClipSet.Load();
        if (!set) return;
        if (!idle) idle = set.idle;
        if (!walk) walk = set.walk;
        if (!run) run = set.run;
        if (!sprint) sprint = set.sprint;
        if (!fall) fall = set.fall;
        if (!roll) roll = set.roll;
        if (!kneel) kneel = set.kneel;
    }

    void Build()
    {
        if (!animator || !idle) { Debug.LogWarning("[Humanoid Locomotion] Needs an Animator and at least an Idle clip.", this); return; }
        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        graph = PlayableGraph.Create("Player Locomotion");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var list = new[] { idle, walk ? walk : idle, run ? run : (walk ? walk : idle), sprint ? sprint : (run ? run : idle), fall ? fall : idle,
                           roll ? roll : idle, kneel ? kneel : idle };
        mixer = AnimationMixerPlayable.Create(graph, list.Length);
        clips = new AnimationClipPlayable[list.Length];
        for (int i = 0; i < list.Length; i++)
        {
            clips[i] = AnimationClipPlayable.Create(graph, list[i]);
            clips[i].SetApplyFootIK(true);
            graph.Connect(clips[i], 0, mixer, i);
        }
        mixer.SetInputWeight(0, 1f);
        var output = AnimationPlayableOutput.Create(graph, "Locomotion", animator);
        output.SetSourcePlayable(mixer);
        graph.Play();
        built = true;
    }

    private void Update()
    {
        if (!built) return;
        float dt = Time.deltaTime;
        Vector3 v = rb ? rb.linearVelocity : Vector3.zero;
        float speed = new Vector2(v.x, v.z).magnitude;
        speedSmoothed = Mathf.Lerp(speedSmoothed, speed, 1f - Mathf.Exp(-blendSharpness * dt));
        bool inAir = movement && movement.state == PlayerMovement.MovementState.air && Mathf.Abs(v.y) > 0.5f;
        air = Mathf.MoveTowards(air, inAir ? 1f : 0f, dt * 5f);

        // 1D blend: idle(0) - walk - run - sprint
        float s = speedSmoothed;
        float wIdle = 0f, wWalk = 0f, wRun = 0f, wSprint = 0f;
        if (s <= walkSpeed) { float t = s / walkSpeed; wIdle = 1f - t; wWalk = t; }
        else if (s <= runSpeed) { float t = (s - walkSpeed) / (runSpeed - walkSpeed); wWalk = 1f - t; wRun = t; }
        else { float t = Mathf.Clamp01((s - runSpeed) / (sprintSpeed - runSpeed)); wRun = 1f - t; wSprint = t; }

        // dodge roll: takes over the whole body, fading in fast and out over the last bit
        float rollW = 0f;
        if (rolling)
        {
            float t = (Time.time - rollStart) / rollDuration;
            if (t >= 1f) rolling = false;
            else rollW = Mathf.Min(Mathf.Clamp01(t / 0.08f), Mathf.Clamp01((1f - t) / 0.15f));
        }
        // healing kneel: drops into the pose and holds its last frame until released
        kneelW = Mathf.MoveTowards(kneelW, kneeling && kneel ? 1f : 0f, dt * (kneeling ? 8f : 4f));
        if (kneeling && kneel && clips[6].GetTime() >= kneel.length) { clips[6].SetTime(kneel.length); clips[6].SetSpeed(0); }
        float kw = kneelW * (1f - rollW);
        float rest = (1f - rollW) * (1f - kw);
        float ground = (1f - air) * rest;
        mixer.SetInputWeight(0, wIdle * ground);
        mixer.SetInputWeight(1, wWalk * ground);
        mixer.SetInputWeight(2, wRun * ground);
        mixer.SetInputWeight(3, wSprint * ground);
        mixer.SetInputWeight(4, air * rest);
        mixer.SetInputWeight(5, rollW);
        mixer.SetInputWeight(6, kw);

        // play the moving clips faster/slower so steps match the real speed
        float rate = 1f;
        if (s > 0.2f)
        {
            float clipSpeed = s <= walkSpeed ? walkSpeed : s <= runSpeed ? Mathf.Lerp(walkSpeed, runSpeed, wRun) : Mathf.Lerp(runSpeed, sprintSpeed, wSprint);
            rate = Mathf.Clamp(s / Mathf.Max(clipSpeed, 0.1f), 0.7f, 1.5f);
        }
        for (int i = 1; i <= 3; i++) clips[i].SetSpeed(rate);
    }

    bool rolling;
    float rollStart, rollDuration = 0.5f;

    /// <summary>Can it play a roll? (has the roll clip and is running)</summary>
    public bool HasRoll => built && roll;

    /// <summary>Plays the dodge roll once, stretched/squeezed to last this many seconds.</summary>
    public void PlayRoll(float seconds)
    {
        if (!HasRoll) return;
        rolling = true;
        rollStart = Time.time;
        rollDuration = Mathf.Max(0.1f, seconds);
        clips[5].SetTime(0);
        clips[5].SetSpeed(roll.length / rollDuration);
    }

    bool kneeling;
    float kneelW;

    /// <summary>Can it play the healing kneel?</summary>
    public bool HasKneel => built && kneel;
    public bool Kneeling => kneeling;

    /// <summary>Starts (true) or ends (false) the healing kneel.</summary>
    public void SetKneel(bool on)
    {
        if (!HasKneel || on == kneeling) return;
        kneeling = on;
        if (on) { clips[6].SetTime(0); clips[6].SetSpeed(1); }
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }

#if UNITY_EDITOR
    /// <summary>Fills the clip slots from the Human Basic Motions pack (male or female set).</summary>
    public void FindPackClips(bool female)
    {
        var c = PackClips(female);
        idle = c[0]; walk = c[1]; run = c[2]; sprint = c[3]; fall = c[4]; roll = c[5]; kneel = c[6];
        UnityEditor.EditorUtility.SetDirty(this);
    }

    /// <summary>idle, walk, run, sprint, fall, roll, kneel from the Human Basic Motions pack + the Maya clips.</summary>
    public static AnimationClip[] PackClips(bool female)
    {
        string g = female ? "HumanF" : "HumanM";
        string a = "Assets/Kevin Iglesias/Human Animations/Animations/" + (female ? "Female" : "Male") + "/";
        return new[]
        {
            Clip(a + $"Idles/{g}@Idle01.fbx"),
            Clip(a + $"Movement/Walk/{g}@Walk01_Forward.fbx"),
            Clip(a + $"Movement/Run/{g}@Run01_Forward.fbx"),
            Clip(a + $"Movement/Sprint/{g}@Sprint01_Forward.fbx"),
            Clip(a + $"Movement/Jump/{g}@Fall01.fbx"),
            Clip("Assets/_Game/Player/Animations/Hero@Roll.fbx"),
            Clip("Assets/_Game/Player/Animations/Hero@Kneel.fbx"),
        };
    }

    private void OnValidate()
    {
        if ((!roll || !kneel) && !Application.isPlaying)
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (!this) return;
                bool changed = false;
                if (!roll) { roll = Clip("Assets/_Game/Player/Animations/Hero@Roll.fbx"); changed |= roll != null; }
                if (!kneel) { kneel = Clip("Assets/_Game/Player/Animations/Hero@Kneel.fbx"); changed |= kneel != null; }
                if (changed) UnityEditor.EditorUtility.SetDirty(this);
            };
    }

    static AnimationClip Clip(string path)
    {
        foreach (var o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is AnimationClip c && !c.name.StartsWith("__preview__")) return c;
        Debug.LogWarning("[Humanoid Locomotion] Clip not found: " + path);
        return null;
    }
#endif
}
