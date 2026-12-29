using UnityEngine;

public class FarmingPlot : MonoBehaviour
{
    #region Campos

    [Header("Plantado")]
    [SerializeField, Tooltip("Posición exacta donde aparecerá la semilla/planta.")]
    private Transform plantPoint;

    private GameObject _currentPlant;

    #endregion

    #region Propiedades

    public bool IsOccupied => _currentPlant != null;
    public Vector3 PlantPosition => plantPoint != null ? plantPoint.position : transform.position;
    public Quaternion PlantRotation => plantPoint != null ? plantPoint.rotation : transform.rotation;

    #endregion

    #region API pública

    public bool TryPlant(GameObject seedPrefab, out GameObject plantedObject)
    {
        plantedObject = null;
        if (IsOccupied || seedPrefab == null) return false;

        plantedObject = Instantiate(seedPrefab, PlantPosition, PlantRotation, transform);
        _currentPlant = plantedObject;
        return true;
    }

    #endregion
}