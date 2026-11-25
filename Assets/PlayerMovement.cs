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

    [Header("Keybinds")]
    public KeyCode jumpKey = KeyCode.Space;
    public KeyCode sprintKey = KeyCode.LeftShift;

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

        if (whatIsGround.value == 0)
        {
            whatIsGround = DefaultGroundMask();
            Debug.LogWarning("[PlayerMovement] 'What Is Ground' was set to Nothing, so the player could never be grounded. " +
                             "Using every layer except 'whatIsPlayer' for now; set it in the Inspector to make this permanent.", this);
        }
    }

    private void Update()
    {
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
        horizontalInput = Input.GetAxisRaw("Horizontal");
        verticalInput = Input.GetAxisRaw("Vertical");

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
        if (grounded && Input.GetKey(sprintKey))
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
