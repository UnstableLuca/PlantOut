using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct WorkerPrefabEntry
{
    public WorkerType type;
    public GameObject prefab;
}

[System.Serializable]
public struct SeedPrefabEntry
{
    public string seedName;
    public GameObject prefab;
}

public class WorkerAndSeedPlacer : MonoBehaviour
{
    #region Campos

    [Header("Referencias")]
    [SerializeField] private GreenHouseUI greenHouseUI;
    [SerializeField] private GridInput gridInput;
    [SerializeField] private Camera sceneCamera;

    [Header("Prefabs de trabajadores y semillas")]
    [SerializeField] private List<WorkerPrefabEntry> workerPrefabs;
    [SerializeField] private List<SeedPrefabEntry> seedPrefabs;

    [Header("Vista previa translúcida")]
    [SerializeField] private Material previewMaterial;
    [SerializeField] private Color validColor = new Color(0f, 0.5f, 1f, 0.45f);
    [SerializeField] private Color invalidColor = new Color(1f, 0.1f, 0.1f, 0.45f);

    [Header("Raycast")]
    [SerializeField] private LayerMask buildingsLayerMask = ~0;
    [SerializeField] private float rayDistance = 500f;

    private WorkerType? _pendingWorker;
    private string _pendingSeed = string.Empty;

    private GameObject _previewObject;
    private Material _runtimePreviewMaterial;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    #endregion

    #region Propiedades

    public bool HasPendingSelection => _pendingWorker.HasValue || !string.IsNullOrEmpty(_pendingSeed);

    #endregion

    #region Ciclo de vida

    private void Awake()
    {
        if (sceneCamera == null) sceneCamera = Camera.main;
        if (previewMaterial != null)
            _runtimePreviewMaterial = new Material(previewMaterial);
    }

    private void OnEnable()
    {
        if (greenHouseUI != null)
        {
            greenHouseUI.OnWorkerSelected += HandleWorkerSelected;
            greenHouseUI.OnSeedSelected += HandleSeedSelected;
        }

        if (gridInput != null)
        {
            gridInput.OnClicked += HandleWorldClick;
            gridInput.OnExit += CancelPending;
        }
    }

    private void OnDisable()
    {
        if (greenHouseUI != null)
        {
            greenHouseUI.OnWorkerSelected -= HandleWorkerSelected;
            greenHouseUI.OnSeedSelected -= HandleSeedSelected;
        }

        if (gridInput != null)
        {
            gridInput.OnClicked -= HandleWorldClick;
            gridInput.OnExit -= CancelPending;
        }
    }

    private void OnDestroy()
    {
        if (_runtimePreviewMaterial != null)
            Destroy(_runtimePreviewMaterial);
    }

    private void Update()
    {
        if (!HasPendingSelection || _previewObject == null) return;
        ActualizarVistaPrevia();
    }

    #endregion

    #region Selección y Cancelación

    private void HandleWorkerSelected(WorkerType worker)
    {
        CancelPending();
        _pendingWorker = worker;
        CrearVistaPrevia(GetWorkerPrefab(worker));
    }

    private void HandleSeedSelected(string seedName)
    {
        CancelPending();
        _pendingSeed = seedName;
        CrearVistaPrevia(GetSeedPrefab(seedName));
    }

    public void CancelPending()
    {
        _pendingWorker = null;
        _pendingSeed = string.Empty;

        if (_previewObject != null)
        {
            Destroy(_previewObject);
            _previewObject = null;
        }
    }

    #endregion

    #region Vista Previa

