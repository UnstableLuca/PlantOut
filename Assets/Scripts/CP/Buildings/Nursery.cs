using System.Collections.Generic;
using UnityEngine;

public class Nursery : MonoBehaviour
{
    #region Campos

    [Header("Capacidad de enfermeras")]
    [SerializeField, Min(1)] private int maxNurses = 2;
    [SerializeField, Tooltip("Puntos donde esperará cada enfermera asignada (en orden).")]
    private Transform[] receptionPoints;

    [Header("Pacientes y camillas")]
    public Queue<Plant> clients = new Queue<Plant>();
    public List<Bed> emptyBeds = new List<Bed>();

    private readonly List<MalaHierbaEnfermera> _assignedNurses = new List<MalaHierbaEnfermera>();

    #endregion

    #region Propiedades

    public int MaxNurses => maxNurses;
    public int AssignedCount => _assignedNurses.Count;
    public bool HasNurseSlot => _assignedNurses.Count < maxNurses;
    public IReadOnlyList<MalaHierbaEnfermera> AssignedNurses => _assignedNurses;

    #endregion

    #region API pública

    public void Encolar(Plant planta) => clients.Enqueue(planta);

    public Transform GetNextReceptionPoint()
    {
        if (receptionPoints == null || receptionPoints.Length == 0) return transform;
        int index = Mathf.Clamp(_assignedNurses.Count, 0, receptionPoints.Length - 1);
        return receptionPoints[index] != null ? receptionPoints[index] : transform;
    }

    public bool TryAssignNurse(GameObject nursePrefab, out MalaHierbaEnfermera spawnedNurse)
    {
        spawnedNurse = null;
        if (!HasNurseSlot || nursePrefab == null) return false;

        Transform spawnPoint = GetNextReceptionPoint();

        // Instanciar la enfermera como hija de esta farmacia
        GameObject nurseObj = Instantiate(nursePrefab, spawnPoint.position, spawnPoint.rotation, transform);

        if (nurseObj.TryGetComponent(out spawnedNurse))
        {
            spawnedNurse.AsignarRecepcion(spawnPoint);
            _assignedNurses.Add(spawnedNurse);
            return true;
        }

        // Si el prefab no tuviera MalaHierbaEnfermera, igualmente se guarda el hueco
        return false;
    }

    #endregion
}