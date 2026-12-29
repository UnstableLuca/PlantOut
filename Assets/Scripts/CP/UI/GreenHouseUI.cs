using System;
using System.Collections;
using TMPro;
using UnityEngine;

public class GreenHouseUI : MonoBehaviour
{
    #region Campos

    [Header("Referencias")]
    [SerializeField] private GridPlacement gridPlacement;

    [Header("Contadores (arriba izquierda)")]
    [SerializeField] private TextMeshProUGUI monedasText;
    [SerializeField] private TextMeshProUGUI poblacionText;

    [Header("Panel inferior (Construcción)")]
    [SerializeField] private RectTransform bottomPanel;
    [SerializeField] private float bottomShownY = 0f;
    [SerializeField] private float bottomHiddenY = -180f;

    [Header("Panel derecho (Plantas / Trabajadores)")]
    [SerializeField] private RectTransform rightPanel;
    [SerializeField] private float rightShownX = 0f;
    [SerializeField] private float rightHiddenX = 220f;

    [Header("Panel desplegable Fan Seeds")]
    [SerializeField] private RectTransform fanSeedsPanel;
    [SerializeField] private float fanSeedsShownX = -180f;
    [SerializeField] private float fanSeedsHiddenX = 0f;

    [Header("Animación")]
    [SerializeField] private float animDuration = 0.25f;

    private bool _bottomVisible = false;
    private bool _rightVisible = false;
    private bool _fanSeedsVisible;

    private Coroutine _bottomRoutine;
    private Coroutine _rightSequenceRoutine;

    private string _activeSelectionKey = string.Empty;

    #endregion

    #region Propiedades y Eventos

    public bool IsAnimating { get; private set; }
    public string ActiveSelectionKey => _activeSelectionKey;

    public event Action<string> OnSeedSelected;
    public event Action<WorkerType> OnWorkerSelected;

    #endregion

    #region Ciclo de vida

    private void Start()
    {
        if (GreenhouseEconomy.Instance != null)
            GreenhouseEconomy.Instance.OnRecursosCambiados += ActualizarContadores;

        ResetFanSeedsState();
        ActualizarContadores();
    }

    private void OnDestroy()
    {
        if (GreenhouseEconomy.Instance != null)
            GreenhouseEconomy.Instance.OnRecursosCambiados -= ActualizarContadores;
    }

    private void ResetFanSeedsState()
    {
        if (fanSeedsPanel == null) return;
        SetXPos(fanSeedsPanel, fanSeedsHiddenX);
        fanSeedsPanel.gameObject.SetActive(false);
    }

    #endregion

    #region Contadores

    public void ActualizarContadores()
    {
        if (GreenhouseEconomy.Instance == null) return;

        if (monedasText != null)
            monedasText.text = GreenhouseEconomy.Instance.Monedas.ToString();

        if (poblacionText != null)
            poblacionText.text = GreenhouseEconomy.Instance.Poblacion.ToString();
    }

    #endregion

    #region Botones (Construcción, Semillas y Trabajadores)

    // ---------- Barra inferior (Construcción) ----------

    public void OnClick_BuildingButton(int buildingIndex) =>
        AlternarSeleccion($"BUILD_{buildingIndex}", () => gridPlacement?.StartPlacement(buildingIndex));

    // ---------- Panel derecho (Fan Seeds y Plantas Fan) ----------

    public void OnClick_ToggleFanSeeds()
    {
        if (!_rightVisible || IsAnimating) return;

        _fanSeedsVisible = !_fanSeedsVisible;
        if (_rightSequenceRoutine != null) StopCoroutine(_rightSequenceRoutine);
        _rightSequenceRoutine = StartCoroutine(AnimateFanSeeds(_fanSeedsVisible));
    }

    public void OnClick_SelectFanSeed(string seedName)
    {
        if (GreenhouseEconomy.Instance != null && !GreenhouseEconomy.Instance.HayFarmerDisponible())
        {
            Debug.Log("Necesitas al menos 1 Farmer disponible para plantar.", this);
            return;
        }

        AlternarSeleccion($"SEED_{seedName}", () => OnSeedSelected?.Invoke(seedName));
    }

