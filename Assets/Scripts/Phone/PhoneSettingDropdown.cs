using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Anti-aliasing picker row of the phone settings page. Built as a custom popup instead of
/// <c>TMP_Dropdown</c>: the phone input bridge raycasts only the root <c>PhoneCanvas</c>
/// GraphicRaycaster, while TMP_Dropdown creates its list under a nested canvas outside it.
/// </summary>
public class PhoneSettingDropdown : MonoBehaviour
{
    [SerializeField] private Button headerButton;
    [SerializeField] private TMP_Text valueLabel;
    [SerializeField] private RectTransform arrow;
    [SerializeField] private GameObject popup;
    [SerializeField] private Button blockerButton;
    [SerializeField] private Button[] optionButtons;
    [SerializeField] private Image[] optionBackgrounds;
    [SerializeField] private TMP_Text[] optionLabels;
    [SerializeField] private GameObject[] optionChecks;
    [SerializeField] private VsUiTheme theme;

    private AntiAliasingMode _mode = AntiAliasingApplier.DefaultMode;

    public bool IsOpen => popup != null && popup.activeSelf;

    private void Awake()
    {
        if (headerButton != null)
            headerButton.onClick.AddListener(Toggle);
        if (blockerButton != null)
            blockerButton.onClick.AddListener(Close);

        if (optionButtons != null)
        {
            for (int i = 0; i < optionButtons.Length; i++)
            {
                int index = i;
                if (optionButtons[i] != null)
                    optionButtons[i].onClick.AddListener(() => SelectOption(index));
            }
        }
    }

    private void OnEnable()
    {
        Close();

        SettingsManager settings = SettingsManager.Instance;
        // Scenes played directly in the editor have no SettingsManager.
        if (headerButton != null)
            headerButton.interactable = settings != null;

        _mode = settings != null ? settings.GetAntiAliasing() : AntiAliasingApplier.CurrentMode;
        RefreshVisuals();
    }

    private void OnDisable()
    {
        Close();
    }

    private void Toggle()
    {
        if (IsOpen)
        {
            Close();
            return;
        }

        SettingsManager settings = SettingsManager.Instance;
        if (settings == null)
            return;

        _mode = settings.GetAntiAliasing();
        RefreshVisuals();
        SetOpen(true);
    }

    private void Close()
    {
        SetOpen(false);
    }

    private void SetOpen(bool open)
    {
        if (popup != null && popup.activeSelf != open)
            popup.SetActive(open);
        if (arrow != null)
            arrow.localRotation = Quaternion.Euler(0f, 0f, open ? 180f : 0f);
    }

    private void SelectOption(int index)
    {
        if (optionButtons == null || index < 0 || index >= optionButtons.Length)
            return;

        SettingsManager settings = SettingsManager.Instance;
        AntiAliasingMode mode = AntiAliasingModeInfo.All[index];
        if (settings != null)
            settings.SetAntiAliasing(mode);

        _mode = settings != null ? settings.GetAntiAliasing() : AntiAliasingApplier.CurrentMode;
        RefreshVisuals();
        Close();
    }

    private void RefreshVisuals()
    {
        if (valueLabel != null)
            valueLabel.text = AntiAliasingModeInfo.Label(_mode);

        VsUiTheme uiTheme = VsUiTheme.Resolve(theme);
        int selected = (int)_mode;

        if (optionLabels != null)
        {
            for (int i = 0; i < optionLabels.Length; i++)
            {
                if (optionLabels[i] != null)
                    optionLabels[i].text = AntiAliasingModeInfo.Label(AntiAliasingModeInfo.All[i]);
            }
        }

        if (optionBackgrounds != null)
        {
            for (int i = 0; i < optionBackgrounds.Length; i++)
            {
                if (optionBackgrounds[i] != null && uiTheme != null)
                    optionBackgrounds[i].color = i == selected ? uiTheme.bgBadgeBlue : uiTheme.bgSurface;
            }
        }

        if (optionChecks != null)
        {
            for (int i = 0; i < optionChecks.Length; i++)
            {
                if (optionChecks[i] != null)
                    optionChecks[i].SetActive(i == selected);
            }
        }
    }
}
