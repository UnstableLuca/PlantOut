using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

public class SettingsMenu : MonoBehaviour
{
    private const string QualityModeKey = "settings_quality_mode_index";

    [Serializable]
    public class AudioBusSetting
    {
        public string label = "Bus";
        public string exposedParam = "MasterVol";
        public string prefsKey = "settings_vol_master";
        public Slider slider;
        [Range(0f, 1f)] public float defaultValue = 0.8f;

        [HideInInspector] public float appliedValue;
        [HideInInspector] public float draftValue;
    }

    [Serializable]
    public class QualityPresetMode
    {
        public string modeName = "Rendimiento";
        [Tooltip("Índice exacto dentro de Project Settings > Quality")]
        public int qualityLevelIndex = 0;
        public Sprite previewSprite;
        [TextArea(1, 2)] public string shortDescription;
    }

    [Header("Audio (Orden: canales y Master al final)")]
    [SerializeField] private AudioMixer audioMixer;
    [SerializeField]
    private List<AudioBusSetting> audioBuses = new List<AudioBusSetting>
    {
        new AudioBusSetting { label = "Ambience", exposedParam = "AmbienceVol", prefsKey = "settings_vol_ambience", defaultValue = 0.8f },
        new AudioBusSetting { label = "Music",    exposedParam = "MusicVol",    prefsKey = "settings_vol_music",    defaultValue = 0.8f },
        new AudioBusSetting { label = "SFX",      exposedParam = "SFXVol",      prefsKey = "settings_vol_sfx",      defaultValue = 0.8f },
        new AudioBusSetting { label = "UI",       exposedParam = "UIVol",       prefsKey = "settings_vol_ui",       defaultValue = 0.8f },
        new AudioBusSetting { label = "Voices",   exposedParam = "VoicesVol",   prefsKey = "settings_vol_voices",   defaultValue = 0.8f },
        new AudioBusSetting { label = "Master",   exposedParam = "MasterVol",   prefsKey = "settings_vol_master",   defaultValue = 0.8f },
    };

    [Header("Quality (2 modos: 0 = Rendimiento, 1 = Calidad)")]
    [SerializeField] private TMP_Dropdown qualityDropdown;
    [SerializeField] private Image qualityPreviewImage;
    [SerializeField] private TMP_Text qualityDescriptionText;
    [SerializeField]
    private List<QualityPresetMode> qualityModes = new List<QualityPresetMode>
    {
        new QualityPresetMode { modeName = "Rendimiento", qualityLevelIndex = 0, shortDescription = "Más FPS, menos carga gráfica." },
        new QualityPresetMode { modeName = "Calidad",     qualityLevelIndex = 1, shortDescription = "Mayor detalle visual." }
    };
    [SerializeField] private int defaultModeIndex = 1;

    [Header("Actions")]
    [SerializeField] private Button applyButton;
    [SerializeField] private Button resetDefaultsButton;

    [Header("Navigation")]
    [SerializeField] private PauseController pauseController;
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private GameObject firstSelectedOnOpen;
    [SerializeField] private GameObject returnSelectedOnClose;

    private int _appliedModeIndex;
    private int _draftModeIndex;
    private bool _isSyncingUI;

    private void Awake()
    {
        if (applyButton != null) applyButton.onClick.AddListener(ApplySettings);
        if (resetDefaultsButton != null) resetDefaultsButton.onClick.AddListener(ResetToDefaults);
    }

    private void OnEnable()
    {
        SetupQualityDropdown();
        LoadAppliedFromPrefs();
        CopyAppliedToDraft();
        RefreshUI();
        ApplyRuntimeState();
        RegisterListeners(true);
    }

    private void OnDisable()
    {
        RegisterListeners(false);
    }

    private void RegisterListeners(bool add)
    {
        for (int i = 0; i < audioBuses.Count; i++)
        {
            var bus = audioBuses[i];
            if (bus?.slider == null) continue;

            bus.slider.onValueChanged.RemoveAllListeners();
            if (!add) continue;

            int index = i;
            bus.slider.onValueChanged.AddListener(val => OnDraftBusChanged(index, val));
        }

        if (qualityDropdown != null)
        {
            qualityDropdown.onValueChanged.RemoveListener(OnDraftQualityChanged);
            if (add) qualityDropdown.onValueChanged.AddListener(OnDraftQualityChanged);
        }
    }

    private void SetupQualityDropdown()
    {
        if (qualityDropdown == null || qualityModes == null || qualityModes.Count == 0) return;

        var options = new List<string>(qualityModes.Count);
        foreach (var mode in qualityModes)
            options.Add(mode != null ? mode.modeName : "Modo");

        qualityDropdown.ClearOptions();
        qualityDropdown.AddOptions(options);
    }

    private void LoadAppliedFromPrefs()
    {
        foreach (var bus in audioBuses)
        {
            if (bus == null) continue;
            string key = string.IsNullOrWhiteSpace(bus.prefsKey) ? $"settings_vol_{bus.exposedParam}" : bus.prefsKey;
            bus.appliedValue = Mathf.Clamp01(PlayerPrefs.GetFloat(key, bus.defaultValue));
        }

        int maxMode = Mathf.Max(0, qualityModes.Count - 1);
        int clampedDefault = Mathf.Clamp(defaultModeIndex, 0, maxMode);
        _appliedModeIndex = Mathf.Clamp(PlayerPrefs.GetInt(QualityModeKey, clampedDefault), 0, maxMode);
    }

    private void CopyAppliedToDraft()
    {
        foreach (var bus in audioBuses)
        {
            if (bus == null) continue;
            bus.draftValue = bus.appliedValue;
        }
        _draftModeIndex = _appliedModeIndex;
    }

