using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;

public enum CameraMode { Radial, Shoulder, FreeThirdPerson }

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

    // Más lejos para abarcar al jugador (minPlayerRadius es 12.5 y maxPlayerRadius 24)
    [SerializeField] private float cameraRadius = 18.0f;
    [SerializeField] private float cameraHeightOffset = 7.0f;

    [Header("Cinemachine")]
    [SerializeField] private CinemachineBrain cinemachineBrain;
    [SerializeField] private CinemachineCamera camRadial;           // En CM 2.x: CinemachineVirtualCamera
    [SerializeField] private CinemachineCamera camShoulder;
    [SerializeField] private CinemachineCamera camFreeThirdPerson;

    [SerializeField] private int activePriority = 20;
    [SerializeField] private int inactivePriority = 10;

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
        inputActions.Plaza.CameraCycle.performed += OnCameraCyclePerformed;
    }

    private void OnDisable()
    {
        inputActions.Plaza.Move.performed -= OnMovePerformed;
        inputActions.Plaza.Move.canceled -= OnMoveCanceled;
        inputActions.Plaza.CameraCycle.performed -= OnCameraCyclePerformed;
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

        ApplyCameraPriorities();
    }
    #endregion

    #region Update
    private void Update()
    {
        if (greenhouseCenter == null || mainCamera == null) return;

        // -- MOVIMIENTO --
        if (canMove && !isExternalControl)
        {
            Vector2 inputDir = moveInput;
            if (inputDir.magnitude > 1f) inputDir.Normalize();

            Vector3 horizontalMove = Vector3.zero;

            switch (currentCameraMode)
            {
                case CameraMode.FreeThirdPerson:
                {
                    Transform camTransform = (cinemachineBrain != null && cinemachineBrain.OutputCamera != null)
                        ? cinemachineBrain.OutputCamera.transform
                        : Camera.main.transform;

                    Vector3 camForward = camTransform.forward;
                    Vector3 camRight = camTransform.right;
                    camForward.y = 0f;
                    camRight.y = 0f;
                    camForward.Normalize();
                    camRight.Normalize();

                    Vector3 desiredDir = (camForward * inputDir.y) + (camRight * inputDir.x);
                    horizontalMove = desiredDir * maxSpeed * Time.deltaTime;
                    speed = horizontalMove.magnitude;

                    currentTangentialVelocity = 0f;
                    currentRadialVelocity = 0f;
                }
                break;
                case CameraMode.Shoulder:
                {
                    float targetTangentialVel = inputDir.x * maxSpeed;
                    float targetRadialVel = -inputDir.y * maxSpeed; // Igual que en Radial

                    currentTangentialVelocity = Mathf.MoveTowards(currentTangentialVelocity, targetTangentialVel, acceleration * Time.deltaTime);
                    currentRadialVelocity = Mathf.MoveTowards(currentRadialVelocity, targetRadialVel, acceleration * Time.deltaTime);

                    float currentAngularSpeedDeg = (currentTangentialVelocity / currentPlayerRadius) * Mathf.Rad2Deg;

                    currentAngle -= currentAngularSpeedDeg * Time.deltaTime; // Igual que en Radial
                    currentPlayerRadius -= currentRadialVelocity * Time.deltaTime;
                    currentPlayerRadius = Mathf.Clamp(currentPlayerRadius, minPlayerRadius, maxPlayerRadius);

                    float playerRad = currentAngle * Mathf.Deg2Rad;
                    Vector3 targetPosition = new Vector3(
                        greenhouseCenter.position.x + Mathf.Cos(playerRad) * currentPlayerRadius,
                        transform.position.y,
                        greenhouseCenter.position.z + Mathf.Sin(playerRad) * currentPlayerRadius
                    );

                    horizontalMove = targetPosition - transform.position;
                    horizontalMove.y = 0f;
                    speed = horizontalMove.magnitude;
                }
                break;


                case CameraMode.Radial:
                {
                    // Movimiento polar original (A/D orbitan, W/S acercan/alejan respecto al centro)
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

                    horizontalMove = targetPosition - transform.position;
                    horizontalMove.y = 0f;
                    speed = horizontalMove.magnitude;
                }
                break;
            }

            // Rotación hacia la dirección de movimiento
            if (horizontalMove.sqrMagnitude > 0.00001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(horizontalMove.normalized);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
            }

            // Gravedad y aplicación del movimiento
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
            speed = 0f;
        }

        // -- ACTUALIZAR POSICIÓN DE CÁMARAS RADIAL Y SHOULDER --
        if (currentCameraMode == CameraMode.Radial && camRadial != null)
        {
            Vector3 playerOffset = transform.position - greenhouseCenter.position;
            float realPlayerAngleRad = Mathf.Atan2(playerOffset.z, playerOffset.x);
            float cameraRad = realPlayerAngleRad + Mathf.PI;

            Vector3 desiredRadialPos = new Vector3(
                greenhouseCenter.position.x + Mathf.Cos(cameraRad) * cameraRadius,
                transform.position.y + cameraHeightOffset,
                greenhouseCenter.position.z + Mathf.Sin(cameraRad) * cameraRadius
            );
            Vector3 desiredRadialLook = new Vector3(
                greenhouseCenter.position.x,
                transform.position.y + 1.0f,
                greenhouseCenter.position.z
            );

            camRadial.transform.position = desiredRadialPos;
            camRadial.transform.rotation = Quaternion.LookRotation(desiredRadialLook - desiredRadialPos);
        }
        else if (currentCameraMode == CameraMode.Shoulder && camShoulder != null)
        {
            Vector3 toCenter = greenhouseCenter.position - transform.position;
            toCenter.y = 0f;
            Vector3 forwardDir = toCenter.normalized;
            Vector3 rightDir = Vector3.Cross(Vector3.up, forwardDir).normalized;

            Vector3 desiredShoulderPos = transform.position
                                         + (rightDir * shoulderOffset.x)
                                         + (Vector3.up * shoulderOffset.y)
                                         + (forwardDir * shoulderOffset.z);

            Vector3 desiredShoulderLook = transform.position
                                          + (Vector3.up * shoulderLookAtHeight)
                                          + (forwardDir * shoulderLookForwardDist);

            camShoulder.transform.position = desiredShoulderPos;
            camShoulder.transform.rotation = Quaternion.LookRotation(desiredShoulderLook - desiredShoulderPos);
        }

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
    public void SetCameraMode(CameraMode newMode)
    {
        if (cinemachineBrain != null && cinemachineBrain.IsBlending) return;
        if (currentCameraMode == newMode) return;

        currentCameraMode = newMode;
        ApplyCameraPriorities();
    }

    public void CycleCameraMode(int direction)
    {
        int modeCount = System.Enum.GetValues(typeof(CameraMode)).Length;
        int nextIndex = ((int)currentCameraMode + direction + modeCount) % modeCount;
        SetCameraMode((CameraMode)nextIndex);
    }

    private void ApplyCameraPriorities()
    {
        if (camRadial != null)
            camRadial.Priority = (currentCameraMode == CameraMode.Radial) ? activePriority : inactivePriority;

        if (camShoulder != null)
            camShoulder.Priority = (currentCameraMode == CameraMode.Shoulder) ? activePriority : inactivePriority;

        if (camFreeThirdPerson != null)
            camFreeThirdPerson.Priority = (currentCameraMode == CameraMode.FreeThirdPerson) ? activePriority : inactivePriority;
    }


    private void OnCameraCyclePerformed(InputAction.CallbackContext ct)
    {
        if (!canMove || isExternalControl) return;

        // Bloquea el cambio si Cinemachine sigue transicionando
        if (cinemachineBrain != null && cinemachineBrain.IsBlending) return;

        float scrollValue = ct.ReadValue<float>();
        if (Mathf.Abs(scrollValue) < 0.01f) return;

        int direction = scrollValue > 0 ? 1 : -1;
        CycleCameraMode(direction);
    }

    #endregion

    public void Animate()
    {
        float realSpeed = Time.deltaTime > 0 ? speed / Time.deltaTime : 0f;
        animator.SetFloat("Speed", realSpeed);
    }
}
