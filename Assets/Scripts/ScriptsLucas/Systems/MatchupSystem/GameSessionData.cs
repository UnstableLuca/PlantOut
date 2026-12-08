using UnityEngine;

public class GameSessionData
{
    public static GameObject PlayerLeftPrefab;
    public static GameObject PlayerRightPrefab;

    // Con el domain reload desactivado los estaticos sobreviven entre sesiones de Play en el editor:
    // se limpian al entrar en Play para no cargar luchadores de la prueba anterior
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => ClearSelection();

    public static void ClearSelection()
    {
        PlayerLeftPrefab = null;
        PlayerRightPrefab = null;
    }
}