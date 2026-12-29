using System;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct BuildingData
{
    public string name;
    public BuildingType type; // Nursery, Casino, FarmingPlot, Security, Shop
    public GameObject prefab;
    public Vector2Int size;   // Ej: (3, 3) para la enfermería, (1, 1) para farm plot
}

public class GridPlacement : MonoBehaviour
{
    #region Campos

    [Header("Datos de construcción")]
    [SerializeField] private List<BuildingData> buildingList;
    [SerializeField] private Grid grid;
    [SerializeField] private GridInput gridInput;

    [Header("Suelo")]
    [SerializeField, Tooltip("Objeto padre que contiene todas las casillas individuales del suelo.")]
    private Transform floorTilesParent;

    [Header("Vista previa translúcida")]
    [SerializeField] private Material previewMaterial;
    [SerializeField] private Color validColor = new Color(0f, 0.5f, 1f, 0.45f);   // Azul
    [SerializeField] private Color invalidColor = new Color(1f, 0.1f, 0.1f, 0.45f); // Rojo

    private int _selectedBuildingIndex = -1;
    private GameObject _previewObject;
    private Material _runtimePreviewMaterial;

    private readonly Dictionary<Vector3Int, GameObject> _floorTiles = new Dictionary<Vector3Int, GameObject>();
    private readonly HashSet<Vector3Int> _occupiedCells = new HashSet<Vector3Int>();

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    #endregion

    #region Propiedades y Eventos

    public bool IsPlacing => _selectedBuildingIndex >= 0 && _previewObject != null;

    // Avisa a otros sistemas (UI, asignador de trabajadores, etc.) cuando se coloca un edificio real
    public event Action<BuildingType, GameObject> OnBuildingPlaced;

    #endregion

    #region Ciclo de vida

    private void Awake()
    {
        if (previewMaterial != null)
            _runtimePreviewMaterial = new Material(previewMaterial);

        RegistrarCasillasDelSuelo();
    }

    private void Start() => StopPlacement();

    private void OnEnable()
    {
        if (gridInput == null) return;
        gridInput.OnClicked += PlaceStructure;
        gridInput.OnExit += StopPlacement;
    }

    private void OnDisable()
    {
        if (gridInput == null) return;
        gridInput.OnClicked -= PlaceStructure;
        gridInput.OnExit -= StopPlacement;
    }

    private void OnDestroy()
    {
        if (_runtimePreviewMaterial != null)
            Destroy(_runtimePreviewMaterial);
    }

    private void Update()
    {
        if (!IsPlacing) return;

        Vector3 selectedPosition = gridInput.GetSelectedPosition();
        Vector3Int cellPosition = grid.WorldToCell(selectedPosition);
        BuildingData building = buildingList[_selectedBuildingIndex];

        _previewObject.transform.position = grid.CellToWorld(cellPosition);

        bool canPlace = CanPlaceAt(cellPosition, building.size) && PuedePagarEdificio(building.type);
        UpdatePreviewColor(canPlace);
    }

    #endregion

    #region API pública (Colocación)

    public void StartPlacement(int buildingIndex)
    {
        if (buildingIndex < 0 || buildingIndex >= buildingList.Count) return;

        StopPlacement();
        _selectedBuildingIndex = buildingIndex;

        _previewObject = Instantiate(buildingList[_selectedBuildingIndex].prefab);
        PrepararVistaPrevia(_previewObject);
    }

    public void StopPlacement()
    {
        _selectedBuildingIndex = -1;

        if (_previewObject != null)
        {
            Destroy(_previewObject);
            _previewObject = null;
        }
    }

    #endregion

    #region Acciones y Validación

    private void RegistrarCasillasDelSuelo()
    {
        if (floorTilesParent == null)
        {
            Debug.LogError("¡No has asignado Floor Tiles Parent en el Inspector!", this);
            return;
        }

        _floorTiles.Clear();

        foreach (Transform tile in floorTilesParent)
        {
            Vector3 worldPos = tile.TryGetComponent(out Renderer rend)
                ? rend.bounds.center
                : tile.position;

            Vector3Int cellPos = grid.WorldToCell(worldPos);
            cellPos.y = 0;

            if (!_floorTiles.ContainsKey(cellPos))
                _floorTiles.Add(cellPos, tile.gameObject);
        }

        Debug.Log($"Casillas registradas: {_floorTiles.Count}", this);
    }

