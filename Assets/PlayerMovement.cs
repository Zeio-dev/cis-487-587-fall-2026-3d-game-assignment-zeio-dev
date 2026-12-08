using UnityEngine;

/// <summary>
/// Add to the Player (the object with the Rigidbody) via Add Component > Player Movement.
/// Moves the Rigidbody with forces, relative to the direction the camera is facing.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[AddComponentMenu("Player/Player Movement")]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Top speed while walking (units per second).")]
    [Range(0f, 50f)] public float walkSpeed = 7f;

    [Tooltip("Top speed while holding the Sprint Key on the ground (units per second).")]
    [Range(0f, 50f)] public float sprintSpeed = 10f;

    [Tooltip("Multiplies the current speed into a push force. Higher = snappier acceleration.")]
    [Range(1f, 50f)] public float forceMultiplier = 10f;

    [Tooltip("Slows the player down while on the ground. Higher = stops faster, less sliding.")]
    [Range(0f, 20f)] public float groundDrag = 5f;

    // Current top speed, picked by StateHandler from walkSpeed / sprintSpeed
    float moveSpeed;

    [Header("Jumping")]
    [Tooltip("Upward push when jumping. Higher = jumps higher.")]
    [Range(0f, 30f)] public float jumpForce = 12f;

    [Tooltip("Seconds before you can jump again. Also allows holding the key to keep jumping.")]
    [Range(0f, 2f)] public float jumpCooldown = 0.25f;

    [Tooltip("How much control you have in the air, compared to on the ground (1 = same).")]
    [Range(0f, 1f)] public float airMultiplier = 0.4f;

    bool readyToJump;

    [Header("Flash step (tap Left Shift + a direction)")]
    [Tooltip("How far the flash step dodge goes (metres). Walls cut it short.")]
    [Range(1f, 15f)] public float dodgeDistance = 5f;
    [Tooltip("Seconds the flash step takes. Tiny = it looks instant.")]
    [Range(0.03f, 0.4f)] public float dodgeTime = 0.08f;
    [Tooltip("A Shift press shorter than this is a tap (= flash step). Held longer = sprint.")]
    [Range(0.08f, 0.5f)] public float tapTime = 0.2f;
    [Tooltip("Seconds before you can flash step again.")]
    [Range(0f, 2f)] public float dodgeCooldown = 0.35f;

    [Header("Keybinds")]
    public KeyCode jumpKey = KeyCode.Space;
    [Tooltip("Holding Left Shift while moving also sprints (a quick tap is the flash step). This is an extra sprint key.")]
    public KeyCode sprintKey = KeyCode.LeftControl;

    /// <summary>Set by Player Defense while Shift is held with a direction: sprint.</summary>
    public bool ExternalSprint { get; set; }
    [Tooltip("Movement keys: W forward, S backwards, A left, D right.")]
    public KeyCode upKey = KeyCode.W;
    public KeyCode downKey = KeyCode.S;
    public KeyCode leftKey = KeyCode.A;
    public KeyCode rightKey = KeyCode.D;
    [Tooltip("Second set of movement keys (arrow keys). Set to None to turn off.")]
    public KeyCode altUpKey = KeyCode.UpArrow;
    public KeyCode altDownKey = KeyCode.DownArrow;
    public KeyCode altLeftKey = KeyCode.LeftArrow;
    public KeyCode altRightKey = KeyCode.RightArrow;

    // scenes saved with the old arrow-key layout are switched to WASD once
    [SerializeField, HideInInspector] int controlsVersion;
    const int ControlsVersion = 2;

    void UpgradeControls()
    {
        if (controlsVersion >= ControlsVersion) return;
        controlsVersion = ControlsVersion;
        if (upKey == KeyCode.UpArrow && downKey == KeyCode.DownArrow && leftKey == KeyCode.LeftArrow && rightKey == KeyCode.RightArrow)
        { upKey = KeyCode.W; downKey = KeyCode.S; leftKey = KeyCode.A; rightKey = KeyCode.D; }
    }

    private void OnValidate() => UpgradeControls();

    /// <summary>Is the player standing on the ground?</summary>
    public bool IsGrounded => grounded;

    static bool Key(KeyCode a, KeyCode b) => Input.GetKey(a) || (b != KeyCode.None && Input.GetKey(b));

    /// <summary>The movement keys held right now (x = right, y = forward), each -1/0/1.</summary>
    public Vector2 MoveKeys => new Vector2((Key(rightKey, altRightKey) ? 1f : 0f) - (Key(leftKey, altLeftKey) ? 1f : 0f),
                                           (Key(upKey, altUpKey) ? 1f : 0f) - (Key(downKey, altDownKey) ? 1f : 0f));

    /// <summary>True on the frame any movement key (either set) goes down (for Shift + direction dodges).</summary>
    public bool MoveKeyDown
    {
        get
        {
            foreach (var k in new[] { upKey, downKey, leftKey, rightKey, altUpKey, altDownKey, altLeftKey, altRightKey })
                if (k != KeyCode.None && Input.GetKeyDown(k)) return true;
            return false;
        }
    }

    /// <summary>The movement keys turned into a world direction (relative to the camera's facing), or zero.</summary>
    public Vector3 MoveDirection
    {
        get
        {
            Vector2 k = MoveKeys;
            Transform o = orientation ? orientation : transform;
            Vector3 d = o.forward * k.y + o.right * k.x; d.y = 0f;
            return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.zero;
        }
    }

    [Header("Ground Check")]
    [Tooltip("Height of the player's collider. The ground ray reaches half this + 0.2 below the Player's centre.")]
    public float playerHeight = 2f;

    [Tooltip("Which layers count as ground. Should NOT include the player's own layer.")]
    public LayerMask whatIsGround;

    [Tooltip("Live readout: is the player touching the ground right now?")]
    [SerializeField] bool grounded;

    [Header("References")]
    [Tooltip("The Orientation child of the Player; stores the direction you're facing.")]
    public Transform orientation;

    float horizontalInput;
    float verticalInput;

    Vector3 moveDirection;

    Rigidbody rb;

    [Header("State (live readout)")]
    public MovementState state;
    public enum MovementState
    {
        walking,
        sprinting,
        air
    }

    // Runs when the component is first added (or on right-click > Reset): fill in sensible defaults
    private void Reset()
    {
        var found = transform.Find("Orientation");
        if (found) orientation = found;
        whatIsGround = DefaultGroundMask();
    }

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;

        readyToJump = true;
        UpgradeControls();

        // older scenes saved Sprint on Left Shift, which is now the shield / dodge button
        if (sprintKey == KeyCode.LeftShift) sprintKey = KeyCode.LeftControl;

        if (whatIsGround.value == 0)
        {
            whatIsGround = DefaultGroundMask();
            Debug.LogWarning("[PlayerMovement] 'What Is Ground' was set to Nothing, so the player could never be grounded. " +
                             "Using every layer except 'whatIsPlayer' for now; set it in the Inspector to make this permanent.", this);
        }
    }

    private void Update()
    {
        if (PauseMenu.IsPaused) return;
        // ground check
        grounded = Physics.Raycast(transform.position, Vector3.down, playerHeight * 0.5f + 0.2f, whatIsGround);

        MyInput();
        StateHandler(); // before SpeedControl, so the limit uses this frame's speed
        SpeedControl();

        // handle drag
        rb.linearDamping = grounded ? groundDrag : 0f;
    }

    private void FixedUpdate()
    {
        MovePlayer();
    }

    private void MyInput()
    {
        Vector2 keys = MoveKeys;            // arrow keys
        horizontalInput = keys.x;
        verticalInput = keys.y;

        // when to jump
        if (Input.GetKey(jumpKey) && readyToJump && grounded)
        {
            readyToJump = false;

            Jump();

            Invoke(nameof(ResetJump), jumpCooldown);
        }
    }

    private void MovePlayer()
    {
        // calculate movement direction
        moveDirection = orientation.forward * verticalInput + orientation.right * horizontalInput;

        // on ground
        if (grounded)
            rb.AddForce(moveDirection.normalized * moveSpeed * forceMultiplier, ForceMode.Force);

        // in air
        else
            rb.AddForce(moveDirection.normalized * moveSpeed * forceMultiplier * airMultiplier, ForceMode.Force);
    }

    private void StateHandler()
    {
        // Mode - Sprinting
        if (grounded && (Input.GetKey(sprintKey) || ExternalSprint))
        {
            state = MovementState.sprinting;
            moveSpeed = sprintSpeed;
        }

        // Mode - Walking
        else if (grounded)
        {
            state = MovementState.walking;
            moveSpeed = walkSpeed;
        }

        // Mode - Air (keeps the speed you jumped with)
        else
        {
            state = MovementState.air;
        }
    }

    private void SpeedControl()
    {
        Vector3 flatVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

        // limit velocity if needed (only sideways speed; falling/jumping is untouched)
        if (flatVel.magnitude > moveSpeed)
        {
            Vector3 limitedVel = flatVel.normalized * moveSpeed;
            rb.linearVelocity = new Vector3(limitedVel.x, rb.linearVelocity.y, limitedVel.z);
        }
    }

    private void Jump()
    {
        // reset y velocity, so every jump is the same height even if you were moving up/down
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

        rb.AddForce(transform.up * jumpForce, ForceMode.Impulse);
    }

    private void ResetJump()
    {
        readyToJump = true;
    }

    static LayerMask DefaultGroundMask()
    {
        int playerLayer = LayerMask.NameToLayer("whatIsPlayer");
        return playerLayer >= 0 ? ~(1 << playerLayer) : ~0;
    }
}
