using UnityEngine;
using UnityEngine.InputSystem;

public class CameraController_CP : MonoBehaviour
{
    [Header("Movimiento")]
    [SerializeField] private float velocidad = 10f;
    [SerializeField, Tooltip("Qué tan rápido alcanza la velocidad máxima.")]
    private float aceleracionMovimiento = 25f;
    [SerializeField, Tooltip("Qué tan rápido frena al soltar las teclas.")]
    private float desaceleracionMovimiento = 30f;
    [SerializeField, Tooltip("Speed multiplier while holding Shift.")]
    private float multiplicadorRapido = 2.5f;
    [SerializeField, Tooltip("Move faster the higher the camera is, so it feels the same at any zoom.")]
    private bool escalarConAltura = true;

    [Header("Giro")]
    [SerializeField, Tooltip("Degrees per second.")]
    private float velocidadGiro = 90f;
    [SerializeField, Tooltip("Aceleración del giro en grados/s².")]
    private float aceleracionGiro = 250f;
    [SerializeField, Tooltip("Frenado del giro en grados/s².")]
    private float desaceleracionGiro = 300f;
    [SerializeField, Tooltip("Height of the ground the camera orbits around.")]
    private float alturaSuelo = 0f;

    [Header("Zoom")]
    [SerializeField] private float pasoZoom = 2f;
    [SerializeField] private float suavizadoZoom = 10f;
    [SerializeField] private float alturaMin = 2f;
    [SerializeField] private float alturaMax = 30f;

    private InputActions inputActions;
    private float alturaInicial;
    private float zoomPendiente;

    // Velocidades actuales para la interpolación
    private Vector3 velocidadActualMovimiento;
    private float velocidadActualGiro;

    private void Awake()
    {
        inputActions = new InputActions();
    }

    private void Start()
    {
        alturaInicial = Mathf.Max(transform.position.y - alturaSuelo, 0.01f);
    }

    private void OnEnable()
    {
        inputActions.GreenHouse.Enable();
    }

    private void OnDisable()
    {
        inputActions.GreenHouse.Disable();
    }

    private void OnDestroy()
    {
        inputActions.Dispose();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        Mover(dt);
        Girar(dt);
        LeerZoom();
        AplicarZoom(dt);
    }

    private void Mover(float dt)
    {
        Vector2 input = inputActions.GreenHouse.Move.ReadValue<Vector2>();

        Vector3 velocidadObjetivo = Vector3.zero;

        if (input != Vector2.zero)
        {
            Vector3 adelante = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (adelante.sqrMagnitude < 0.001f) adelante = Vector3.ProjectOnPlane(transform.up, Vector3.up);
            adelante.Normalize();
            Vector3 derecha = Vector3.Cross(Vector3.up, adelante);

            bool estaCorriendo = inputActions.GreenHouse.Sprint.IsPressed();
            float v = velocidad * (estaCorriendo ? multiplicadorRapido : 1f);

            if (escalarConAltura)
                v *= Mathf.Max(0.2f, (transform.position.y - alturaSuelo) / alturaInicial);

            velocidadObjetivo = (adelante * input.y + derecha * input.x).normalized * v;
        }

        // Usa aceleración cuando hay input y desaceleración al soltar
        float ratio = input != Vector2.zero ? aceleracionMovimiento : desaceleracionMovimiento;
        if (escalarConAltura)
            ratio *= Mathf.Max(0.2f, (transform.position.y - alturaSuelo) / alturaInicial);

        velocidadActualMovimiento = Vector3.MoveTowards(velocidadActualMovimiento, velocidadObjetivo, ratio * dt);

        if (velocidadActualMovimiento.sqrMagnitude > 0.0001f)
        {
            transform.position += velocidadActualMovimiento * dt;
        }
    }

    private void Girar(float dt)
    {
        float giroInput = inputActions.GreenHouse.Rotate.ReadValue<float>();
        float velocidadObjetivoGiro = giroInput * velocidadGiro;

        // Usa aceleración cuando pulsas Q/E y desaceleración cuando sueltas
        float ratio = Mathf.Abs(giroInput) > 0.01f ? aceleracionGiro : desaceleracionGiro;
        velocidadActualGiro = Mathf.MoveTowards(velocidadActualGiro, velocidadObjetivoGiro, ratio * dt);

        if (Mathf.Abs(velocidadActualGiro) > 0.01f)
        {
            transform.RotateAround(PuntoPivote(), Vector3.up, velocidadActualGiro * dt);
        }
    }

    private Vector3 PuntoPivote()
    {
        var suelo = new Plane(Vector3.up, new Vector3(0f, alturaSuelo, 0f));
        var rayo = new Ray(transform.position, transform.forward);
        return suelo.Raycast(rayo, out float d) ? rayo.GetPoint(d) : transform.position;
    }

    private void LeerZoom()
    {
        float scroll = 0f;
        var zoomAction = inputActions.GreenHouse.Zoom;

        if (zoomAction.expectedControlType == "Vector2")
            scroll = zoomAction.ReadValue<Vector2>().y;
        else
            scroll = zoomAction.ReadValue<float>();

        if (Mathf.Abs(scroll) > 0.01f) zoomPendiente += Mathf.Sign(scroll) * pasoZoom;
    }

    private void AplicarZoom(float dt)
    {
        if (Mathf.Abs(zoomPendiente) < 0.001f) { zoomPendiente = 0f; return; }

        float paso = zoomPendiente * (1f - Mathf.Exp(-suavizadoZoom * dt));
        zoomPendiente -= paso;

        Vector3 destino = transform.position + transform.forward * paso;
        float altura = destino.y - alturaSuelo;

        if (altura < alturaMin || altura > alturaMax)
        {
            float yObjetivo = alturaSuelo + Mathf.Clamp(altura, alturaMin, alturaMax);
            if (Mathf.Abs(transform.forward.y) > 0.001f)
                destino = transform.position + transform.forward * ((yObjetivo - transform.position.y) / transform.forward.y);
            zoomPendiente = 0f;
        }

        transform.position = destino;
    }
}
