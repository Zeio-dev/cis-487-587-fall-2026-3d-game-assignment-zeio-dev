using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Console-first input. Actions are built in code so nothing needs to be wired in the editor.
///
///  Gamepad (Xbox / PlayStation)        Keyboard + Mouse
///  Left stick      Move                W A S D (or arrows)
///  X / Square      Attack (hold = Force Strike)   Left mouse (melee, read by Knight Combat)
///  A / Cross       Dodge roll          Left Shift + direction (read by Player Defense)
///  Y / Triangle    Skill 1 (Thunder)    1 (read by Player Abilities)
///  B / Circle      Skill 2 (Fire Bolt)  2 (read by Player Abilities)
///  LB / L1         Skill 3 (Ice Chamber) 3 (read by Player Abilities)
///  RB / R1         Skill 4             4
///  LT / L2         Lock-on toggle      Tab / Right mouse
///  Right stick     Switch lock target  Q / E
///  RT / R2         Dragon shift        R
///  Start/Options   Pause               Escape
///  D-pad Up        Interact            E  (E also = switch target right while locked on)
///
/// Later you can move these into an .inputactions asset for player rebinding;
/// nothing else in the project needs to change because everything reads from this class.
/// </summary>
public class PlayerInputReader : MonoBehaviour
{
    public Vector2 Move { get; private set; }
    public bool AttackHeld => attack != null && attack.IsPressed();

    public event Action AttackPressed;
    public event Action DodgePressed;
    public event Action<int> SkillPressed;     // 0..3
    public event Action LockOnPressed;
    public event Action<int> SwitchTarget;     // -1 left, +1 right
    public event Action DragonPressed;
    public event Action PausePressed;
    public event Action InteractPressed;

    InputAction move, attack, dodge, lockOn, switchTarget, targetLeftKey, targetRightKey, dragon, pause, interact;
    readonly InputAction[] skills = new InputAction[4];
    readonly Action<InputAction.CallbackContext>[] skillHandlers = new Action<InputAction.CallbackContext>[4];
    bool stickFlicked;

    void Awake()
    {
        move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        move.AddBinding("<Gamepad>/leftStick").WithProcessor("stickDeadzone(min=0.2)");
        move.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        move.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");

        attack = Button("Attack", "<Gamepad>/buttonWest", "<Keyboard>/j", "<Mouse>/leftButton");
        dodge = Button("Dodge", "<Gamepad>/buttonSouth", "<Keyboard>/space");
        // keyboard 1 / 2 / 3 are read by Player Abilities (binding them here too would fire each ability twice)
        skills[0] = Button("Skill1", "<Gamepad>/buttonNorth");
        skills[1] = Button("Skill2", "<Gamepad>/buttonEast");
        skills[2] = Button("Skill3", "<Gamepad>/leftShoulder");
        skills[3] = Button("Skill4", "<Gamepad>/rightShoulder", "<Keyboard>/4");
        lockOn = Button("LockOn", "<Gamepad>/leftTrigger", "<Keyboard>/tab", "<Mouse>/rightButton");
        dragon = Button("Dragon", "<Gamepad>/rightTrigger", "<Keyboard>/r");
        pause = Button("Pause", "<Gamepad>/start", "<Keyboard>/escape");
        interact = Button("Interact", "<Gamepad>/dpad/up", "<Keyboard>/e");

        switchTarget = new InputAction("SwitchTarget", InputActionType.Value, expectedControlType: "Vector2");
        switchTarget.AddBinding("<Gamepad>/rightStick");
        targetLeftKey = Button("TargetLeft", "<Keyboard>/q");
        targetRightKey = Button("TargetRight", "<Keyboard>/e");

        for (int i = 0; i < skills.Length; i++)
        {
            int index = i;
            skillHandlers[i] = _ => SkillPressed?.Invoke(index);
        }
    }

    static InputAction Button(string name, params string[] paths)
    {
        var a = new InputAction(name, InputActionType.Button);
        foreach (var p in paths) a.AddBinding(p);
        return a;
    }

    void OnEnable()
    {
        attack.performed += OnAttack;
        dodge.performed += OnDodge;
        lockOn.performed += OnLockOn;
        dragon.performed += OnDragon;
        pause.performed += OnPause;
        interact.performed += OnInteract;
        targetLeftKey.performed += OnTargetLeft;
        targetRightKey.performed += OnTargetRight;
        for (int i = 0; i < skills.Length; i++) skills[i].performed += skillHandlers[i];
        foreach (var a in All()) a.Enable();
    }

    void OnDisable()
    {
        attack.performed -= OnAttack;
        dodge.performed -= OnDodge;
        lockOn.performed -= OnLockOn;
        dragon.performed -= OnDragon;
        pause.performed -= OnPause;
        interact.performed -= OnInteract;
        targetLeftKey.performed -= OnTargetLeft;
        targetRightKey.performed -= OnTargetRight;
        for (int i = 0; i < skills.Length; i++) skills[i].performed -= skillHandlers[i];
        foreach (var a in All()) a.Disable();
    }

    void OnDestroy()
    {
        foreach (var a in All()) a?.Dispose();
    }

    void OnAttack(InputAction.CallbackContext _) => AttackPressed?.Invoke();
    void OnDodge(InputAction.CallbackContext _) => DodgePressed?.Invoke();
    void OnLockOn(InputAction.CallbackContext _) => LockOnPressed?.Invoke();
    void OnDragon(InputAction.CallbackContext _) => DragonPressed?.Invoke();
    void OnPause(InputAction.CallbackContext _) => PausePressed?.Invoke();
    void OnInteract(InputAction.CallbackContext _) => InteractPressed?.Invoke();
    void OnTargetLeft(InputAction.CallbackContext _) => SwitchTarget?.Invoke(-1);
    void OnTargetRight(InputAction.CallbackContext _) => SwitchTarget?.Invoke(1);

    void Update()
    {
        Move = Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f);

        // Right stick "flick" -> one switch event per flick
        float x = switchTarget.ReadValue<Vector2>().x;
        if (!stickFlicked && Mathf.Abs(x) > 0.7f) { stickFlicked = true; SwitchTarget?.Invoke(x > 0 ? 1 : -1); }
        else if (stickFlicked && Mathf.Abs(x) < 0.3f) stickFlicked = false;
    }

    System.Collections.Generic.IEnumerable<InputAction> All()
    {
        yield return move; yield return attack; yield return dodge; yield return lockOn;
        yield return switchTarget; yield return targetLeftKey; yield return targetRightKey; yield return dragon; yield return pause; yield return interact;
        foreach (var s in skills) yield return s;
    }
}