    private void OnDraftBusChanged(int index, float value)
    {
        if (_isSyncingUI || index < 0 || index >= audioBuses.Count) return;

        var bus = audioBuses[index];
        bus.draftValue = Mathf.Clamp01(value);
        SetMixerVolume(bus.exposedParam, bus.draftValue);
        RefreshApplyInteractable();
    }

    private void OnDraftQualityChanged(int modeIndex)
    {
        if (_isSyncingUI || qualityModes.Count == 0) return;

        _draftModeIndex = Mathf.Clamp(modeIndex, 0, qualityModes.Count - 1);
        RefreshQualityPreview(_draftModeIndex);
        RefreshApplyInteractable();
    }

    public void ApplySettings()
    {
        foreach (var bus in audioBuses)
        {
            if (bus == null) continue;
            bus.appliedValue = bus.draftValue;
            string key = string.IsNullOrWhiteSpace(bus.prefsKey) ? $"settings_vol_{bus.exposedParam}" : bus.prefsKey;
            PlayerPrefs.SetFloat(key, bus.appliedValue);
        }

        _appliedModeIndex = _draftModeIndex;
        PlayerPrefs.SetInt(QualityModeKey, _appliedModeIndex);
        PlayerPrefs.Save();

        ApplyRuntimeState();
        RefreshApplyInteractable();
    }

    public void ResetToDefaults()
    {
        foreach (var bus in audioBuses)
        {
            if (bus == null) continue;
            bus.draftValue = Mathf.Clamp01(bus.defaultValue);
            SetMixerVolume(bus.exposedParam, bus.draftValue);
        }

        int maxMode = Mathf.Max(0, qualityModes.Count - 1);
        _draftModeIndex = Mathf.Clamp(defaultModeIndex, 0, maxMode);

        RefreshUI();
        RefreshApplyInteractable();
    }

    public void DiscardDraftChanges()
    {
        CopyAppliedToDraft();
        RefreshUI();
        ApplyRuntimeState();
        RefreshApplyInteractable();
    }

    private void RefreshUI()
    {
        _isSyncingUI = true;

        foreach (var bus in audioBuses)
        {
            if (bus?.slider != null)
                bus.slider.SetValueWithoutNotify(bus.draftValue);
        }

        if (qualityDropdown != null)
            qualityDropdown.SetValueWithoutNotify(_draftModeIndex);

        RefreshQualityPreview(_draftModeIndex);

        _isSyncingUI = false;
        RefreshApplyInteractable();
    }

    private void RefreshQualityPreview(int modeIndex)
    {
        if (qualityModes == null || qualityModes.Count == 0) return;
        var mode = qualityModes[Mathf.Clamp(modeIndex, 0, qualityModes.Count - 1)];
        if (mode == null) return;

        if (qualityPreviewImage != null)
            qualityPreviewImage.sprite = mode.previewSprite;

        if (qualityDescriptionText != null)
            qualityDescriptionText.text = mode.shortDescription;
    }

    private void RefreshApplyInteractable()
    {
        if (applyButton == null) return;

        bool dirty = _draftModeIndex != _appliedModeIndex;
        if (!dirty)
        {
            foreach (var bus in audioBuses)
            {
                if (bus == null) continue;
                if (!Mathf.Approximately(bus.draftValue, bus.appliedValue))
                {
                    dirty = true;
                    break;
                }
            }
        }

        applyButton.interactable = dirty;
    }

    private void ApplyRuntimeState()
    {
        foreach (var bus in audioBuses)
        {
            if (bus == null) continue;
            SetMixerVolume(bus.exposedParam, bus.appliedValue);
        }

        if (qualityModes != null && qualityModes.Count > 0)
        {
            var mode = qualityModes[Mathf.Clamp(_appliedModeIndex, 0, qualityModes.Count - 1)];
            if (mode != null && QualitySettings.names.Length > 0)
            {
                int level = Mathf.Clamp(mode.qualityLevelIndex, 0, QualitySettings.names.Length - 1);
                QualitySettings.SetQualityLevel(level, true);
            }
        }
    }

    private void SetMixerVolume(string exposedParam, float linearValue)
    {
        if (audioMixer == null || string.IsNullOrEmpty(exposedParam)) return;
        float dB = Mathf.Log10(Mathf.Clamp(linearValue, 0.0001f, 1f)) * 20f;
        if (!audioMixer.SetFloat(exposedParam, dB))
            Debug.LogWarning($"[SettingsMenu] Parámetro no expuesto o mal escrito: {exposedParam}");
    }

    public void OpenSettings()
    {
        if (pauseController != null)
            pauseController.SetSettingsOpen(true);

        if (panelRoot != null)
            panelRoot.SetActive(true);
        else
            gameObject.SetActive(true);

        if (EventSystem.current != null && firstSelectedOnOpen != null)
            EventSystem.current.SetSelectedGameObject(firstSelectedOnOpen);
    }

    public void CloseSettingsDiscard()
    {
        DiscardDraftChanges();
        ClosePanelOnly();
    }

    public void CloseSettingsKeepApplied()
    {
        ClosePanelOnly();
    }

    private void ClosePanelOnly()
    {
        if (panelRoot != null)
            panelRoot.SetActive(false);
        else
            gameObject.SetActive(false);

        if (pauseController != null)
            pauseController.SetSettingsOpen(false);

        if (EventSystem.current != null && returnSelectedOnClose != null)
            EventSystem.current.SetSelectedGameObject(returnSelectedOnClose);
    }
}