using AI.Core;
using UnityEngine;

public class MalaHierbaEnfermera : AIAgent
{
    #region Campos

    [Header("Enfermería")]
    [SerializeField] private Nursery nursery;

    [SerializeField, Tooltip("Posición de recepción donde espera a los pacientes.")]
    private Transform puntoRecepcion;

    [SerializeField, Tooltip("Puntos de salud que recupera el paciente por segundo.")]
    private float velocidadCuracion = 10f;

    [SerializeField, Tooltip("Distancia a partir de la cual una camilla puntúa 0.")]
    private float distanciaMaxCamilla = 20f;

    private Vector3 _posicionRecepcion;

    #endregion

    #region Propiedades

    public Nursery NurseryAsignada => nursery;
    public Plant PacienteActual { get; private set; }
    public Bed CamillaActual { get; private set; }

    #endregion

    #region Ciclo de vida

    protected override void Awake()
    {
        base.Awake();

        // Primero busca la Pharmacy en su padre (porque se instancia como hija de la Nursery)
        if (nursery == null)
            nursery = GetComponentInParent<Nursery>();

        if (nursery == null)
            nursery = FindAnyObjectByType<Nursery>();

        _posicionRecepcion = puntoRecepcion != null ? puntoRecepcion.position : transform.position;
    }

    protected override void BuildStateMachine(StateMachine fsm)
    {
        // ---------- Percepciones (Pull) — tabla de percepciones ----------
        var llegaPaciente = new Perception("LlegaPaciente", () => nursery != null && nursery.clients.Count >= 1);
        var camillaDisponible = new Perception("CamillaDisponible", () => nursery != null && nursery.emptyBeds.Count >= 1);
        var curacionCompletada = new Perception("CuracionCompletada", () => PacienteActual == null || PacienteActual.EstaCurada);

        // ---------- Percepciones internas (controlan el flujo dentro de "Atender") ----------
        var pacienteEnCamilla = new Perception("PacienteEnCamilla", () => PacienteActual != null && HasArrived);
        var atencionFallida = new Perception("AtencionFallida", () => PacienteActual == null);

        // ---------- Estados ----------
        var esperar = new EsperarClientesState(this);
        var atender = new AtenderPacienteState(this);
        var curar = new CurarState(this);

        // ---------- Transiciones (el orden es la prioridad) ----------
        fsm.AddTransition(esperar, atender, llegaPaciente.And(camillaDisponible));
        fsm.AddTransition(atender, esperar, atencionFallida);
        fsm.AddTransition(atender, curar, pacienteEnCamilla);
        fsm.AddTransition(curar, esperar, curacionCompletada);

        fsm.SetInitialState(esperar);
    }

    #endregion

    #region Acciones

    public void IrARecepcion() => MoveTo(_posicionRecepcion);

    public void AsignarRecepcion(Transform punto)
    {
        if (punto == null) return;
        puntoRecepcion = punto;
        _posicionRecepcion = punto.position;
    }

    public void AsignarFarmacia(Nursery targetNursery, Transform punto = null)
    {
        nursery = targetNursery;
        if (punto != null)
            AsignarRecepcion(punto);
    }

    public bool AtenderPaciente()
    {
        if (nursery == null || nursery.clients.Count == 0 || nursery.emptyBeds.Count == 0)
            return false;

        if (!UtilitySelector.TrySelectBest(nursery.emptyBeds, PuntuarCamilla, out Bed camilla))
            return false;

        PacienteActual = nursery.clients.Dequeue();
        CamillaActual = camilla;
        nursery.emptyBeds.Remove(camilla);

        PacienteActual.AsignarCamilla(camilla);
        MoveTo(camilla.PuntoEnfermera);
        return true;
    }

    public void CurarPaso()
    {
        if (PacienteActual == null) return;

        if (animator != null)
            animator.SetBool("Interacting", true);

        PacienteActual.Curar(velocidadCuracion * Time.deltaTime);
    }

    public void FinalizarAtencion()
    {
        if (nursery != null && CamillaActual != null && !nursery.emptyBeds.Contains(CamillaActual))
            nursery.emptyBeds.Add(CamillaActual);

        if (PacienteActual != null)
            PacienteActual.DarAlta();

        if (animator != null)
            animator.SetBool("Interacting", false);

        PacienteActual = null;
        CamillaActual = null;
    }

    #endregion

    #region Utilidades

    private float PuntuarCamilla(Bed camilla)
    {
        float distancia = Vector3.Distance(transform.position, camilla.transform.position);
        return UtilityCurves.Inverse(distancia, 0f, distanciaMaxCamilla);
    }

    #endregion
}