    // ---------- Panel derecho (Trabajadores: 0=Nurse, 1=Security, 2=Farmer) ----------

    public void OnClick_SelectWorker(int workerTypeIndex)
    {
        var worker = (WorkerType)workerTypeIndex;

        if (GreenhouseEconomy.Instance != null && !GreenhouseEconomy.Instance.HayHuecoParaTrabajador(worker))
        {
            Debug.Log($"No hay hueco disponible para {worker}. Construye el edificio correspondiente primero.", this);
            return;
        }

        AlternarSeleccion($"WORKER_{worker}", () => OnWorkerSelected?.Invoke(worker));
    }

    // ---------- Toggle unificado (cambiar directo o cancelar si es el mismo) ----------

    private void AlternarSeleccion(string key, Action onActivate)
    {
        if (_activeSelectionKey == key)
        {
            CancelarSeleccion();
            return;
        }

        _activeSelectionKey = key;
        onActivate?.Invoke();
    }

    public void CancelarSeleccion()
    {
        _activeSelectionKey = string.Empty;
        gridPlacement?.StopPlacement();
    }

    #endregion

    #region Animaciones de Paneles

    public void OnClick_ToggleBottomBar()
    {
        _bottomVisible = !_bottomVisible;
        float targetY = _bottomVisible ? bottomShownY : bottomHiddenY;

        if (_bottomRoutine != null) StopCoroutine(_bottomRoutine);
        _bottomRoutine = StartCoroutine(AnimateY(bottomPanel, targetY));
    }

    public void OnClick_ToggleRightBar()
    {
        if (IsAnimating) return;

        if (_rightSequenceRoutine != null) StopCoroutine(_rightSequenceRoutine);
        _rightSequenceRoutine = StartCoroutine(ToggleRightBarSequence());
    }

    private IEnumerator ToggleRightBarSequence()
    {
        IsAnimating = true;

        if (_rightVisible)
        {
            // Primero cierra el desplegable de Fan Seeds si está abierto
            if (_fanSeedsVisible)
            {
                _fanSeedsVisible = false;
                yield return AnimateFanSeeds(false);
            }

            // Después oculta la barra lateral derecha
            _rightVisible = false;
            yield return AnimateX(rightPanel, rightHiddenX);
        }
        else
        {
            _rightVisible = true;
            yield return AnimateX(rightPanel, rightShownX);
        }

        IsAnimating = false;
    }

    private IEnumerator AnimateFanSeeds(bool show)
    {
        if (fanSeedsPanel == null) yield break;

        if (show) fanSeedsPanel.gameObject.SetActive(true);
        yield return AnimateX(fanSeedsPanel, show ? fanSeedsShownX : fanSeedsHiddenX);
        if (!show) fanSeedsPanel.gameObject.SetActive(false);
    }

    private IEnumerator AnimateY(RectTransform panel, float targetY)
    {
        if (panel == null) yield break;

        float elapsed = 0f;
        float startY = panel.anchoredPosition.y;

        while (elapsed < animDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / animDuration);
            SetYPos(panel, Mathf.Lerp(startY, targetY, t));
            yield return null;
        }

        SetYPos(panel, targetY);
    }

    private IEnumerator AnimateX(RectTransform panel, float targetX)
    {
        if (panel == null) yield break;

        float elapsed = 0f;
        float startX = panel.anchoredPosition.x;

        while (elapsed < animDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / animDuration);
            SetXPos(panel, Mathf.Lerp(startX, targetX, t));
            yield return null;
        }

        SetXPos(panel, targetX);
    }

    #endregion

    #region Utilidades

    private static void SetXPos(RectTransform rect, float x)
    {
        Vector2 p = rect.anchoredPosition;
        p.x = x;
        rect.anchoredPosition = p;
    }

    private static void SetYPos(RectTransform rect, float y)
    {
        Vector2 p = rect.anchoredPosition;
        p.y = y;
        rect.anchoredPosition = p;
    }

    #endregion
}