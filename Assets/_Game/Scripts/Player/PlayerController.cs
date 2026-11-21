using System;
using UnityEngine;

/// <summary>
/// Movement + physics for the player. Uses a CharacterController (kinematic capsule):
///  - collides with walls/enemies via CharacterController.Move (slides along walls, climbs steps/slopes)
///  - is never shoved around by physics objects (exactly what you want in an action game)
/// PlayerCombat drives attacks through BeginAction / Lunge / EndAction.
/// </summary>
[RequireComponent(typeof(CharacterController), typeof(PlayerInputReader), typeof(Health))]
public class PlayerController : MonoBehaviour
{
    public enum State { Free, Action, Dodging, HitStun, Dead }

    [Header("Movement")]
    [SerializeField] float moveSpeed = 6f;
    [SerializeField] float acceleration = 60f;          // high = snappy, console-feel
    [SerializeField] float turnSpeed = 1080f;           // degrees / second
    [SerializeField] float gravity = -30f;

    [Header("Dodge roll")]
    [SerializeField] float dodgeDistance = 4.5f;
    [SerializeField] float dodgeDuration = 0.35f;
    [SerializeField] float iFrameDuration = 0.3f;       // invulnerable for this long from roll start
    [SerializeField] float dodgeCooldown = 0.15f;

    [Header("Getting hit")]
    [SerializeField] float hitStunDuration = 0.3f;
    [SerializeField] float mercyInvulnerability = 0.5f; // after a hit, so enemies can't juggle you
    [SerializeField] float knockbackDecay = 12f;

    [Header("References")]
    [Tooltip("Camera used to make stick input camera-relative. Defaults to Camera.main.")]
    [SerializeField] Transform cameraTransform;

    public State CurrentState { get; private set; } = State.Free;
    public bool CanAct => CurrentState == State.Free;
    public bool SuperArmor { get; set; }                 // set by skills: no flinch when hit
    public Vector3 MoveInputWorld { get; private set; }  // camera-relative stick direction (0..1 length)

    /// <summary>Raised when an action (attack/skill) is cancelled by dodge, hitstun or death.</summary>
    public event Action ActionInterrupted;

    CharacterController cc;
    PlayerInputReader input;
    Health health;
    AnimatorBridge anim;

    Vector3 planarVelocity;
    Vector3 externalVelocity;   // knockback
    float verticalVelocity;
    float stateTimer;
    float nextDodgeTime;
    Vector3 dodgeDir;
    Vector3 lungeVelocity;
    float lungeTimer;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        input = GetComponent<PlayerInputReader>();
        health = GetComponent<Health>();
        anim = new AnimatorBridge(GetComponentInChildren<Animator>());
        if (!cameraTransform && Camera.main) cameraTransform = Camera.main.transform;
    }

    void OnEnable()
    {
        input.DodgePressed += TryDodge;
        health.Damaged += OnDamaged;
        health.Died += OnDied;
    }

    void OnDisable()
    {
        input.DodgePressed -= TryDodge;
        health.Damaged -= OnDamaged;
        health.Died -= OnDied;
    }

    void Update()
    {
        MoveInputWorld = CameraRelative(input.Move);
        float dt = Time.deltaTime;

        switch (CurrentState)
        {
            case State.Free:
                Vector3 target = MoveInputWorld * moveSpeed;
                planarVelocity = Vector3.MoveTowards(planarVelocity, target, acceleration * dt);
                if (MoveInputWorld.sqrMagnitude > 0.01f) FaceDirection(MoveInputWorld, false);
                break;

            case State.Action:
                // Only move if the current attack asked for a lunge
                planarVelocity = lungeTimer > 0f ? lungeVelocity : Vector3.zero;
                lungeTimer -= dt;
                break;

            case State.Dodging:
                planarVelocity = dodgeDir * (dodgeDistance / dodgeDuration);
                stateTimer -= dt;
                if (stateTimer <= 0f) { CurrentState = State.Free; planarVelocity = dodgeDir * moveSpeed * 0.5f; }
                break;

            case State.HitStun:
                planarVelocity = Vector3.zero;
                stateTimer -= dt;
                if (stateTimer <= 0f) CurrentState = State.Free;
                break;

            case State.Dead:
                planarVelocity = Vector3.zero;
                break;
        }

        // Gravity: keep a small downward push while grounded so isGrounded stays reliable on slopes
        if (cc.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        else verticalVelocity += gravity * dt;

        externalVelocity = Vector3.MoveTowards(externalVelocity, Vector3.zero, knockbackDecay * dt);

        if (cc.enabled)
            cc.Move((planarVelocity + externalVelocity + Vector3.up * verticalVelocity) * dt);

        anim.SetFloat("Speed", CurrentState == State.Free ? planarVelocity.magnitude / moveSpeed : 0f);
    }

    Vector3 CameraRelative(Vector2 stick)
    {
        if (stick.sqrMagnitude < 0.0001f) return Vector3.zero;
        // Flatten the camera's axes so a tilted top-down camera still gives ground-plane movement
        Vector3 fwd = cameraTransform ? cameraTransform.forward : Vector3.forward;
        Vector3 right = cameraTransform ? cameraTransform.right : Vector3.right;
        fwd.y = 0f; right.y = 0f;
        fwd.Normalize(); right.Normalize();
        return Vector3.ClampMagnitude(fwd * stick.y + right * stick.x, 1f);
    }

    public void FaceDirection(Vector3 dir, bool instant)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        Quaternion look = Quaternion.LookRotation(dir);
        transform.rotation = instant ? look
            : Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
    }

    // ---------- API for PlayerCombat ----------

    public void BeginAction()
    {
        CurrentState = State.Action;
        planarVelocity = Vector3.zero;
        lungeTimer = 0f;
    }

    public void Lunge(Vector3 direction, float distance, float duration)
    {
        direction.y = 0f;
        if (duration <= 0f || distance <= 0f) return;
        lungeVelocity = direction.normalized * (distance / duration);
        lungeTimer = duration;
    }

    public void EndAction()
    {
        if (CurrentState == State.Action) CurrentState = State.Free;
        SuperArmor = false;
    }

    // ---------- Dodge ----------

    void TryDodge()
    {
        // Dodge can cancel attacks (Free or Action), but not hitstun/death
        if (CurrentState != State.Free && CurrentState != State.Action) return;
        if (Time.time < nextDodgeTime) return;

        if (CurrentState == State.Action) ActionInterrupted?.Invoke();
        SuperArmor = false;

        dodgeDir = MoveInputWorld.sqrMagnitude > 0.01f ? MoveInputWorld.normalized : -transform.forward; // backstep
        if (MoveInputWorld.sqrMagnitude > 0.01f) FaceDirection(dodgeDir, true);

        CurrentState = State.Dodging;
        stateTimer = dodgeDuration;
        nextDodgeTime = Time.time + dodgeDuration + dodgeCooldown;
        health.GrantInvulnerability(iFrameDuration);
        anim.Trigger("Dodge");
    }

    // ---------- Damage reactions ----------

    void OnDamaged(HitInfo hit)
    {
        externalVelocity = hit.knockback;
        health.GrantInvulnerability(mercyInvulnerability);

        if (SuperArmor || health.IsDead) return;
        if (CurrentState == State.Action) ActionInterrupted?.Invoke();
        CurrentState = State.HitStun;
        stateTimer = hitStunDuration;
        anim.Trigger("Hit");
    }

    void OnDied(Health _)
    {
        if (CurrentState == State.Action) ActionInterrupted?.Invoke();
        CurrentState = State.Dead;
        anim.Trigger("Die");
    }
}
