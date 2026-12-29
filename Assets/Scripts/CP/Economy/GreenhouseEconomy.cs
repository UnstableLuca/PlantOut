using System;
using System.Collections.Generic;
using UnityEngine;

public enum BuildingType { Nursery, Casino, FarmingPlot, Security, Shop }
public enum WorkerType { Nurse, Security, Farmer }

public class GreenhouseEconomy : MonoBehaviour
{
    public static GreenhouseEconomy Instance { get; private set; }

    #region Campos

    [Header("Recursos iniciales")]
    [SerializeField, Tooltip("Monedas con las que empieza el invernadero.")]
    private int monedas = 100;
    [SerializeField, Tooltip("Población inicial (solo cuenta malas hierbas crecidas).")]
    private int poblacion = 0;

    [Header("Reglas de costes")]
    [SerializeField] private int costoFarmaciaBase = 50;
    [SerializeField] private int incrementoFarmacia = 30;
    [SerializeField] private int poblacionFarmaciaBase = 2;
    [SerializeField] private int costoFarmPlot = 20;
    [SerializeField] private int costoSecurity = 70;
    [SerializeField] private int costoCasino = 80;
    [SerializeField] private int costoShopExtra = 60;

    private readonly Dictionary<BuildingType, int> _edificios = new Dictionary<BuildingType, int>();
    private readonly Dictionary<WorkerType, int> _trabajadores = new Dictionary<WorkerType, int>();
    private int _farmersOcupados = 0;

    #endregion

    #region Propiedades y Eventos

    public int Monedas => monedas;
    public int Poblacion => poblacion;
    public int FarmersDisponibles => _trabajadores[WorkerType.Farmer] - _farmersOcupados;

    // Notifica a la UI u otros sistemas cuando cambian monedas, población o cupos
    public event Action OnRecursosCambiados;
    public event Action<BuildingType> OnEdificioConstruido;
    public event Action<WorkerType> OnTrabajadorAsignado;

    #endregion

    #region Ciclo de vida

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        InicializarDiccionarios();
    }

    private void InicializarDiccionarios()
    {
        foreach (BuildingType tipo in Enum.GetValues(typeof(BuildingType)))
            _edificios[tipo] = 0;

        foreach (WorkerType trabajador in Enum.GetValues(typeof(WorkerType)))
            _trabajadores[trabajador] = 0;
    }

    #endregion

    #region Recursos (Monedas y Población)

    public void AñadirMonedas(int cantidad)
    {
        if (cantidad == 0) return;
        monedas = Mathf.Max(0, monedas + cantidad);
        NotificarCambio();
    }

    public void RegistrarMalaHierbaCrecida(int cantidad = 1)
    {
        if (cantidad == 0) return;
        poblacion = Mathf.Max(0, poblacion + cantidad);
        NotificarCambio();
    }

    private void NotificarCambio() => OnRecursosCambiados?.Invoke();

    #endregion

    #region Edificios (Costes, Requisitos y Registro)

    public int GetCantidadEdificios(BuildingType tipo) => _edificios.TryGetValue(tipo, out int n) ? n : 0;

    public int GetCostoEdificio(BuildingType tipo)
    {
        int n = GetCantidadEdificios(tipo);
        return tipo switch
        {
            BuildingType.Shop => n == 0 ? 0 : costoShopExtra,
            BuildingType.Nursery => n == 0 ? costoFarmaciaBase : costoFarmaciaBase + (n * incrementoFarmacia),
            BuildingType.FarmingPlot => costoFarmPlot,
            BuildingType.Security => costoSecurity,
            BuildingType.Casino => costoCasino,
            _ => 50
        };
    }

    public int GetPoblacionRequerida(BuildingType tipo)
    {
        int n = GetCantidadEdificios(tipo);
        return tipo switch
        {
            BuildingType.Shop => n == 0 ? 0 : 3,
            BuildingType.Nursery => n == 0 ? poblacionFarmaciaBase : poblacionFarmaciaBase + (n * 2),
            BuildingType.FarmingPlot => n, // 0, 1, 2, 3...
            BuildingType.Security => 2,
            BuildingType.Casino => 4,
            _ => 0
        };
    }

    public bool PuedeConstruir(BuildingType tipo) =>
        monedas >= GetCostoEdificio(tipo) && poblacion >= GetPoblacionRequerida(tipo);

    public bool TryConstruir(BuildingType tipo)
    {
        if (!PuedeConstruir(tipo)) return false;

        monedas = Mathf.Max(0, monedas - GetCostoEdificio(tipo));
        _edificios[tipo] = GetCantidadEdificios(tipo) + 1;

        OnEdificioConstruido?.Invoke(tipo);
        NotificarCambio();
        return true;
    }

    #endregion

    #region Trabajadores y Plantas Fan

    public int GetCapacidadMaxima(WorkerType trabajador) => trabajador switch
    {
        WorkerType.Nurse => GetCantidadEdificios(BuildingType.Nursery) * 2,  // 2 por farmacia
        WorkerType.Security => GetCantidadEdificios(BuildingType.Security) * 3, // 3 por cuartel
        WorkerType.Farmer => GetCantidadEdificios(BuildingType.Shop) * 2,     // 2 por tienda
        _ => 0
    };

    public int GetTrabajadoresAsignados(WorkerType trabajador) =>
        _trabajadores.TryGetValue(trabajador, out int n) ? n : 0;

    public bool HayHuecoParaTrabajador(WorkerType trabajador) =>
        GetTrabajadoresAsignados(trabajador) < GetCapacidadMaxima(trabajador);

    public bool TryAsignarTrabajador(WorkerType trabajador)
    {
        if (!HayHuecoParaTrabajador(trabajador)) return false;

        _trabajadores[trabajador] = GetTrabajadoresAsignados(trabajador) + 1;
        OnTrabajadorAsignado?.Invoke(trabajador);
        NotificarCambio();
        return true;
    }

    // ---------- Plantas Fan (requieren al menos 1 Farmer libre) ----------

    public bool HayFarmerDisponible() => FarmersDisponibles > 0;

    public bool TryOcuparFarmerEnPlot()
    {
        if (!HayFarmerDisponible()) return false;

        _farmersOcupados++;
        NotificarCambio();
        return true;
    }

    #endregion
}