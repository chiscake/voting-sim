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

    const float DropdownPanelHeight = 448f;
    const float DropdownOptionHeight = 68f;
    const float DropdownOptionSpacing = 4f;
    const float DropdownPanelPadding = 10f;
    // The anti-aliasing row sits near the bottom of the taller card, so its list opens upward.
    const float DropdownPanelBottomY = -335f;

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
        // Transparent so the phone wallpaper shows through; rows and buttons keep their own backgrounds.
        root.GetComponent<Image>().color = new Color(theme.bgCanvas.r, theme.bgCanvas.g, theme.bgCanvas.b, 0f);

        // Same placement and style as the "ПАУЗА" title of the pause page (text stays "Настройки", not uppercased).
        TextMeshProUGUI title = MainMenuUiBuild.Text("Title", root.transform, "Настройки", theme.fontH1, 32f,
            new Vector2(0f, -120f), new Vector2(900f, 120f), theme.textPrimary);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -120f);
        // White: the settings title sits above the card, directly on the phone wallpaper.
        title.gameObject.AddComponent<VsUiTextStyle>().Configure(theme, VsTextRole.Display, true);

        BuildCard(root.transform, theme);

        Slider volume = BuildRow(root.transform, theme, "Volume", "Громкость", PhoneSetting.Volume, 540f);
        BuildRow(root.transform, theme, "Brightness", "Яркость", PhoneSetting.Brightness, 320f);
        BuildRow(root.transform, theme, "MouseSensitivity", "Чувствительность мыши", PhoneSetting.MouseSensitivity, 100f);
        Slider fov = BuildRow(root.transform, theme, "FieldOfView", "Поле зрения (FOV)", PhoneSetting.FieldOfView, -120f);
        fov.transform.parent.Find("Value").GetComponent<TMPro.TMP_Text>().text =
            Mathf.RoundToInt(SettingsManager.DefaultFieldOfView) + "°";

        var page = root.GetComponent<PhoneSettingsPageUI>();
        Button back = BuildKitButton(root.transform, theme, "BackButton", "Назад", new Vector2(0f, -550f));
        UnityEventTools.AddPersistentListener(back.onClick, page.Back);

        // Built after BackButton and before the popup layer so the list draws and raycasts on top.
        BuildAntiAliasingRow(root.transform, theme);
        MainMenuUiBuild.Assign(page, "firstSelected", volume);

        PrefabUtility.SaveAsPrefabAsset(root, PagePath);
        Object.DestroyImmediate(root);
    }

    // White rounded card behind the rows and the Back button; the title stays above it on the wallpaper.
    static void BuildCard(Transform parent, VsUiTheme theme)
    {
        RectTransform card = MainMenuUiBuild.Rect("Card", parent, new Vector2(0f, 5f), new Vector2(780f, 1310f));
        var image = card.gameObject.AddComponent<Image>();
        image.color = theme.bgSurface;
        image.raycastTarget = false;
        VsUiTheme.ApplyRoundedSprite(image, theme.roundedSprite, theme.radiusXl);
        card.SetAsFirstSibling();
    }

    static void BuildAntiAliasingRow(Transform parent, VsUiTheme theme)
    {
        RectTransform row = MainMenuUiBuild.Rect("AntiAliasingRow", parent, new Vector2(0f, -340f), new Vector2(700f, 200f));

        TextMeshProUGUI label = MainMenuUiBuild.Text("Label", row, "Сглаживание", theme.fontH2, 22f,
            new Vector2(-100f, 50f), new Vector2(500f, 70f), theme.textPrimary, TextAlignmentOptions.Left);
        label.gameObject.AddComponent<VsUiTextStyle>().Configure(theme, VsTextRole.H2);

        RectTransform headerRect = MainMenuUiBuild.Rect("HeaderButton", row, new Vector2(0f, -35f), new Vector2(700f, 80f));
        Image headerBackground = headerRect.gameObject.AddComponent<Image>();
        headerBackground.color = theme.bgSurface;
        headerBackground.raycastTarget = true;
        VsUiTheme.ApplyRoundedSprite(headerBackground, theme.roundedSprite, 16f);
        AddOutline(headerRect.gameObject, theme.borderDefault);

        var headerButton = headerRect.gameObject.AddComponent<Button>();
        headerButton.targetGraphic = headerBackground;
        headerButton.transition = Selectable.Transition.ColorTint;
        headerButton.colors = TintColors();

        TextMeshProUGUI valueLabel = MainMenuUiBuild.Text("ValueLabel", headerRect, "MSAA 4x", theme.fontH2, 22f,
            new Vector2(-20f, 0f), new Vector2(580f, 60f), theme.textPrimary, TextAlignmentOptions.Left);
        valueLabel.gameObject.AddComponent<VsUiTextStyle>().Configure(theme, VsTextRole.H2);

        RectTransform arrow = MainMenuUiBuild.Rect("Arrow", headerRect, new Vector2(300f, 0f), new Vector2(40f, 40f));
        BuildChevron(arrow, theme.textSecondary);

        RectTransform layer = MainMenuUiBuild.Rect("DropdownLayer", parent, Vector2.zero, Vector2.zero);
        MainMenuUiBuild.Stretch(layer, Vector2.zero, Vector2.one);

        Image blockerImage = MainMenuUiBuild.Image("Blocker", layer, Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0f), false);
        MainMenuUiBuild.Stretch(blockerImage.rectTransform, Vector2.zero, Vector2.one);
        blockerImage.raycastTarget = true;
        var blockerButton = blockerImage.gameObject.AddComponent<Button>();
        blockerButton.targetGraphic = blockerImage;
        blockerButton.transition = Selectable.Transition.None;

        RectTransform panel = MainMenuUiBuild.Rect("Panel", layer, Vector2.zero, new Vector2(700f, DropdownPanelHeight));
        panel.pivot = new Vector2(0.5f, 0f);
        panel.anchoredPosition = new Vector2(0f, DropdownPanelBottomY);
        Image panelBackground = panel.gameObject.AddComponent<Image>();
        panelBackground.color = theme.bgSurface;
        panelBackground.raycastTarget = true;
        VsUiTheme.ApplyRoundedSprite(panelBackground, theme.roundedSprite, 20f);
        AddOutline(panel.gameObject, theme.borderDefault);

        int count = AntiAliasingModeInfo.All.Length;
        var optionButtons = new Button[count];
        var optionBackgrounds = new Image[count];
        var optionLabels = new TMP_Text[count];
        var optionChecks = new GameObject[count];

        for (int i = 0; i < count; i++)
        {
            AntiAliasingMode mode = AntiAliasingModeInfo.All[i];
            float y = DropdownPanelHeight * 0.5f - DropdownPanelPadding - DropdownOptionHeight * 0.5f
                - i * (DropdownOptionHeight + DropdownOptionSpacing);
            RectTransform optionRect = MainMenuUiBuild.Rect("Option_" + mode, panel, new Vector2(0f, y), new Vector2(680f, DropdownOptionHeight));
            Image optionBackground = optionRect.gameObject.AddComponent<Image>();
            optionBackground.color = theme.bgSurface;
            optionBackground.raycastTarget = true;
            VsUiTheme.ApplyRoundedSprite(optionBackground, theme.roundedSprite, 12f);

            var optionButton = optionRect.gameObject.AddComponent<Button>();
            optionButton.targetGraphic = optionBackground;
            optionButton.transition = Selectable.Transition.ColorTint;
            optionButton.colors = TintColors();

            TextMeshProUGUI optionLabel = MainMenuUiBuild.Text("Label", optionRect, AntiAliasingModeInfo.Label(mode), theme.fontH2, 22f,
                new Vector2(-20f, 0f), new Vector2(560f, 56f), theme.textPrimary, TextAlignmentOptions.Left);
            optionLabel.gameObject.AddComponent<VsUiTextStyle>().Configure(theme, VsTextRole.H2);

            RectTransform check = MainMenuUiBuild.Rect("Check", optionRect, new Vector2(286f, 0f), new Vector2(40f, 40f));
            BuildCheck(check, theme.textBrand);
            check.gameObject.SetActive(false);

            optionButtons[i] = optionButton;
            optionBackgrounds[i] = optionBackground;
            optionLabels[i] = optionLabel;
            optionChecks[i] = check.gameObject;
        }

        var dropdown = row.gameObject.AddComponent<PhoneSettingDropdown>();
        var serialized = new SerializedObject(dropdown);
        MainMenuUiBuild.Find(serialized, "headerButton").objectReferenceValue = headerButton;
        MainMenuUiBuild.Find(serialized, "valueLabel").objectReferenceValue = valueLabel;
        MainMenuUiBuild.Find(serialized, "arrow").objectReferenceValue = arrow;
        MainMenuUiBuild.Find(serialized, "popup").objectReferenceValue = layer.gameObject;
        MainMenuUiBuild.Find(serialized, "blockerButton").objectReferenceValue = blockerButton;
        MainMenuUiBuild.Find(serialized, "theme").objectReferenceValue = theme;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        MainMenuUiBuild.AssignArray(dropdown, "optionButtons", optionButtons);
        MainMenuUiBuild.AssignArray(dropdown, "optionBackgrounds", optionBackgrounds);
        MainMenuUiBuild.AssignArray(dropdown, "optionLabels", optionLabels);
        MainMenuUiBuild.AssignArray(dropdown, "optionChecks", optionChecks);

        layer.gameObject.SetActive(false);
    }

    static void AddOutline(GameObject target, Color color)
    {
        var outline = target.AddComponent<UnityEngine.UI.Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        outline.useGraphicAlpha = true;
    }

    static ColorBlock TintColors()
    {
        return new ColorBlock
        {
            normalColor = Color.white,
            highlightedColor = new Color(0.90f, 0.94f, 1f, 1f),
            pressedColor = new Color(0.80f, 0.87f, 1f, 1f),
            selectedColor = new Color(0.90f, 0.94f, 1f, 1f),
            disabledColor = new Color(0.9f, 0.9f, 0.9f, 0.5f),
            colorMultiplier = 1f,
            fadeDuration = 0.05f
        };
    }

    static void BuildChevron(RectTransform parent, Color color)
    {
        Image left = MainMenuUiBuild.Image("Left", parent, new Vector2(-6.5f, 0f), new Vector2(18f, 5f), color, false);
        left.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -42.7f);
        Image right = MainMenuUiBuild.Image("Right", parent, new Vector2(6.5f, 0f), new Vector2(18f, 5f), color, false);
        right.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 42.7f);
    }

    static void BuildCheck(RectTransform parent, Color color)
    {
        // One outline with round caps and a round outer join, matching the former two straight strokes.
        RectTransform rect = MainMenuUiBuild.Rect("CheckMark", parent, Vector2.zero, parent.sizeDelta);
        var check = rect.gameObject.AddComponent<RoundedCheckGraphic>();
        check.color = color;
        check.raycastTarget = false;
        check.Configure(new Vector2(-12.01f, 6.02f), new Vector2(-4.5f, -6.02f), new Vector2(9.02f, 7.02f), 5f, false);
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