    private void CrearVistaPrevia(GameObject prefab)
    {
        if (prefab == null) return;

        _previewObject = Instantiate(prefab);

        foreach (Collider col in _previewObject.GetComponentsInChildren<Collider>())
            col.enabled = false;

        if (_runtimePreviewMaterial == null) return;

        foreach (Renderer rend in _previewObject.GetComponentsInChildren<Renderer>())
        {
            Material[] mats = new Material[rend.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = _runtimePreviewMaterial;
            rend.materials = mats;
        }
    }

    private void ActualizarVistaPrevia()
    {
        if (!TryRaycast(out RaycastHit hit))
        {
            _previewObject.SetActive(false);
            return;
        }

        _previewObject.SetActive(true);
        bool isValid = false;

        if (_pendingWorker == WorkerType.Nurse)
        {
            Nursery nursery = hit.collider.GetComponentInParent<Nursery>();
            if (nursery != null)
            {
                Transform targetPoint = nursery.GetNextReceptionPoint();
                _previewObject.transform.SetPositionAndRotation(targetPoint.position, targetPoint.rotation);
                isValid = nursery.HasNurseSlot && PuedeAsignarTrabajador(WorkerType.Nurse);
            }
            else
            {
                _previewObject.transform.position = hit.point;
            }
        }
        else if (!string.IsNullOrEmpty(_pendingSeed))
        {
            FarmingPlot plot = hit.collider.GetComponentInParent<FarmingPlot>();
            if (plot != null)
            {
                _previewObject.transform.SetPositionAndRotation(plot.PlantPosition, plot.PlantRotation);
                isValid = !plot.IsOccupied && HayFarmerLibre();
            }
            else
            {
                _previewObject.transform.position = hit.point;
            }
        }
        else
        {
            _previewObject.transform.position = hit.point;
            isValid = _pendingWorker.HasValue && PuedeAsignarTrabajador(_pendingWorker.Value);
        }

        UpdatePreviewColor(isValid);
    }

    private void UpdatePreviewColor(bool isValid)
    {
        if (_runtimePreviewMaterial == null) return;

        Color targetColor = isValid ? validColor : invalidColor;
        if (_runtimePreviewMaterial.HasProperty(BaseColorId))
            _runtimePreviewMaterial.SetColor(BaseColorId, targetColor);
        else
            _runtimePreviewMaterial.color = targetColor;
    }

    #endregion

    #region Colocación por clic

    private void HandleWorldClick()
    {
        if (gridInput.IsPointerOverUI() || !HasPendingSelection) return;
        if (!TryRaycast(out RaycastHit hit)) return;

        if (_pendingWorker.HasValue)
            TryPlaceWorker(_pendingWorker.Value, hit);
        else if (!string.IsNullOrEmpty(_pendingSeed))
            TryPlaceSeed(_pendingSeed, hit);
    }

    private void TryPlaceWorker(WorkerType worker, RaycastHit hit)
    {
        if (!PuedeAsignarTrabajador(worker))
        {
            Debug.Log($"No hay cupo global disponible para {worker}.", this);
            return;
        }

        GameObject prefab = GetWorkerPrefab(worker);
        if (prefab == null) return;

        if (worker == WorkerType.Nurse)
        {
            Nursery nursery = hit.collider.GetComponentInParent<Nursery>();
            if (nursery == null)
            {
                Debug.Log("Haz clic en una Farmacia (Nursery) para asignar la Nurse.", this);
                return;
            }

            if (!nursery.TryAssignNurse(prefab, out _))
            {
                Debug.Log($"Esta farmacia ya tiene el máximo de enfermeras ({nursery.AssignedCount}/{nursery.MaxNurses}).", this);
                return;
            }
        }
        else
        {
            Instantiate(prefab, hit.point, Quaternion.identity);
        }

        GreenhouseEconomy.Instance?.TryAsignarTrabajador(worker);
        CancelPending();
        greenHouseUI?.CancelarSeleccion();
    }

    private void TryPlaceSeed(string seedName, RaycastHit hit)
    {
        if (!HayFarmerLibre())
        {
            Debug.Log("Necesitas al menos 1 Farmer disponible para plantar.", this);
            return;
        }

        FarmingPlot plot = hit.collider.GetComponentInParent<FarmingPlot>();
        if (plot == null)
        {
            Debug.Log("Debes hacer clic en un Farming Plot para plantar.", this);
            return;
        }

        GameObject prefab = GetSeedPrefab(seedName);
        if (prefab == null || !plot.TryPlant(prefab, out _))
        {
            Debug.Log("Este huerto ya tiene una planta.", this);
            return;
        }

        GreenhouseEconomy.Instance?.TryOcuparFarmerEnPlot();
        CancelPending();
        greenHouseUI?.CancelarSeleccion();
    }

    #endregion

    #region Utilidades

    private bool TryRaycast(out RaycastHit hit)
    {
        hit = default;
        if (sceneCamera == null || UnityEngine.InputSystem.Mouse.current == null) return false;

        Ray ray = sceneCamera.ScreenPointToRay(UnityEngine.InputSystem.Mouse.current.position.ReadValue());
        return Physics.Raycast(ray, out hit, rayDistance, buildingsLayerMask);
    }

    private static bool PuedeAsignarTrabajador(WorkerType worker) =>
        GreenhouseEconomy.Instance == null || GreenhouseEconomy.Instance.HayHuecoParaTrabajador(worker);

    private static bool HayFarmerLibre() =>
        GreenhouseEconomy.Instance == null || GreenhouseEconomy.Instance.HayFarmerDisponible();

    private GameObject GetWorkerPrefab(WorkerType type)
    {
        foreach (var entry in workerPrefabs)
            if (entry.type == type) return entry.prefab;
        return null;
    }

    private GameObject GetSeedPrefab(string seedName)
    {
        foreach (var entry in seedPrefabs)
            if (entry.seedName == seedName) return entry.prefab;
        return null;
    }

    #endregion
}