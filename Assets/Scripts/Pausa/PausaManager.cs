using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class PausaManager : MonoBehaviour
{
    [Header("Paneles")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private SettingsMenu settingsMenu;

    [Header("Tecla de pausa")]
    [SerializeField] private Key pauseKey = Key.Escape;
    [SerializeField] private bool gamepad = true;

    [Header("Primer seleccionado")]
    [SerializeField] private GameObject primerSeleccionado;
    [SerializeField] private GameObject volverAjustes;

    [Header("Escenas")]
    [SerializeField] private string seleccionpersonajes = "";
    [SerializeField] private string plazaScene = "";

    private bool _pausado;
    private bool _enAjustes;

    private void Awake()
    {
        Time.timeScale = 1f;
        if (pausePanel != null) pausePanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
    }

    private void OnDisable()
    {
        Time.timeScale = 1f;
    }

    private void Update()
    {
        bool keyPressed = Keyboard.current != null && Keyboard.current[pauseKey].wasPressedThisFrame;
        bool startPressed = gamepad && Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;

        if (!keyPressed && !startPressed) return;

        if (!_pausado)
        {
            OpenPause();
        }
        else if (_enAjustes)
        {
            CloseSettings();
        }
        else
        {
            Resume();
        }
    }

    public void OpenPause()
    {
        _pausado = true;
        _enAjustes = false;
        Time.timeScale = 0f;

        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(true);

        SetSelected(primerSeleccionado);
    }

    public void Resume()
    {
        _pausado = false;
        _enAjustes = false;
        Time.timeScale = 1f;

        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(false);

        SetSelected(null);
    }

    public void OpenSettings()
    {
        _pausado = true;
        _enAjustes = true;
        Time.timeScale = 0f;

        if (pausePanel != null) pausePanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(true);

        if (settingsMenu != null)
            settingsMenu.OpenSettings();
    }

    public void CloseSettings()
    {
        if (settingsMenu != null)
            settingsMenu.CloseSettingsDiscard();
        else if (settingsPanel != null)
            settingsPanel.SetActive(false);

        _enAjustes = false;
        if (pausePanel != null) pausePanel.SetActive(true);

        SetSelected(volverAjustes);
    }

    public void RestartMatch()
    {
        Time.timeScale = 1f;
        Scene current = SceneManager.GetActiveScene();
        SceneManager.LoadScene(current.buildIndex);
    }

    public void GoToCharacterSelect()
    {
        if (string.IsNullOrWhiteSpace(seleccionpersonajes))
        {
            return;
        }

        Time.timeScale = 1f;
        PlazaEntryRequest.Request(PlazaEntryDestination.CharacterSelect);
        SceneManager.LoadScene(seleccionpersonajes);
    }

    public void GoToPlaza()
    {
        if (string.IsNullOrWhiteSpace(plazaScene))
        {
            return;
        }

        Time.timeScale = 1f;
        SceneManager.LoadScene(plazaScene);
    }

    private static void SetSelected(GameObject target)
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(target);
    }
}