using System.Collections;
using UnityEngine;

public class PlazaSpawnPoint : MonoBehaviour
{
    [Header("Destino")]
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private bool copyRotation = true;

   
    private bool skipIfPendingEntryRequest = true;

    private IEnumerator Start()
    {
        if (skipIfPendingEntryRequest && PlazaEntryRequest.PendingDestination != PlazaEntryDestination.None)
            yield break;

        if (spawnPoint == null)
        {
            yield break;
        }

        yield return null;

        GameObject player = GameObject.FindWithTag(playerTag);
        if (player == null)
        {
            yield break;
        }

        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        player.transform.position = spawnPoint.position;
        if (copyRotation)
            player.transform.rotation = spawnPoint.rotation;

        yield return null;

        if (cc != null) cc.enabled = true;
    }
}