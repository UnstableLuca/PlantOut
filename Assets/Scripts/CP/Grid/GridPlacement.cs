using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct BuildingData
{
    public string name;
    public GameObject prefab;
    public Vector2Int size; // Ej: (3, 3) para la enfermería, (1, 1) para algo pequeño
}

public class GridPlacement : MonoBehaviour
{
    [Header("Datos de construcción")]
    [SerializeField] private List<BuildingData> buildingList;
    [SerializeField] private Grid grid;
    [SerializeField] private GridInput gridInput;

    [Header("Suelo")]
    [Tooltip("Objeto padre que contiene todas las casillas individuales del suelo.")]
    [SerializeField] private Transform floorTilesParent;

    [Header("Vista previa translúcida")]
    [SerializeField] private Material previewMaterial;
    [SerializeField] private Color validColor = new Color(0f, 0.5f, 1f, 0.45f);   // Azul
    [SerializeField] private Color invalidColor = new Color(1f, 0.1f, 0.1f, 0.45f); // Rojo

    private int selectedBuildingIndex = -1;
    private GameObject previewObject;
    private Material runtimePreviewMaterial;

    // Diccionario con todas las casillas del suelo indexadas por su coordenada de Grid
    private Dictionary<Vector3Int, GameObject> floorTiles = new Dictionary<Vector3Int, GameObject>();
    // Celdas ya ocupadas por construcciones
    private HashSet<Vector3Int> occupiedCells = new HashSet<Vector3Int>();

    private void Awake()
    {
        if (previewMaterial != null)
            runtimePreviewMaterial = new Material(previewMaterial);

        RegistrarCasillasDelSuelo();
    }

    private void Start()
    {
        StartPlacement(0); // O StopPlacement() cuando uses botones de UI
    }

    private void OnEnable()
    {
        gridInput.OnClicked += PlaceStructure;
        gridInput.OnExit += StopPlacement;
    }

    private void OnDisable()
    {
        gridInput.OnClicked -= PlaceStructure;
        gridInput.OnExit -= StopPlacement;
    }

    private void OnDestroy()
    {
        if (runtimePreviewMaterial != null)
            Destroy(runtimePreviewMaterial);
    }

    private void RegistrarCasillasDelSuelo()
    {
        if (floorTilesParent == null)
        {
            Debug.LogError("¡No has asignado Floor Tiles Parent en el Inspector!");
            return;
        }

        floorTiles.Clear();

        foreach (Transform tile in floorTilesParent)
        {
            Vector3 worldPos = tile.position;

            // Si la casilla tiene Renderer, usamos su centro real en el mundo
            Renderer rend = tile.GetComponent<Renderer>();
            if (rend != null)
            {
                worldPos = rend.bounds.center;
            }

            Vector3Int cellPos = grid.WorldToCell(worldPos);
            cellPos.y = 0; // Forzar siempre Y = 0

            if (!floorTiles.ContainsKey(cellPos))
            {
                floorTiles.Add(cellPos, tile.gameObject);
            }
        }

        Debug.Log($"Casillas registradas: {floorTiles.Count}");
    }


    private void Update()
    {
        if (selectedBuildingIndex < 0 || previewObject == null) return;

        Vector3 selectedPosition = gridInput.GetSelectedPosition();
        Vector3Int cellPosition = grid.WorldToCell(selectedPosition);
        Vector2Int size = buildingList[selectedBuildingIndex].size;

        previewObject.transform.position = grid.CellToWorld(cellPosition);

        bool canPlace = CanPlaceAt(cellPosition, size);
        UpdatePreviewColor(canPlace);
    }

    private bool CanPlaceAt(Vector3Int startCell, Vector2Int size)
    {
        for (int x = 0; x < size.x; x++)
        {
            for (int z = 0; z < size.y; z++)
            {
                Vector3Int currentCell = new Vector3Int(startCell.x - x - 1, 0, startCell.z - z - 1);

                // Si la casilla no existe en el suelo o ya está ocupada, no se puede construir
                if (!floorTiles.ContainsKey(currentCell) || occupiedCells.Contains(currentCell))
                {
                    return false;
                }
            }
        }
        return true;
    }

    public void StartPlacement(int buildingIndex)
    {
        if (buildingIndex < 0 || buildingIndex >= buildingList.Count) return;

        StopPlacement();
        selectedBuildingIndex = buildingIndex;

        previewObject = Instantiate(buildingList[selectedBuildingIndex].prefab);

        // Desactivar colliders de la vista previa
        foreach (Collider col in previewObject.GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        // Aplicar material translúcido a todos los materiales del modelo
        if (runtimePreviewMaterial != null)
        {
            foreach (Renderer rend in previewObject.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = new Material[rend.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    mats[i] = runtimePreviewMaterial;
                }
                rend.materials = mats;
            }
        }
    }

    public void StopPlacement()
    {
        selectedBuildingIndex = -1;

        if (previewObject != null)
        {
            Destroy(previewObject);
            previewObject = null;
        }
    }

    private void UpdatePreviewColor(bool canPlace)
    {
        if (runtimePreviewMaterial == null) return;

        Color targetColor = canPlace ? validColor : invalidColor;

        if (runtimePreviewMaterial.HasProperty("_BaseColor"))
            runtimePreviewMaterial.SetColor("_BaseColor", targetColor);
        else
            runtimePreviewMaterial.color = targetColor;
    }

    private void PlaceStructure()
    {
        if (selectedBuildingIndex < 0 || gridInput.IsPointerOverUI()) return;

        Vector3 selectedPosition = gridInput.GetSelectedPosition();
        Vector3Int cellPosition = grid.WorldToCell(selectedPosition);
        BuildingData building = buildingList[selectedBuildingIndex];

        if (!CanPlaceAt(cellPosition, building.size))
        {
            Debug.Log("No se puede colocar aquí: falta suelo o alguna celda está ocupada.");
            return;
        }

        // 1. Colocar la construcción real
        Vector3 spawnPosition = grid.CellToWorld(cellPosition);
        Instantiate(building.prefab, spawnPosition, Quaternion.identity);

        // 2. Ocultar las casillas del suelo afectadas y marcarlas como ocupadas
        for (int x = 0; x < building.size.x; x++)
        {
            for (int z = 0; z < building.size.y; z++)
            {
                Vector3Int currentCell = new Vector3Int(cellPosition.x - x - 1, 0, cellPosition.z - z - 1);
                occupiedCells.Add(currentCell);

                if (floorTiles.TryGetValue(currentCell, out GameObject tile))
                {
                    tile.SetActive(false); // Desaparece la casilla del suelo (se puede reactivar si demueles el edificio)
                }
            }
        }
    }
}
