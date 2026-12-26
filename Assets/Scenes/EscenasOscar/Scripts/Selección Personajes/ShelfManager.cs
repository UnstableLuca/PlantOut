using System.Collections;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class ShelfManager : MonoBehaviour
{
    [System.Serializable]
    public struct ShelfSlotData
    {
        public Transform slotTransform;     // Posición de la balda en la estantería
        public PlantData3D plantData;       // Datos y prefab de la planta/saco específico para esta balda
    }

    [Header("Estantería (Balda a Balda)")]
    public ShelfSlotData[] shelfSlotsData;  // Array que vincula cada balda con su planta específica
    private int currentIndex = 0;

    [Header("Punto de Inspección")]
    public Transform spawnPoint3D;

    private GameObject[] bagInstances;
    private SeedBag3D[] bagControllers;
    private PlantData3D[] plants;           // Extraído automáticamente de los slots para mantener la compatibilidad

    [Header("Movimiento y Escala")]
    public float transitionSpeed = 8f;
    public Vector3 shelfScale = Vector3.one;
    public Vector3 activeCenterScale = new Vector3(2.9887f, 2.9887f, 2.9887f);

    [Header("Rotación con Ratón")]
    public float rotationSpeed = 0.4f;

    [Header("PAPEL Y UI JUGADOR 1")]
    public Button botonConfirmarJ1;
    public GameObject objetoPapelJugador1;
    public TextMeshProUGUI txtPlantNameJ1;
    public TextMeshProUGUI txtDescriptionJ1;
    public TextMeshProUGUI txtCombosJ1;

    [Header("PAPEL Y UI JUGADOR 2")]
    public GameObject objetoPapelJugador2;
    public Animator animatorPapel2;
    public TextMeshProUGUI txtPlantNameJ2;
    public TextMeshProUGUI txtDescriptionJ2;
    public TextMeshProUGUI txtCombosJ2;

    [Header("DESCARTE")]
    public Transform puntoDescarte;

    [Header("PANTALLA VERSUS")]
    public CinemachineCamera vcamBalda;
    public CinemachineCamera vcamMesa;
    public GameObject panelPantallaVS;
    public Animator animatorPantallaVS;
    public float tiempoBlendCamara = 1.5f;

    [Header("VS Jugador 1")]
    public TextMeshProUGUI txtNameVS1;
    public TextMeshProUGUI txtDescVS1;
    public TextMeshProUGUI txtCombosVS1;
    public TextMeshProUGUI txtStatsVS1;

    [Header("VS Jugador 2")]
    public TextMeshProUGUI txtNameVS2;
    public TextMeshProUGUI txtDescVS2;
    public TextMeshProUGUI txtCombosVS2;
    public TextMeshProUGUI txtStatsVS2;

    [Header("Botones Mando")]
    public Button botonConfirmarJ2;
    public Button botonVolverJ2;
    public Button botonJugarVS;

    [Header("Combate")]
    public string nombreEscenaCombate = "cocos";
    [Header("Plantas disponibles")]
    [Tooltip("true: al moverse por la estantería se saltan las plantas no terminadas. false: se ven pero no se pueden confirmar")]
    public bool saltarNoDisponibles = true;
    [Tooltip("Texto de la descripción en las plantas bloqueadas (solo si no se saltan)")]
    public string textoBloqueada = "Próximamente";
    [Tooltip("UI de candado que se enseña al mirar una planta bloqueada")]
    public GameObject candadoUI;

    [Header("Audio / SFX")]
    public SoundVariation sfxAbrirEstanteria;   // Al abrir el cajón / iniciar
    public SoundVariation sfxCambiarBolsa;      // NextPlant / PreviousPlant
    public SoundVariation sfxConfirmar;         // Confirmar J1 / J2
    public SoundVariation sfxVolver;            // Regresar a J1 / Salir
    public SoundVariation sfxCandado;           // Al pasar o intentar elegir una planta bloqueada
    public SoundVariation sfxPantallaVS;        // Impacto cuando aparece el VS
    public SoundVariation sfxIniciarCombate;    // Al pulsar Jugar en la pantalla VS


    private int turnoJugador = 1;
    private int seleccionJugador1 = -1;
    private int seleccionJugador2 = -1;
    private bool estaDescartando = false;
    private bool enPantallaVS = false;
    private bool enTransicion = false;

    private bool sistemaIniciado = false;

    [Header("Visor Combos")]
    public GameObject prefabIconoBoton;

    [Header("Contenedores de Combos en la UI")]
    public Transform contenedorCombosJ1;
    public Transform contenedorCombosJ2;
    public Transform contenedorCombosVS1;
    public Transform contenedorCombosVS2;

    [Header("DEV MANDO ROPITA")]
    public bool forzarModoMando = false;
    private bool estadoMandoAnterior = false;

    [Header("ANIMATOR DEL CAJÓN / MUEBLE")]
    public Animator animatorCajon;

    [Header("Referencias de Salida / Jugador")]
    public MonoBehaviour scriptMovimientoJugador;
    public CinemachineCamera vcamJugadorPrincipal;

    [Header("Control de Interacción Externa")]
    public InteractableObject interactableReference;

    [Header("Canvas de Salida (UI)")]
    public GameObject canvasSalirEstanteria;

    [HideInInspector] public GameObject prefabSeleccionadoJ1;
    [HideInInspector] public GameObject prefabSeleccionadoJ2;

    private InputActions inputActions;
    private bool inputAxisBusy = false;

    private void Awake()
    {
        inputActions = new InputActions();
    }

    private void OnDisable()
    {
        if (inputActions != null) inputActions.UI.Disable();
    }

    public void ToggleModoMando()
    {
        forzarModoMando = !forzarModoMando;
        UpdateUIAndStates();
    }

    void Start()
    {
        if (shelfSlotsData != null && shelfSlotsData.Length > 0 && spawnPoint3D != null)
        {
            ExtraerDatosPlantas();
            InitializeBags();
            ForcedInstantPositionForStart();
            UpdateUIAndStates();
        }

        if (objetoPapelJugador2 != null) objetoPapelJugador2.SetActive(false);
        if (panelPantallaVS != null) panelPantallaVS.SetActive(false);
        if (canvasSalirEstanteria != null) canvasSalirEstanteria.SetActive(false);

        if (vcamBalda != null) vcamBalda.Priority = 0;
        if (vcamMesa != null) vcamMesa.Priority = 0;

        sistemaIniciado = false;
    }

    private void ExtraerDatosPlantas()
    {
        plants = new PlantData3D[shelfSlotsData.Length];
        for (int i = 0; i < shelfSlotsData.Length; i++)
        {
            plants[i] = shelfSlotsData[i].plantData;
        }
        currentIndex = PrimerIndiceDisponible();
    }

    private void ForcedInstantPositionForStart()
    {
        if (bagInstances == null) return;

        for (int i = 0; i < bagInstances.Length; i++)
        {
            if (bagInstances[i] == null) continue;

            Vector3 targetPos = shelfSlotsData[i].slotTransform.position;
            Vector3 targetScale = shelfScale;

            if (bagControllers[i] != null)
            {
                bagControllers[i].SetIsActive(false);
                bagControllers[i].SetTargetTransform(targetPos, transitionSpeed, targetScale);
            }
            bagInstances[i].transform.position = targetPos;
            bagInstances[i].transform.localScale = targetScale;
        }
    }

    public void IniciarSistemaSeleccion()
    {
        if (sistemaIniciado) return;
        sistemaIniciado = true;

        inputActions.UI.Cancel.performed += OnCancelPressed;

        if (objetoPapelJugador1 != null) objetoPapelJugador1.SetActive(true);
        if (objetoPapelJugador2 != null) objetoPapelJugador2.SetActive(false);

        if (canvasSalirEstanteria != null) canvasSalirEstanteria.SetActive(true);

        if (animatorCajon != null)
        {
            animatorCajon.enabled = true;
            animatorCajon.SetBool("sistemaIniciado", true);
            if (sfxAbrirEstanteria != null) sfxAbrirEstanteria.PlayRandom();
        }

        ForcedInstantPosition();

        UpdateUIAndStates();

        if (vcamBalda != null) vcamBalda.Priority = 3;

        StartCoroutine(EstablecerFocoInicialJ1());

        inputActions.UI.Enable();

    }

    private IEnumerator EstablecerFocoInicialJ1()
    {
        yield return null;

        if (botonConfirmarJ1 != null)
        {
            botonConfirmarJ1.interactable = true;

            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(botonConfirmarJ1.gameObject);
        }
    }

    private void InitializeBags()
    {
        bagInstances = new GameObject[shelfSlotsData.Length];
        bagControllers = new SeedBag3D[shelfSlotsData.Length];

        for (int i = 0; i < shelfSlotsData.Length; i++)
        {
            PlantData3D data = shelfSlotsData[i].plantData;
            Transform slot = shelfSlotsData[i].slotTransform;

            if (data != null && data.bagPrefab != null && slot != null)
            {
                Quaternion rotacionAjustada = slot.rotation * Quaternion.Euler(0f, 180f, 0f);

                GameObject bag = Instantiate(data.bagPrefab, slot.position, rotacionAjustada);
                bagInstances[i] = bag;

                SeedBag3D controller = bag.GetComponent<SeedBag3D>();
                bagControllers[i] = controller;

                if (controller != null)
                {
                    controller.SetupTextures(data.frontLabelTexture, data.backLabelTexture);
                }
            }
        }
    }

    private void ForcedInstantPosition()
    {
        if (bagInstances == null) return;

        for (int i = 0; i < bagInstances.Length; i++)
        {
            if (bagInstances[i] == null) continue;

            bool isCurrent = (i == currentIndex);
            Vector3 targetPos = isCurrent ? spawnPoint3D.position : shelfSlotsData[i].slotTransform.position;
            Vector3 targetScale = isCurrent ? activeCenterScale : shelfScale;

            if (bagControllers[i] != null)
            {
                bagControllers[i].SetIsActive(isCurrent);
                bagControllers[i].SetTargetTransform(targetPos, transitionSpeed, targetScale);
            }
            bagInstances[i].transform.position = targetPos;
            bagInstances[i].transform.localScale = targetScale;
        }
    }

    void Update()
    {
        if (!sistemaIniciado) return;

        bool mandoActualConectado = (Gamepad.current != null) || forzarModoMando;

        if (mandoActualConectado != estadoMandoAnterior)
        {
            estadoMandoAnterior = mandoActualConectado;
            UpdateUIAndStates();
        }

        if (Mouse.current != null && Mouse.current.leftButton.isPressed)
        {
            bool sobreUI = UnityEngine.EventSystems.EventSystem.current != null &&
                           UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();

            if (!sobreUI)
            {
                Vector2 mouseDelta = Mouse.current.delta.ReadValue();
                if (bagInstances != null && currentIndex >= 0 && currentIndex < bagInstances.Length && bagInstances[currentIndex] != null)
                {
                    float rotX = mouseDelta.x * rotationSpeed;
                    float rotY = -mouseDelta.y * rotationSpeed;

                    bagInstances[currentIndex].transform.Rotate(Vector3.up, -rotX, Space.World);
                    bagInstances[currentIndex].transform.Rotate(Vector3.right, rotY, Space.World);
                }
            }
        }

        if (enPantallaVS || enTransicion || turnoJugador > 2) return;

        Vector2 nav = inputActions.UI.Navigate.ReadValue<Vector2>();

        bool quiereSiguiente = nav.x > 0.5f;
        bool quiereAnterior = nav.x < -0.5f;


        if (!quiereSiguiente && !quiereAnterior)
        {
            inputAxisBusy = false;
        }
        else if (!inputAxisBusy)
        {
            inputAxisBusy = true;
            if (quiereSiguiente) NextPlant();
            else if (quiereAnterior) PreviousPlant();
        }

        UpdateShelfPositions();
    }

    public void NextPlant()
    {
        if (turnoJugador == 2 && estaDescartando) return;
        if (plants.Length == 0) return;

        if (bagControllers[currentIndex] != null)
        {
            bagControllers[currentIndex].ForceDeselect();
        }

        currentIndex = BuscarIndice(currentIndex, 1);
        if (sfxCambiarBolsa != null) sfxCambiarBolsa.PlayRandom();
        UpdateUIAndStates();
    }

    public void PreviousPlant()
    {
        if (turnoJugador == 2 && estaDescartando) return;
        if (plants.Length == 0) return;

        if (bagControllers[currentIndex] != null)
        {
            bagControllers[currentIndex].ForceDeselect();
        }

        currentIndex = BuscarIndice(currentIndex, -1);
        if (sfxCambiarBolsa != null) sfxCambiarBolsa.PlayRandom();
        UpdateUIAndStates();
    }

    private void UpdateUIAndStates()
    {
        PlantData3D currentPlant = plants[currentIndex];
        if (currentPlant == null) return;

        bool seleccionable = EsSeleccionable(currentIndex);
        string descripcion = !seleccionable && !string.IsNullOrEmpty(textoBloqueada)
            ? textoBloqueada
            : currentPlant.description;

        if (turnoJugador == 1)
        {
            if (txtPlantNameJ1 != null) txtPlantNameJ1.text = currentPlant.plantName;
            if (txtDescriptionJ1 != null) txtDescriptionJ1.text = descripcion;
            if (botonConfirmarJ1 != null && sistemaIniciado) botonConfirmarJ1.interactable = seleccionable;

            GenerarCombosVisuales(currentPlant, contenedorCombosJ1);
        }
        else if (turnoJugador == 2)
        {
            if (txtPlantNameJ2 != null) txtPlantNameJ2.text = currentPlant.plantName;
            if (txtDescriptionJ2 != null) txtDescriptionJ2.text = descripcion;
            if (botonConfirmarJ2 != null) botonConfirmarJ2.interactable = seleccionable;

            GenerarCombosVisuales(currentPlant, contenedorCombosJ2);
        }

        MostrarCandado(sistemaIniciado && (turnoJugador == 1 || turnoJugador == 2) && !seleccionable);
    }
    private bool EsSeleccionable(int index)
    {
        return plants != null && index >= 0 && index < plants.Length
            && plants[index] != null && plants[index].EsSeleccionable;
    }

    private int BuscarIndice(int desde, int paso)
    {
        int n = plants.Length;
        for (int i = 1; i <= n; i++)
        {
            int idx = ((desde + paso * i) % n + n) % n;
            if (!saltarNoDisponibles || EsSeleccionable(idx)) return idx;
        }
        return desde;
    }

    private int PrimerIndiceDisponible()
    {
        if (plants == null) return 0;
        for (int i = 0; i < plants.Length; i++)
            if (EsSeleccionable(i)) return i;
        return 0;  
    }

    private void MostrarCandado(bool visible)
    {
        if (candadoUI != null && candadoUI.activeSelf != visible)
        {
            candadoUI.SetActive(visible);
        }
        if (visible && sfxCandado != null) sfxCandado.PlayRandom();
    }

    private void UpdateShelfPositions()
    {
        if (bagInstances == null) return;

        for (int i = 0; i < bagInstances.Length; i++)
        {
            if (bagInstances[i] == null) continue;

            bool isCurrent = (i == currentIndex);

            Vector3 targetPos = isCurrent ? spawnPoint3D.position : shelfSlotsData[i].slotTransform.position;
            Vector3 targetScale = isCurrent ? activeCenterScale : shelfScale;

            if (bagControllers[i] != null)
            {
                bagControllers[i].SetIsActive(isCurrent);
                bagControllers[i].SetTargetTransform(targetPos, transitionSpeed, targetScale);
            }
        }
    }

    public void ConfirmarJugador1()
    {
        if (turnoJugador == 1)
        {

            if (!EsSeleccionable(currentIndex))
            {
                if (sfxCandado != null) sfxCandado.PlayRandom();
                return;
            }
            if (sfxConfirmar != null) sfxConfirmar.PlayRandom();
            seleccionJugador1 = currentIndex;

            if (plants[seleccionJugador1] != null)
            {
                prefabSeleccionadoJ1 = plants[seleccionJugador1].plantPrefab;
                GameSessionData.PlayerLeftPrefab = plants[seleccionJugador1].plantPrefab;
            }

            turnoJugador = 2;
            estaDescartando = false;

            if (botonConfirmarJ1 != null) botonConfirmarJ1.interactable = false;

            UpdateUIAndStates();

            if (objetoPapelJugador2 != null)
            {
                objetoPapelJugador2.SetActive(true);
            }

            if (animatorPapel2 != null)
            {
                animatorPapel2.SetTrigger("Salir");
            }

            if (botonConfirmarJ2 != null)
            {
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(botonConfirmarJ2.gameObject);
            }
        }
    }

    public void RegresarAJugador1()
    {
        if (turnoJugador == 2 && !estaDescartando)
        {
            if (sfxVolver != null) sfxVolver.PlayRandom();

            turnoJugador = 1;
            estaDescartando = true;

            if (botonConfirmarJ1 != null)
            {
                botonConfirmarJ1.interactable = true;
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(botonConfirmarJ1.gameObject);
            }

            StartCoroutine(DeslizarHaciaPuntoYDesactivar());
        }
    }

    private IEnumerator DeslizarHaciaPuntoYDesactivar()
    {
        if (objetoPapelJugador2 == null) yield break;

        Transform transf = objetoPapelJugador2.transform;
        Vector3 posInicial = transf.position;
        Vector3 posFinal = (puntoDescarte != null) ? puntoDescarte.position : posInicial + new Vector3(10f, 0f, 0f);

        float tiempo = 0f;
        while (tiempo < 0.4f)
        {
            tiempo += Time.deltaTime;
            transf.position = Vector3.Lerp(posInicial, posFinal, Mathf.Clamp01(tiempo / 0.4f));
            yield return null;
        }

        objetoPapelJugador2.SetActive(false);
        transf.position = posInicial;
        estaDescartando = false;
    }

    public void ConfirmarJugador2()
    {
        if (turnoJugador == 2 && !estaDescartando && !enPantallaVS && !enTransicion)
        {
            if (!EsSeleccionable(currentIndex))
            {
                if (sfxCandado != null) sfxCandado.PlayRandom();
                return;
            }
            if (sfxConfirmar != null) sfxConfirmar.PlayRandom();

            seleccionJugador2 = currentIndex;

            if (plants[seleccionJugador2] != null)
            {
                prefabSeleccionadoJ2 = plants[seleccionJugador2].plantPrefab;
                GameSessionData.PlayerRightPrefab = plants[seleccionJugador2].plantPrefab;
            }

            StartCoroutine(SecuenciaLlegadaMesaVS());
        }
    }

    private IEnumerator SecuenciaLlegadaMesaVS()
    {
        enTransicion = true;
        turnoJugador = 3;

        for (int i = 0; i < bagControllers.Length; i++)
        {
            if (bagControllers[i] != null && shelfSlotsData[i].slotTransform != null)
            {
                bagControllers[i].ReturnToShelf(shelfSlotsData[i].slotTransform.position, shelfScale);
            }
        }

        if (objetoPapelJugador1 != null) objetoPapelJugador1.SetActive(false);
        if (objetoPapelJugador2 != null) objetoPapelJugador2.SetActive(false);

        yield return new WaitForSeconds(0.1f);

        if (vcamBalda != null) vcamBalda.Priority = 0;
        if (vcamMesa != null) vcamMesa.Priority = 3;

        yield return new WaitForSeconds(tiempoBlendCamara);

        RellenarDatosPantallaVS();

        if (panelPantallaVS != null) panelPantallaVS.SetActive(true);
        yield return null;

        if (animatorPantallaVS != null)
        {
            animatorPantallaVS.SetTrigger("MostrarVS");
            if (sfxPantallaVS != null) sfxPantallaVS.PlayRandom();
        }

        if (botonJugarVS != null)
        {
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(botonJugarVS.gameObject);
        }

        enPantallaVS = true;
        enTransicion = false;
    }

    private void RellenarDatosPantallaVS()
    {
        PlantData3D planta1 = plants[seleccionJugador1];
        PlantData3D planta2 = plants[seleccionJugador2];

        if (txtNameVS1) txtNameVS1.text = planta1.plantName;
        if (txtDescVS1) txtDescVS1.text = planta1.description;
        GenerarCombosVisuales(planta1, contenedorCombosVS1);

        if (txtNameVS2) txtNameVS2.text = planta2.plantName;
        if (txtDescVS2) txtDescVS2.text = planta2.description;
        GenerarCombosVisuales(planta2, contenedorCombosVS2);
    }

    public void BotonJugarPartida()
    {
        if (sfxIniciarCombate != null) sfxIniciarCombate.PlayRandom();
        SceneManager.LoadScene(nombreEscenaCombate);
    }

    public void BotonReiniciarSeleccion()
    {
        if (enTransicion) return;
        StartCoroutine(SecuenciaReiniciarSeleccion());
    }

    private IEnumerator SecuenciaReiniciarSeleccion()
    {
        enTransicion = true;
        enPantallaVS = false;

        if (panelPantallaVS != null) panelPantallaVS.SetActive(false);

        if (vcamMesa != null) vcamMesa.Priority = 0;
        if (vcamBalda != null) vcamBalda.Priority = 3;

        yield return new WaitForSeconds(tiempoBlendCamara);

        for (int i = 0; i < bagControllers.Length; i++)
        {
            if (bagControllers[i] != null)
            {
                bagControllers[i].SetIsActive(false);
            }
        }

        turnoJugador = 1;
        currentIndex = PrimerIndiceDisponible();
        seleccionJugador1 = -1;
        seleccionJugador2 = -1;
        estaDescartando = false;

        if (objetoPapelJugador1 != null)
        {
            objetoPapelJugador1.SetActive(true);
        }
        if (botonConfirmarJ1 != null)
        {
            botonConfirmarJ1.interactable = true;
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(botonConfirmarJ1.gameObject);
        }

        if (objetoPapelJugador2 != null)
        {
            objetoPapelJugador2.SetActive(false);
        }

        ForcedInstantPosition();
        UpdateUIAndStates();

        enTransicion = false;
    }

    private void GenerarCombosVisuales(PlantData3D planta, Transform contenedor)
    {
        if (contenedor == null || prefabIconoBoton == null) return;

        foreach (Transform child in contenedor)
        {
            Destroy(child.gameObject);
        }

        if (planta.combosVisuales == null || planta.combosVisuales.Length == 0) return;

        bool usandoMando = (Gamepad.current != null) || forzarModoMando;
        estadoMandoAnterior = usandoMando;

        foreach (var combo in planta.combosVisuales)
        {
            Sprite[] spritesAUsar = usandoMando ? combo.botonesMando : combo.botonesTeclado;

            if (spritesAUsar == null) continue;

            foreach (Sprite iconoSprite in spritesAUsar)
            {
                if (iconoSprite != null)
                {
                    GameObject nuevoIcono = Instantiate(prefabIconoBoton, contenedor);
                    nuevoIcono.transform.localScale = Vector3.one;

                    Image imgComponent = nuevoIcono.GetComponent<Image>();
                    if (imgComponent != null)
                    {
                        imgComponent.sprite = iconoSprite;
                        imgComponent.preserveAspect = true;
                    }
                }
            }
        }
    }

    public void SalirDeLaEstanteria()
    {
        if (enTransicion || !sistemaIniciado) return;
        StartCoroutine(SecuenciaSalirDeEstanteria());
    }

    private IEnumerator SecuenciaSalirDeEstanteria()
    {
        enTransicion = true;

        if (canvasSalirEstanteria != null) canvasSalirEstanteria.SetActive(false);

        if (objetoPapelJugador1 != null) objetoPapelJugador1.SetActive(false);
        if (objetoPapelJugador2 != null) objetoPapelJugador2.SetActive(false);
        if (panelPantallaVS != null) panelPantallaVS.SetActive(false);

        if (bagControllers != null)
        {
            for (int i = 0; i < bagControllers.Length; i++)
            {
                if (bagControllers[i] != null && shelfSlotsData[i].slotTransform != null)
                {
                    bagControllers[i].ReturnToShelf(shelfSlotsData[i].slotTransform.position, shelfScale);
                }
            }
        }

        if (vcamBalda != null) vcamBalda.Priority = 0;
        if (vcamMesa != null) vcamMesa.Priority = 0;

        if (animatorCajon != null)
        {
            animatorCajon.SetBool("sistemaIniciado", false);
            if (sfxVolver != null) sfxVolver.PlayRandom();
        }

        yield return new WaitForSeconds(tiempoBlendCamara);

        sistemaIniciado = false;

        if (inputActions != null)
        {
            inputActions.UI.Cancel.performed -= OnCancelPressed;
            inputActions.UI.Disable();
        }

        turnoJugador = 1;
        currentIndex = 0;
        seleccionJugador1 = -1;
        seleccionJugador2 = -1;
        estaDescartando = false;
        enTransicion = false;

        if (objetoPapelJugador1 != null)
        {
            objetoPapelJugador1.SetActive(true);
        }

        if (interactableReference != null)
        {
            interactableReference.NotifyInteractionEnded();
        }
    }

    private void OnCancelPressed(InputAction.CallbackContext context)
    {
        if (!sistemaIniciado || enTransicion) return;

        if (turnoJugador == 2 && !estaDescartando)
        {
            RegresarAJugador1();
            return;
        }

        SalirDeLaEstanteria();
    }

}