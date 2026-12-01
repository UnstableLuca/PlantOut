using UnityEngine;
using UnityEngine.InputSystem;

public enum CameraMode { Radial, Shoulder }

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    #region Variables
    [Header("Referencias")]
    [SerializeField] private Transform greenhouseCenter;
    [SerializeField] private Transform mainCamera;

    [Header("Configuración de la Cámara")]
    [SerializeField] private CameraMode currentCameraMode = CameraMode.Shoulder;
    [SerializeField] private float cameraTransitionSpeed = 8.0f;

    [SerializeField] private Vector3 shoulderOffset = new Vector3(0.75f, 1.8f, -3.2f);
    [SerializeField] private float shoulderLookAtHeight = 1.5f;
    [SerializeField] private float shoulderLookForwardDist = 5.0f;

    [SerializeField] private float cameraRadius = 10.0f;
    [SerializeField] private float cameraHeightOffset = 5.0f;

    [Header("Movimiento del Jugador")]
    [SerializeField] private float maxSpeed = 8.0f;
    [SerializeField] private float acceleration = 25.0f;
    [SerializeField] private float rotationSpeed = 12.0f;
    [SerializeField] private float minPlayerRadius = 12.5f;
    [SerializeField] private float maxPlayerRadius = 24.0f;

    [Header("Físicas y gravedad")]
    [SerializeField] private float gravity = -9.8f;
    private Vector3 verticalVelocity;

    private CharacterController controller;
    private InputActions inputActions;
    private Vector2 moveInput;

    private float currentAngle = 0.0f;
    private float currentPlayerRadius = 16.0f;

    private float currentTangentialVelocity = 0.0f;
    private float currentRadialVelocity = 0.0f;

    private bool isExternalControl = false;
    private bool canMove = true;

    private Animator animator;
    private float speed = 0.0f;
    #endregion

    #region Inputs
    private void OnEnable()
    {
        inputActions.Plaza.Enable();
        inputActions.Plaza.Move.performed += OnMovePerformed;
        inputActions.Plaza.Move.canceled += OnMoveCanceled;
    }

    private void OnDisable()
    {
        inputActions.Plaza.Move.performed -= OnMovePerformed;
        inputActions.Plaza.Move.canceled -= OnMoveCanceled;
        inputActions.Plaza.Disable();
    }

    private void OnMovePerformed(InputAction.CallbackContext ct)
    {
        moveInput = ct.ReadValue<Vector2>();
    }

    private void OnMoveCanceled(InputAction.CallbackContext ct)
    {
        moveInput = Vector2.zero;
    }
    #endregion

    #region Start
    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        inputActions = new InputActions();
        animator = GetComponent<Animator>();
    }

    private void Start()
    {
        if (greenhouseCenter == null || mainCamera == null) return;

        Vector3 offset = transform.position - greenhouseCenter.position;
        currentPlayerRadius = Mathf.Clamp(new Vector2(offset.x, offset.z).magnitude, minPlayerRadius, maxPlayerRadius);
        currentAngle = Mathf.Atan2(offset.z, offset.x) * Mathf.Rad2Deg;
    }
    #endregion

    #region Update
    private void Update()
    {
        if (greenhouseCenter == null || mainCamera == null) return;

        // -- MOVIMIENTO --
        if (canMove && !isExternalControl)
        {
            Vector2 inputDir = canMove ? moveInput : Vector2.zero;

            if (inputDir.magnitude > 1f) inputDir.Normalize();

            float targetTangentialVel = inputDir.x * maxSpeed;
            float targetRadialVel = -inputDir.y * maxSpeed;

            currentTangentialVelocity = Mathf.MoveTowards(currentTangentialVelocity, targetTangentialVel, acceleration * Time.deltaTime);
            currentRadialVelocity = Mathf.MoveTowards(currentRadialVelocity, targetRadialVel, acceleration * Time.deltaTime);

            float currentAngularSpeedDeg = (currentTangentialVelocity / currentPlayerRadius) * Mathf.Rad2Deg;

            currentAngle -= currentAngularSpeedDeg * Time.deltaTime;
            currentPlayerRadius -= currentRadialVelocity * Time.deltaTime;
            currentPlayerRadius = Mathf.Clamp(currentPlayerRadius, minPlayerRadius, maxPlayerRadius);

            float playerRad = currentAngle * Mathf.Deg2Rad;

            Vector3 targetPosition = new Vector3(
                greenhouseCenter.position.x + Mathf.Cos(playerRad) * currentPlayerRadius,
                transform.position.y,
                greenhouseCenter.position.z + Mathf.Sin(playerRad) * currentPlayerRadius
            );

            Vector3 horizontalMove = targetPosition - transform.position;
            horizontalMove.y = 0f; // Aseguramos que sea puramente horizontal
            speed = horizontalMove.magnitude;

            // Rotación hacia la dirección de movimiento
            if (horizontalMove.sqrMagnitude > 0.00001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(horizontalMove.normalized);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
            }

            if (controller.isGrounded && verticalVelocity.y < 0)
            {
                verticalVelocity.y = -2.0f;
            }
            verticalVelocity.y += gravity * Time.deltaTime;

            Vector3 finalMotion = horizontalMove + (verticalVelocity * Time.deltaTime);
            controller.Move(finalMotion);

            RecalculatePolarFromPosition();
        }
        else
        {
            speed = 0f; // Si no puede moverse, aseguramos que la animación vuelva a Idle
        }

        // -- CAMARA --
        Vector3 desiredCameraPos;
        Vector3 desiredLookTarget;

        if (currentCameraMode == CameraMode.Radial)
        {
            Vector3 playerOffset = transform.position - greenhouseCenter.position;
            float realPlayerAngleRad = Mathf.Atan2(playerOffset.z, playerOffset.x);
            float cameraRad = realPlayerAngleRad + Mathf.PI;

            desiredCameraPos = new Vector3(
                greenhouseCenter.position.x + Mathf.Cos(cameraRad) * cameraRadius,
                transform.position.y + cameraHeightOffset,
                greenhouseCenter.position.z + Mathf.Sin(cameraRad) * cameraRadius
            );
            desiredLookTarget = new Vector3(greenhouseCenter.position.x, transform.position.y + 1.0f, greenhouseCenter.position.z);
        }
        else
        {
            Vector3 toCenter = greenhouseCenter.position - transform.position;
            toCenter.y = 0f;
            Vector3 forwardDir = toCenter.normalized;
            Vector3 rightDir = Vector3.Cross(Vector3.up, forwardDir).normalized;

            desiredCameraPos = transform.position
                             + (rightDir * shoulderOffset.x)
                             + (Vector3.up * shoulderOffset.y)
                             + (forwardDir * shoulderOffset.z);

            desiredLookTarget = transform.position
                              + (Vector3.up * shoulderLookAtHeight)
                              + (forwardDir * shoulderLookForwardDist);
        }

        mainCamera.position = Vector3.Lerp(mainCamera.position, desiredCameraPos, cameraTransitionSpeed * Time.deltaTime);
        Quaternion targetRot = Quaternion.LookRotation(desiredLookTarget - mainCamera.position);
        mainCamera.rotation = Quaternion.Slerp(mainCamera.rotation, targetRot, cameraTransitionSpeed * Time.deltaTime);

        // Animate
        Animate();
    }
    #endregion

    #region Utils
    private void RecalculatePolarFromPosition()
    {
        Vector3 offset = transform.position - greenhouseCenter.position;
        currentPlayerRadius = Mathf.Clamp(new Vector2(offset.x, offset.z).magnitude, minPlayerRadius, maxPlayerRadius);
        currentAngle = Mathf.Atan2(offset.z, offset.x) * Mathf.Rad2Deg;
    }

    public void SetExternalPosition(Vector3 newPos)
    {
        controller.enabled = false;
        transform.position = newPos;
        controller.enabled = true;

        RecalculatePolarFromPosition();
    }

    public void DisableMovement()
    {
        canMove = false;
        isExternalControl = true;
        moveInput = Vector2.zero;
        currentTangentialVelocity = 0f;
        currentRadialVelocity = 0f;
    }

    public void EnableMovement()
    {
        canMove = true;
        isExternalControl = false;

        RecalculatePolarFromPosition();
    }

    public void SetControlActive(bool active)
    {
        canMove = active;

        if (!active)
        {
            moveInput = Vector2.zero;
            currentTangentialVelocity = 0f;
            currentRadialVelocity = 0f;
        }
    }
    #endregion

    #region Camera
    public void SetCameraMode(CameraMode newMode) => currentCameraMode = newMode;

    public void ToggleCameraMode() => currentCameraMode = (currentCameraMode == CameraMode.Radial)
        ? CameraMode.Shoulder
        : CameraMode.Radial;
    #endregion

    public void Animate()
    {
        float realSpeed = Time.deltaTime > 0 ? speed / Time.deltaTime : 0f;
        animator.SetFloat("Speed", realSpeed);
    }
}