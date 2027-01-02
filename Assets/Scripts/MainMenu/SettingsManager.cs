using System;
using UnityEngine;
using UnityEngine.UI;

public class SettingsManager : MonoBehaviour
{
    public static SettingsManager Instance;

    [Header("Brightness UI")]
    [SerializeField] private Image brightnessOverlayImage; // Ссылка на черную картинку на этом же Canvas

    public const string MouseSensitivityPrefsKey = "MouseSensitivity";
    public const string FieldOfViewPrefsKey = "FieldOfView";

    /// <summary>Mouse sensitivity multiplier applied to the inspector <c>lookSensitivity</c> of the player.</summary>
    public const float MinMouseSensitivity = 0.25f;
    public const float MaxMouseSensitivity = 2.5f;
    public const float DefaultMouseSensitivity = 1f;

    /// <summary>Base (not zoomed) vertical field of view of the gameplay camera, degrees.</summary>
    public const float MinFieldOfView = 60f;
    public const float MaxFieldOfView = 100f;
    public const float DefaultFieldOfView = 60f;

    /// <summary>Raised after the mouse sensitivity or the base FOV changes.</summary>
    public static event Action ViewSettingsChanged;

    private float currentVolume = 1f;
    private float currentBrightness = 1f;
    private AntiAliasingMode currentAntiAliasing = AntiAliasingApplier.DefaultMode;
    private float currentMouseSensitivity = DefaultMouseSensitivity;
    private float currentFieldOfView = DefaultFieldOfView;

    private void Awake()
    {
        // Паттерн Singleton + DontDestroyOnLoad для всего объекта (включая Canvas)
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject); // Сохраняет сам объект, Canvas и картинку во всех сценах!
            StretchBrightnessOverlay();
            LoadSettings();
        }
        else
        {
            Destroy(gameObject);
            return;
        }
    }

    private void LoadSettings()
    {
        currentVolume = PlayerPrefs.GetFloat("GameVolume", 1f);
        currentBrightness = PlayerPrefs.GetFloat("GameBrightness", 1f);
        currentAntiAliasing = AntiAliasingApplier.LoadMode();
        currentMouseSensitivity = Mathf.Clamp(
            PlayerPrefs.GetFloat(MouseSensitivityPrefsKey, DefaultMouseSensitivity),
            MinMouseSensitivity, MaxMouseSensitivity);
        currentFieldOfView = Mathf.Clamp(
            PlayerPrefs.GetFloat(FieldOfViewPrefsKey, DefaultFieldOfView),
            MinFieldOfView, MaxFieldOfView);

        ApplyVolume(currentVolume);
        ApplyBrightness(currentBrightness);
        ApplyAntiAliasing(currentAntiAliasing);
    }

    public void SetVolume(float value)
    {
        currentVolume = value;
        ApplyVolume(value);
        PlayerPrefs.SetFloat("GameVolume", value);
        PlayerPrefs.Save();
    }

    public void SetBrightness(float value)
    {
        currentBrightness = value;
        ApplyBrightness(value);
        PlayerPrefs.SetFloat("GameBrightness", value);
        PlayerPrefs.Save();
    }

    public void SetAntiAliasing(AntiAliasingMode mode)
    {
        if (!AntiAliasingModeInfo.IsValid(mode))
            mode = AntiAliasingApplier.DefaultMode;

        currentAntiAliasing = mode;
        ApplyAntiAliasing(mode);
        PlayerPrefs.SetInt(AntiAliasingApplier.PrefsKey, (int)mode);
        PlayerPrefs.Save();
    }

    public void SetMouseSensitivity(float value)
    {
        currentMouseSensitivity = Mathf.Clamp(value, MinMouseSensitivity, MaxMouseSensitivity);
        PlayerPrefs.SetFloat(MouseSensitivityPrefsKey, currentMouseSensitivity);
        PlayerPrefs.Save();
        ViewSettingsChanged?.Invoke();
    }

    public void SetFieldOfView(float value)
    {
        currentFieldOfView = Mathf.Clamp(value, MinFieldOfView, MaxFieldOfView);
        PlayerPrefs.SetFloat(FieldOfViewPrefsKey, currentFieldOfView);
        PlayerPrefs.Save();
        ViewSettingsChanged?.Invoke();
    }

    /// <summary>
    /// Multiplier for the player look sensitivity. Read from PlayerPrefs when the scene is played
    /// without a SettingsManager (gameplay scenes started directly in the editor).
    /// </summary>
    public static float GetMouseSensitivityMultiplier()
    {
        if (Instance != null)
            return Instance.currentMouseSensitivity;
        return Mathf.Clamp(
            PlayerPrefs.GetFloat(MouseSensitivityPrefsKey, DefaultMouseSensitivity),
            MinMouseSensitivity, MaxMouseSensitivity);
    }

    /// <summary>
    /// Base FOV chosen by the player, or <paramref name="fallback"/> (the authored camera FOV)
    /// while the setting has never been changed.
    /// </summary>
    public static float GetFieldOfView(float fallback)
    {
        if (Instance != null)
            return Instance.PlayerPrefsHasFieldOfView()
                ? Instance.currentFieldOfView
                : fallback;
        if (!PlayerPrefs.HasKey(FieldOfViewPrefsKey))
            return fallback;
        return Mathf.Clamp(PlayerPrefs.GetFloat(FieldOfViewPrefsKey, fallback), MinFieldOfView, MaxFieldOfView);
    }

    private bool PlayerPrefsHasFieldOfView()
    {
        return PlayerPrefs.HasKey(FieldOfViewPrefsKey);
    }

    private void ApplyVolume(float value)
    {
        AudioListener.volume = value;
    }

    /// <summary>Makes the brightness dimmer cover the whole screen on any aspect ratio.</summary>
    private void StretchBrightnessOverlay()
    {
        if (brightnessOverlayImage == null)
            return;

        RectTransform rt = brightnessOverlayImage.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private void ApplyBrightness(float value)
    {
        if (brightnessOverlayImage != null)
        {
            Color color = brightnessOverlayImage.color;
            // Плавное изменение прозрачности: от 0.8 (темно) до 0 (ярко)
            color.a = Mathf.Lerp(0.8f, 0f, value);
            brightnessOverlayImage.color = color;
        }
    }

    private void ApplyAntiAliasing(AntiAliasingMode mode)
    {
        AntiAliasingApplier.ApplyMode(mode);
    }

    public float GetVolume() => currentVolume;
    public float GetBrightness() => currentBrightness;
    public AntiAliasingMode GetAntiAliasing() => currentAntiAliasing;
    public float GetMouseSensitivity() => currentMouseSensitivity;
    public float GetFieldOfViewSetting() => currentFieldOfView;
}
