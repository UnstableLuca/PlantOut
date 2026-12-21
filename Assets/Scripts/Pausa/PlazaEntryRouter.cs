using System.Collections;
using UnityEngine;

public class PlazaEntryRouter : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject[] uiObjectsToHide;

    [Header("Selección de Personajes")]
    [SerializeField] private GameObject characterSelectSpot;
    [SerializeField] private InteractableObject characterSelectInteractable;

    private void Awake()
    {
        if (PlazaEntryRequest.PendingDestination != PlazaEntryDestination.None)
        {
            HideInitialUI();
        }
    }

    private void Start()
    {
        var pending = PlazaEntryRequest.Consume();
        if (pending == PlazaEntryDestination.None) return;

        StartCoroutine(RouteAfterLoadRoutine(pending));
    }

    private IEnumerator RouteAfterLoadRoutine(PlazaEntryDestination dest)
    {
        HideInitialUI();

        if (PlazaManager.Instance != null)
            PlazaManager.Instance.SetState(GameState.PlazaGameplay);

        if (dest == PlazaEntryDestination.CharacterSelect && characterSelectSpot != null)
        {
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null)
            {
                CharacterController cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;

                player.transform.position = characterSelectSpot.transform.position;
                player.transform.rotation = characterSelectSpot.transform.rotation;

                yield return null;
                if (cc != null) cc.enabled = true;
            }
        }

        yield return null;

        if (dest == PlazaEntryDestination.CharacterSelect && characterSelectInteractable != null)
            characterSelectInteractable.TriggerDirectInteraction();
    }

    private void HideInitialUI()
    {
        if (uiObjectsToHide == null) return;

        foreach (var obj in uiObjectsToHide)
        {
            if (obj != null)
                obj.SetActive(false);
        }
    }
}