    private bool CanPlaceAt(Vector3Int startCell, Vector2Int size)
    {
        for (int x = 0; x < size.x; x++)
        {
            for (int z = 0; z < size.y; z++)
            {
                Vector3Int currentCell = GetFootprintCell(startCell, x, z);

                if (!_floorTiles.ContainsKey(currentCell) || _occupiedCells.Contains(currentCell))
                    return false;
            }
        }
        return true;
    }

    private void PlaceStructure()
    {
        if (_selectedBuildingIndex < 0 || gridInput.IsPointerOverUI()) return;

        Vector3 selectedPosition = gridInput.GetSelectedPosition();
        Vector3Int cellPosition = grid.WorldToCell(selectedPosition);
        BuildingData building = buildingList[_selectedBuildingIndex];

        if (!CanPlaceAt(cellPosition, building.size))
        {
            Debug.Log("No se puede colocar aquí: falta suelo o alguna celda está ocupada.", this);
            return;
        }

        // ---------- Comprobar y descontar en GreenhouseEconomy ----------
        if (GreenhouseEconomy.Instance != null && !GreenhouseEconomy.Instance.TryConstruir(building.type))
        {
            int costo = GreenhouseEconomy.Instance.GetCostoEdificio(building.type);
            int popReq = GreenhouseEconomy.Instance.GetPoblacionRequerida(building.type);
            Debug.Log($"No cumples requisitos para {building.name} (Coste: {costo}, Población req.: {popReq}).", this);
            return;
        }

        // ---------- Instanciar edificio real ----------
        Vector3 spawnPosition = grid.CellToWorld(cellPosition);
        GameObject spawnedBuilding = Instantiate(building.prefab, spawnPosition, Quaternion.identity);

        // ---------- Ocultar casillas del suelo afectadas ----------
        OcultarCasillas(cellPosition, building.size);

        OnBuildingPlaced?.Invoke(building.type, spawnedBuilding);
    }

    private void OcultarCasillas(Vector3Int startCell, Vector2Int size)
    {
        for (int x = 0; x < size.x; x++)
        {
            for (int z = 0; z < size.y; z++)
            {
                Vector3Int currentCell = GetFootprintCell(startCell, x, z);
                _occupiedCells.Add(currentCell);

                if (_floorTiles.TryGetValue(currentCell, out GameObject tile))
                    tile.SetActive(false);
            }
        }
    }

    #endregion

    #region Utilidades

    private static Vector3Int GetFootprintCell(Vector3Int startCell, int offsetX, int offsetZ) =>
        new Vector3Int(startCell.x - offsetX - 1, 0, startCell.z - offsetZ - 1);

    private static bool PuedePagarEdificio(BuildingType type) =>
        GreenhouseEconomy.Instance == null || GreenhouseEconomy.Instance.PuedeConstruir(type);

    private void PrepararVistaPrevia(GameObject preview)
    {
        foreach (Collider col in preview.GetComponentsInChildren<Collider>())
            col.enabled = false;

        if (_runtimePreviewMaterial == null) return;

        foreach (Renderer rend in preview.GetComponentsInChildren<Renderer>())
        {
            Material[] mats = new Material[rend.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = _runtimePreviewMaterial;
            rend.materials = mats;
        }
    }

    private void UpdatePreviewColor(bool canPlace)
    {
        if (_runtimePreviewMaterial == null) return;

        Color targetColor = canPlace ? validColor : invalidColor;

        if (_runtimePreviewMaterial.HasProperty(BaseColorId))
            _runtimePreviewMaterial.SetColor(BaseColorId, targetColor);
        else
            _runtimePreviewMaterial.color = targetColor;
    }

    #endregion
}