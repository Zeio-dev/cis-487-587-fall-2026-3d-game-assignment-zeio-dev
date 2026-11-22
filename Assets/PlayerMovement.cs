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
    [Tooltip("How fast the player moves.")]
    [Range(0f, 50f)] public float moveSpeed = 7f;

    [Tooltip("Multiplies Move Speed into a push force. Higher = snappier acceleration.")]
    [Range(1f, 50f)] public float forceMultiplier = 10f;

    [Header("References")]
    [Tooltip("The Orientation child of the Player; stores the direction you're facing.")]
    public Transform orientation;

    float horizontalInput;
    float verticalInput;

    Vector3 moveDirection;

    Rigidbody rb;

    // Runs when the component is first added in the Editor: fill in what we can automatically
    private void Reset()
    {
        var found = transform.Find("Orientation");
        if (found) orientation = found;
    }

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;
    }

    private void Update()
    {
        MyInput();
    }

    private void FixedUpdate()
    {
        MovePlayer();
    }

    private void MyInput()
    {
        horizontalInput = Input.GetAxisRaw("Horizontal");
        verticalInput = Input.GetAxisRaw("Vertical");
    }

    private void MovePlayer()
    {
        // calculate movement direction
        moveDirection = orientation.forward * verticalInput + orientation.right * horizontalInput;

        rb.AddForce(moveDirection.normalized * moveSpeed * forceMultiplier, ForceMode.Force);
    }
}
