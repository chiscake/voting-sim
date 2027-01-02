using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum PhoneSetting
{
    Volume,
    Brightness,
    MouseSensitivity,
    FieldOfView
}

/// <summary>
/// One slider row of the phone settings page. A new setting needs an enum value,
/// a case in <see cref="Read"/> / <see cref="Write"/> and a row in the page prefab.
/// </summary>
public class PhoneSettingSlider : MonoBehaviour
{
    [SerializeField] private PhoneSetting setting;
    [SerializeField] private Slider slider;
    [SerializeField] private TMP_Text valueLabel;

    private void OnEnable()
    {
        SettingsManager settings = SettingsManager.Instance;
        // Scenes played directly in the editor have no SettingsManager.
        slider.interactable = settings != null;
        ConfigureRange();
        slider.SetValueWithoutNotify(settings != null ? Read(settings) : DefaultValue());
        ShowValue(slider.value);
        slider.onValueChanged.AddListener(HandleValueChanged);
    }

    private void OnDisable()
    {
        slider.onValueChanged.RemoveListener(HandleValueChanged);
    }

    private void HandleValueChanged(float value)
    {
        if (SettingsManager.Instance != null)
            Write(SettingsManager.Instance, value);
        ShowValue(value);
    }

    private void ConfigureRange()
    {
        switch (setting)
        {
            case PhoneSetting.MouseSensitivity:
                slider.minValue = SettingsManager.MinMouseSensitivity;
                slider.maxValue = SettingsManager.MaxMouseSensitivity;
                slider.wholeNumbers = false;
                break;
            case PhoneSetting.FieldOfView:
                slider.minValue = SettingsManager.MinFieldOfView;
                slider.maxValue = SettingsManager.MaxFieldOfView;
                slider.wholeNumbers = true;
                break;
            default:
                slider.minValue = 0f;
                slider.maxValue = 1f;
                slider.wholeNumbers = false;
                break;
        }
    }

    private float DefaultValue()
    {
        switch (setting)
        {
            case PhoneSetting.MouseSensitivity:
                return SettingsManager.DefaultMouseSensitivity;
            case PhoneSetting.FieldOfView:
                return SettingsManager.DefaultFieldOfView;
            default:
                return 1f;
        }
    }

    private float Read(SettingsManager settings)
    {
        switch (setting)
        {
            case PhoneSetting.MouseSensitivity:
                return settings.GetMouseSensitivity();
            case PhoneSetting.FieldOfView:
                return settings.GetFieldOfViewSetting();
            default:
                return setting == PhoneSetting.Volume ? settings.GetVolume() : settings.GetBrightness();
        }
    }

    private void Write(SettingsManager settings, float value)
    {
        switch (setting)
        {
            case PhoneSetting.MouseSensitivity:
                settings.SetMouseSensitivity(value);
                break;
            case PhoneSetting.FieldOfView:
                settings.SetFieldOfView(value);
                break;
            case PhoneSetting.Brightness:
                settings.SetBrightness(value);
                break;
            default:
                settings.SetVolume(value);
                break;
        }
    }

    private void ShowValue(float value)
    {
        if (valueLabel == null)
            return;

        if (setting == PhoneSetting.FieldOfView)
            valueLabel.text = Mathf.RoundToInt(value) + "°";
        else
            valueLabel.text = Mathf.RoundToInt(value * 100f) + "%";
    }
}
