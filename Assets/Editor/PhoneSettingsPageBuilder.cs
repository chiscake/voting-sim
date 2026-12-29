using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the shared phone settings page and plugs it into PhoneCanvas: the page itself and
/// the "settings" button of the pause page. Safe to run repeatedly.
/// Menu: Voting Sim → Build Phone Settings Page
/// </summary>
public static class PhoneSettingsPageBuilder
{
    const string PagePath = "Assets/Prefabs/UI/PhonePage_Settings.prefab";
    const string PhoneCanvasPath = "Assets/Prefabs/PhoneUI/PhoneCanvas.prefab";
    const string ThemePath = "Assets/UI/Theme/VsUiThemeLight.asset";
    const string SecondaryButtonPath = "Assets/Prefabs/UI/VsButton_Secondary.prefab";

    [MenuItem("Voting Sim/Build Phone Settings Page")]
    public static void Build()
    {
        var theme = AssetDatabase.LoadAssetAtPath<VsUiTheme>(ThemePath);
        BuildPagePrefab(theme);
        WirePhoneCanvas(theme);
        AssetDatabase.SaveAssets();
    }

    static void BuildPagePrefab(VsUiTheme theme)
    {
        var root = new GameObject("PhonePage_Settings", typeof(RectTransform), typeof(Image), typeof(PhoneSettingsPageUI));
        root.layer = LayerMask.NameToLayer("PhoneUI");
        MainMenuUiBuild.Stretch((RectTransform)root.transform, Vector2.zero, Vector2.one);
        root.GetComponent<Image>().color = theme.bgCanvas;

        TextMeshProUGUI title = MainMenuUiBuild.Text("Title", root.transform, "Настройки", theme.fontH1, 32f,
            new Vector2(0f, 560f), new Vector2(760f, 120f), theme.textPrimary);
        title.gameObject.AddComponent<VsUiTextStyle>().Configure(theme, VsTextRole.H1);

        Slider volume = BuildRow(root.transform, theme, "Volume", "Громкость", PhoneSetting.Volume, 300f);
        BuildRow(root.transform, theme, "Brightness", "Яркость", PhoneSetting.Brightness, 40f);

        var page = root.GetComponent<PhoneSettingsPageUI>();
        Button back = BuildKitButton(root.transform, theme, "BackButton", "Назад", new Vector2(0f, -260f));
        UnityEventTools.AddPersistentListener(back.onClick, page.Back);
        MainMenuUiBuild.Assign(page, "firstSelected", volume);

        PrefabUtility.SaveAsPrefabAsset(root, PagePath);
        Object.DestroyImmediate(root);
    }

    static Slider BuildRow(Transform parent, VsUiTheme theme, string name, string caption, PhoneSetting setting, float y)
    {
        RectTransform row = MainMenuUiBuild.Rect(name + "Row", parent, new Vector2(0f, y), new Vector2(700f, 200f));

        TextMeshProUGUI label = MainMenuUiBuild.Text("Label", row, caption, theme.fontH2, 22f,
            new Vector2(-100f, 50f), new Vector2(500f, 70f), theme.textPrimary, TextAlignmentOptions.Left);
        label.gameObject.AddComponent<VsUiTextStyle>().Configure(theme, VsTextRole.H2);

        TextMeshProUGUI value = MainMenuUiBuild.Text("Value", row, "100%", theme.fontH2, 22f,
            new Vector2(250f, 50f), new Vector2(200f, 70f), theme.textSecondary, TextAlignmentOptions.Right);
        value.gameObject.AddComponent<VsUiTextStyle>().Configure(theme, VsTextRole.H2, false, true);

        RectTransform sliderRect = MainMenuUiBuild.Rect("Slider", row, new Vector2(0f, -40f), new Vector2(700f, 80f));
        var slider = sliderRect.gameObject.AddComponent<Slider>();

        Image background = MainMenuUiBuild.Image("Background", sliderRect, Vector2.zero, Vector2.zero, theme.bgMuted, false);
        MainMenuUiBuild.Stretch(background.rectTransform, new Vector2(0f, 0.3f), new Vector2(1f, 0.7f));
        background.raycastTarget = true;

        RectTransform fillArea = MainMenuUiBuild.Rect("Fill Area", sliderRect, Vector2.zero, Vector2.zero);
        MainMenuUiBuild.Stretch(fillArea, new Vector2(0f, 0.3f), new Vector2(1f, 0.7f));
        Image fill = MainMenuUiBuild.Image("Fill", fillArea, Vector2.zero, Vector2.zero, theme.bgPrimary, false);
        MainMenuUiBuild.Stretch(fill.rectTransform, Vector2.zero, Vector2.one);

        RectTransform handleArea = MainMenuUiBuild.Rect("Handle Slide Area", sliderRect, Vector2.zero, Vector2.zero);
        MainMenuUiBuild.Stretch(handleArea, Vector2.zero, Vector2.one);
        handleArea.offsetMin = new Vector2(40f, 0f);
        handleArea.offsetMax = new Vector2(-40f, 0f);
        Image handle = MainMenuUiBuild.Image("Handle", handleArea, Vector2.zero, new Vector2(80f, 0f), theme.bgPrimaryPressed, false);
        handle.raycastTarget = true;
        VsUiTheme.ApplyRoundedSprite(handle, theme.pillSprite, 40f);
        VsUiTheme.ApplyRoundedSprite(background, theme.pillSprite, 16f);
        VsUiTheme.ApplyRoundedSprite(fill, theme.pillSprite, 16f);

        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.SetValueWithoutNotify(1f);

        var binding = row.gameObject.AddComponent<PhoneSettingSlider>();
        var serialized = new SerializedObject(binding);
        MainMenuUiBuild.Find(serialized, "setting").enumValueIndex = (int)setting;
        MainMenuUiBuild.Find(serialized, "slider").objectReferenceValue = slider;
        MainMenuUiBuild.Find(serialized, "valueLabel").objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return slider;
    }

    static Button BuildKitButton(Transform parent, VsUiTheme theme, string name, string label, Vector2 position)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SecondaryButtonPath);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = name;
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(720f, 110f);
        go.GetComponent<VsButton>().Configure(theme, VsButtonVariant.Secondary, label);
        foreach (Component component in go.GetComponentsInChildren<Component>(true))
            PrefabUtility.RecordPrefabInstancePropertyModifications(component);
        return go.GetComponent<Button>();
    }

    static void WirePhoneCanvas(VsUiTheme theme)
    {
        using (var scope = new PrefabUtility.EditPrefabContentsScope(PhoneCanvasPath))
        {
            GameObject root = scope.prefabContentsRoot;
            var pause = root.GetComponentInChildren<PhonePausePageUI>(true);
            Transform pageHost = pause.transform.parent;

            var existing = root.GetComponentInChildren<PhoneSettingsPageUI>(true);
            if (existing == null)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PagePath);
                var page = (GameObject)PrefabUtility.InstantiatePrefab(prefab, pageHost);
                page.SetActive(false);
            }

            if (pause.transform.Find("SettingsButton") != null)
                return;

            var quit = (RectTransform)pause.transform.Find("QuitButton");
            Vector2 slot = quit.anchoredPosition;
            Button settings = BuildKitButton(pause.transform, theme, "SettingsButton", "Настройки", slot);
            settings.transform.SetSiblingIndex(quit.GetSiblingIndex());
            quit.anchoredPosition = slot + new Vector2(0f, -(quit.sizeDelta.y + 10f));
            UnityEventTools.AddPersistentListener(settings.onClick, pause.OpenSettings);
        }
    }
}
