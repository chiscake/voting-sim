using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds Voting Sim UI Kit theme/prefabs and migrates in-scope screens (Character Creation, phone, HUD).
/// Menu: Voting Sim → UI Kit → Bootstrap And Migrate
/// Batch: -executeMethod UiKitBootstrap.BootstrapBatch
/// Out of scope: main menu, ballot (world paper later).
/// </summary>
public static class UiKitBootstrap
{
    const string ThemePath = "Assets/UI/Theme/VsUiThemeLight.asset";
    const string PrefabsDir = "Assets/Prefabs/UI";
    const string SpritesDir = "Assets/UI/Sprites";
    const string RoundedSpritePath = SpritesDir + "/T_UiRounded9Slice.png";
    const string KeySquareSpritePath = SpritesDir + "/T_UiKeySquare9Slice.png";
    const string PillSpritePath = SpritesDir + "/T_UiPill9Slice.png";

    const string CharacterCreationScenePath = "Assets/Scenes/CharacterCreationScene.unity";
    const string PhoneCanvasPath = "Assets/Prefabs/PhoneUI/PhoneCanvas.prefab";
    const string PlayerHudPath = "Assets/Prefabs/PlayerHUD.prefab";
    const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
    const string SlotUiPath = "Assets/Prefabs/SlotUI.prefab";
    const string FeedCardPath = "Assets/Prefabs/Candidates/CandidateFeedCard.prefab";
    const string IntroCardPath = "Assets/Prefabs/Candidates/IntroFeedCard.prefab";

    [MenuItem("Voting Sim/UI Kit/Bootstrap And Migrate")]
    public static void BootstrapFromMenu()
    {
        Debug.Log(Bootstrap());
    }

    public static void BootstrapBatch()
    {
        string result = Bootstrap();
        Debug.Log(result);
        EditorApplication.Exit(result.StartsWith("OK:") ? 0 : 1);
    }

    public static string Bootstrap()
    {
        EnsureFolders();

        string fontResult = NunitoTmpFontBuilder.Build();
        if (!fontResult.StartsWith("OK:"))
            return fontResult;

        Sprite rounded = CreateOrLoadRoundedSprite(RoundedSpritePath, 64, 16);
        Sprite keySquare = CreateOrLoadRoundedSprite(KeySquareSpritePath, 64, 12);
        Sprite pill = CreateOrLoadPillSprite(PillSpritePath, 128);
        VsUiTheme theme = CreateOrUpdateTheme(rounded, keySquare, pill);

        CreateKitPrefabs(theme);
        MigrateCharacterCreation(theme);
        MigratePhoneCanvas(theme);
        MigrateFeedCards(theme);
        MigratePlayerHud(theme);
        MigrateSlotUi(theme);
        WirePlayerKeyHint(theme);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return "OK: UI Kit bootstrapped (Nunito Cyrillic, theme, kit prefabs, Character Creation + phone + HUD migrated).";
    }

    static void EnsureFolders()
    {
        Directory.CreateDirectory("Assets/UI/Theme");
        Directory.CreateDirectory(SpritesDir);
        Directory.CreateDirectory(PrefabsDir);
        Directory.CreateDirectory("Assets/Fonts/Nunito");
        Directory.CreateDirectory("Assets/Scripts/UI");
        AssetDatabase.Refresh();
    }

    static VsUiTheme CreateOrUpdateTheme(Sprite rounded, Sprite keySquare, Sprite pill)
    {
        var theme = AssetDatabase.LoadAssetAtPath<VsUiTheme>(ThemePath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<VsUiTheme>();
            AssetDatabase.CreateAsset(theme, ThemePath);
        }

        theme.roundedSprite = rounded;
        theme.keySquareSprite = keySquare;
        theme.pillSprite = pill;
        theme.fontDisplay = NunitoTmpFontBuilder.Load("Nunito SDF ExtraBold");
        theme.fontH1 = NunitoTmpFontBuilder.Load("Nunito SDF ExtraBold");
        theme.fontH2 = NunitoTmpFontBuilder.Load("Nunito SDF Bold");
        theme.fontBody = NunitoTmpFontBuilder.Load("Nunito SDF SemiBold");
        theme.fontButton = NunitoTmpFontBuilder.Load("Nunito SDF ExtraBold");
        theme.fontCaption = NunitoTmpFontBuilder.Load("Nunito SDF Bold");
        theme.phoneFeedCanvasScale = 1f;
        if (theme.phoneFontScale < 1.01f || theme.phoneFontScale > 2.2f)
            theme.phoneFontScale = 1.5f;
        if (theme.phoneButtonFontScale < 1.01f)
            theme.phoneButtonFontScale = 2.25f;
        theme.MakeActive();
        EditorUtility.SetDirty(theme);
        return theme;
    }

    static Sprite CreateOrLoadRoundedSprite(string path, int size, int cornerRadius)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (existing != null)
            return existing;

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float r = cornerRadius;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float ax = Mathf.Min(x + 0.5f, size - x - 0.5f);
                float ay = Mathf.Min(y + 0.5f, size - y - 0.5f);
                float alpha = 1f;
                if (ax < r && ay < r)
                {
                    float dx = r - ax;
                    float dy = r - ay;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    alpha = Mathf.Clamp01(r - d + 0.5f);
                }

                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.spritePixelsPerUnit = 100f;
        importer.spriteBorder = new Vector4(cornerRadius, cornerRadius, cornerRadius, cornerRadius);
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>
    /// Full white circle with borders at half size — 9-sliced stadium/pill (Figma radius 999).
    /// </summary>
    static Sprite CreateOrLoadPillSprite(string path, int size)
    {
        int border = size / 2;
        bool needsWrite = !File.Exists(path);
        if (needsWrite)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float r = border - 0.5f;
            float cx = (size - 1) * 0.5f;
            float cy = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(r - d + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.spritePixelsPerUnit = 100f;
            importer.spriteBorder = new Vector4(border, border, border, border);
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static void CreateKitPrefabs(VsUiTheme theme)
    {
        SavePrefab(BuildButton(theme, VsButtonVariant.Primary, "Primary"), PrefabsDir + "/VsButton_Primary.prefab");
        SavePrefab(BuildButton(theme, VsButtonVariant.Secondary, "Secondary"), PrefabsDir + "/VsButton_Secondary.prefab");
        SavePrefab(BuildButton(theme, VsButtonVariant.Success, "Success"), PrefabsDir + "/VsButton_Success.prefab");
        SavePrefab(BuildButton(theme, VsButtonVariant.Danger, "Danger"), PrefabsDir + "/VsButton_Danger.prefab");
        SavePrefab(BuildPanel(theme, "VsPanelWindow", true), PrefabsDir + "/VsPanelWindow.prefab");
        SavePrefab(BuildPanel(theme, "VsPanelCard", false), PrefabsDir + "/VsPanelCard.prefab");
        SavePrefab(BuildHudPill(theme), PrefabsDir + "/VsPanelHudPill.prefab");
        SavePrefab(BuildBadge(theme, VsBadgeTone.Blue, "Badge"), PrefabsDir + "/VsBadge.prefab");
        SavePrefab(BuildHotbarSlot(theme), PrefabsDir + "/VsHotbarSlot.prefab");
        SavePrefab(BuildKeyHint(theme), PrefabsDir + "/VsKeyHint.prefab");
        SavePrefab(BuildToggle(theme), PrefabsDir + "/VsToggle.prefab");
        SavePrefab(BuildInputField(theme), PrefabsDir + "/VsInputField.prefab");
    }

    static void SavePrefab(GameObject root, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
    }

    static GameObject BuildButton(VsUiTheme theme, VsButtonVariant variant, string labelText)
    {
        var root = new GameObject("VsButton_" + variant, typeof(RectTransform), typeof(Button), typeof(VsButton));
        var rootRt = root.GetComponent<RectTransform>();
        rootRt.sizeDelta = new Vector2(200f, 52f);

        var lip = CreateImage("Lip", root.transform, theme.roundedSprite, theme.LipColor(variant, false));
        Stretch(lip.rectTransform);

        var face = CreateImage("Face", root.transform, theme.roundedSprite, theme.FaceColor(variant, VsButtonVisualState.Normal));
        Stretch(face.rectTransform);

        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(face.transform, false);
        Stretch(labelGo.GetComponent<RectTransform>());
        var tmp = labelGo.AddComponent<TextMeshProUGUI>();
        tmp.text = labelText;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        var btn = root.GetComponent<Button>();
        btn.targetGraphic = face;
        var vs = root.GetComponent<VsButton>();
        vs.EditorWire(theme, variant, face, lip, tmp, btn);
        return root;
    }

    static GameObject BuildPanel(VsUiTheme theme, string name, bool window)
    {
        var root = new GameObject(name, typeof(RectTransform), typeof(Image));
        root.GetComponent<RectTransform>().sizeDelta = new Vector2(480f, 320f);
        if (window)
            root.AddComponent<VsPanelWindow>().Configure(theme);
        else
            root.AddComponent<VsPanelCard>().Configure(theme);
        return root;
    }

    static GameObject BuildHudPill(VsUiTheme theme)
    {
        var root = new GameObject("VsPanelHudPill", typeof(RectTransform), typeof(Image));
        root.GetComponent<RectTransform>().sizeDelta = new Vector2(220f, 53f);
        root.AddComponent<VsPanelHudPill>().Configure(theme);
        return root;
    }

    static GameObject BuildBadge(VsUiTheme theme, VsBadgeTone tone, string text)
    {
        var root = new GameObject("VsBadge", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        var h = root.GetComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(10, 10, 4, 4);
        h.childAlignment = TextAnchor.MiddleCenter;
        var fitter = root.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(root.transform, false);
        var tmp = labelGo.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        root.AddComponent<VsBadge>().Configure(theme, tone, text);
        return root;
    }

    static GameObject BuildHotbarSlot(VsUiTheme theme)
    {
        var root = new GameObject("VsHotbarSlot", typeof(RectTransform), typeof(Image));
        root.GetComponent<RectTransform>().sizeDelta = new Vector2(100f, 100f);
        var icon = CreateImage("ItemIcon", root.transform, null, Color.white);
        icon.rectTransform.sizeDelta = new Vector2(80f, 80f);
        root.AddComponent<VsHotbarSlot>().Configure(theme);
        return root;
    }

    static GameObject BuildKeyHint(VsUiTheme theme)
    {
        var root = new GameObject("VsKeyHint", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(VsKeyHint));
        var rt = root.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(280f, 53f);
        var fitter = root.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        var keyRoot = new GameObject("Key", typeof(RectTransform), typeof(LayoutElement));
        keyRoot.transform.SetParent(root.transform, false);
        var keyRootRt = keyRoot.GetComponent<RectTransform>();
        keyRootRt.sizeDelta = new Vector2(36f, 40f);

        var lip = CreateImage("KeyLip", keyRoot.transform, theme.keySquareSprite != null ? theme.keySquareSprite : theme.roundedSprite, theme.borderSecondaryLip);
        lip.rectTransform.sizeDelta = new Vector2(36f, 36f);
        lip.raycastTarget = false;
        var face = CreateImage("KeyFace", keyRoot.transform, theme.keySquareSprite != null ? theme.keySquareSprite : theme.roundedSprite, theme.bgSurface);
        face.rectTransform.sizeDelta = new Vector2(36f, 36f);

        var keyLabelGo = new GameObject("KeyLabel", typeof(RectTransform));
        keyLabelGo.transform.SetParent(face.transform, false);
        Stretch(keyLabelGo.GetComponent<RectTransform>());
        var keyTmp = keyLabelGo.AddComponent<TextMeshProUGUI>();
        keyTmp.text = "E";
        keyTmp.alignment = TextAlignmentOptions.Center;
        keyTmp.raycastTarget = false;

        var actionGo = new GameObject("Action", typeof(RectTransform), typeof(LayoutElement));
        actionGo.transform.SetParent(root.transform, false);
        var actionLe = actionGo.GetComponent<LayoutElement>();
        actionLe.preferredHeight = 40f;
        var actionTmp = actionGo.AddComponent<TextMeshProUGUI>();
        actionTmp.text = "Взаимодействовать";
        actionTmp.alignment = TextAlignmentOptions.MidlineLeft;
        actionTmp.raycastTarget = false;

        root.GetComponent<VsKeyHint>().EditorWire(
            theme,
            root.GetComponent<Image>(),
            keyRoot.GetComponent<RectTransform>(),
            face,
            lip,
            keyTmp,
            actionTmp);
        root.GetComponent<VsKeyHint>().SetPrompt("[E] Взаимодействовать");
        return root;
    }

    static GameObject BuildToggle(VsUiTheme theme)
    {
        var root = new GameObject("VsToggle", typeof(RectTransform), typeof(Toggle), typeof(HorizontalLayoutGroup), typeof(VsToggle));
        root.GetComponent<RectTransform>().sizeDelta = new Vector2(220f, 40f);
        var layout = root.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = 10f;
        layout.childAlignment = TextAnchor.MiddleLeft;

        var trackGo = CreateImage("Track", root.transform, theme.roundedSprite, theme.bgMuted).gameObject;
        var trackRt = trackGo.GetComponent<RectTransform>();
        trackRt.sizeDelta = new Vector2(56f, 28f);
        var thumb = CreateImage("Thumb", trackGo.transform, theme.roundedSprite, theme.bgSurface);
        thumb.rectTransform.sizeDelta = new Vector2(22f, 22f);

        var labelGo = new GameObject("Label", typeof(RectTransform));
        labelGo.transform.SetParent(root.transform, false);
        var tmp = labelGo.AddComponent<TextMeshProUGUI>();
        tmp.text = "Toggle";

        var toggle = root.GetComponent<Toggle>();
        toggle.targetGraphic = trackGo.GetComponent<Image>();
        root.GetComponent<VsToggle>().Configure(theme, toggle, trackGo.GetComponent<Image>(), thumb, tmp);
        return root;
    }

    static GameObject BuildInputField(VsUiTheme theme)
    {
        var root = new GameObject("VsInputField", typeof(RectTransform), typeof(Image), typeof(TMP_InputField), typeof(VsInputFieldStyle));
        root.GetComponent<RectTransform>().sizeDelta = new Vector2(280f, 48f);

        var textArea = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
        textArea.transform.SetParent(root.transform, false);
        Stretch(textArea.GetComponent<RectTransform>(), 12f, 0f);

        var placeholderGo = new GameObject("Placeholder", typeof(RectTransform));
        placeholderGo.transform.SetParent(textArea.transform, false);
        Stretch(placeholderGo.GetComponent<RectTransform>());
        var placeholder = placeholderGo.AddComponent<TextMeshProUGUI>();
        placeholder.text = "Enter text...";
        placeholder.fontStyle = FontStyles.Italic;

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(textArea.transform, false);
        Stretch(textGo.GetComponent<RectTransform>());
        var text = textGo.AddComponent<TextMeshProUGUI>();

        var input = root.GetComponent<TMP_InputField>();
        input.textViewport = textArea.GetComponent<RectTransform>();
        input.textComponent = text;
        input.placeholder = placeholder;
        input.targetGraphic = root.GetComponent<Image>();
        root.GetComponent<VsInputFieldStyle>().Configure(theme);
        return root;
    }

    static Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
        image.color = color;
        return image;
    }

    static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padX, padY);
        rt.offsetMax = new Vector2(-padX, -padY);
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    static void MigrateCharacterCreation(VsUiTheme theme)
    {
        var scene = EditorSceneManager.OpenScene(CharacterCreationScenePath, OpenSceneMode.Single);
        var canvas = Object.FindAnyObjectByType<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[UiKitBootstrap] CharacterCreation Canvas missing.");
            return;
        }

        // Soft paper backdrop behind existing form.
        EnsureNamedChild(canvas.transform, "KitBackdrop", out var backdropRt);
        var backdropImage = backdropRt.GetComponent<Image>() ?? backdropRt.gameObject.AddComponent<Image>();
        // Keep the overlay transparent so the 3D character preview stays visible.
        Color backdrop = theme.bgCanvas;
        backdrop.a = 0f;
        backdropImage.color = backdrop;
        backdropImage.raycastTarget = false;
        Stretch(backdropRt);
        backdropRt.SetAsFirstSibling();

        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1200);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
        }

        EnsureNamedChild(canvas.transform, "FormWindow", out var windowRt);
        var windowImage = windowRt.GetComponent<Image>() ?? windowRt.gameObject.AddComponent<Image>();
        var panel = windowRt.GetComponent<VsPanelWindow>() ?? windowRt.gameObject.AddComponent<VsPanelWindow>();
        panel.Configure(theme);

        // Reparent form controls into the window if they are direct canvas children.
        ReparentIfFound(canvas.transform, windowRt, "LastName");
        ReparentIfFound(canvas.transform, windowRt, "FirstName");
        ReparentIfFound(canvas.transform, windowRt, "Sex");
        ReparentIfFound(canvas.transform, windowRt, "DoneButton");

        var uiLayout = canvas.GetComponent<VsCharacterCreationUILayout>()
            ?? canvas.gameObject.AddComponent<VsCharacterCreationUILayout>();
        uiLayout.EditorApply(theme);

        RestyleButton(FindDeep(canvas.transform, "PreviousButton"), theme, VsButtonVariant.Secondary, "Назад");
        RestyleButton(FindDeep(canvas.transform, "NextButton"), theme, VsButtonVariant.Secondary, "Вперёд");
        RestyleButton(FindDeep(canvas.transform, "DoneButton"), theme, VsButtonVariant.Primary, "Готово");

        foreach (var input in Object.FindObjectsByType<TMP_InputField>(FindObjectsInactive.Include))
        {
            var style = input.GetComponent<VsInputFieldStyle>() ?? input.gameObject.AddComponent<VsInputFieldStyle>();
            style.Configure(theme);
        }

        foreach (var tmp in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include))
        {
            if (tmp.GetComponentInParent<Button>() != null)
                continue;
            ApplyBodyFont(tmp, theme, theme.textPrimary);
        }

        var dropdown = Object.FindAnyObjectByType<TMP_Dropdown>();
        if (dropdown != null)
        {
            var img = dropdown.GetComponent<Image>();
            if (img != null)
            {
                img.color = theme.bgSurface;
                if (theme.roundedSprite != null)
                {
                    img.sprite = theme.roundedSprite;
                    img.type = Image.Type.Sliced;
                }
            }

            if (dropdown.captionText is TextMeshProUGUI captionTmp)
                ApplyBodyFont(captionTmp, theme, theme.textPrimary);

            dropdown.options.Clear();
            dropdown.options.Add(new TMP_Dropdown.OptionData("Мужской"));
            dropdown.options.Add(new TMP_Dropdown.OptionData("Женский"));
            dropdown.RefreshShownValue();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static void LayoutFormColumn(RectTransform windowRt, VsUiTheme theme)
    {
        float top = -theme.spaceLg;
        float width = windowRt.sizeDelta.x - theme.spaceLg * 2f;
        PlaceChild(windowRt, "LastName", new Vector2(0.5f, 1f), new Vector2(0f, top), new Vector2(width, 48f));
        top -= 48f + theme.spaceMd;
        PlaceChild(windowRt, "FirstName", new Vector2(0.5f, 1f), new Vector2(0f, top), new Vector2(width, 48f));
        top -= 48f + theme.spaceMd;
        PlaceChild(windowRt, "Sex", new Vector2(0.5f, 1f), new Vector2(0f, top), new Vector2(width, 48f));
        top -= 48f + theme.spaceLg;
        PlaceChild(windowRt, "DoneButton", new Vector2(0.5f, 1f), new Vector2(0f, top), new Vector2(width, 52f));
    }

    static void PlaceChild(RectTransform parent, string childName, Vector2 pivotAnchor, Vector2 anchoredPos, Vector2 size)
    {
        var child = parent.Find(childName) as RectTransform;
        if (child == null)
            return;
        child.SetParent(parent, false);
        child.anchorMin = pivotAnchor;
        child.anchorMax = pivotAnchor;
        child.pivot = new Vector2(0.5f, 1f);
        child.anchoredPosition = anchoredPos;
        child.sizeDelta = size;
    }

    static void ReparentIfFound(Transform fromRoot, Transform toParent, string name)
    {
        var t = fromRoot.Find(name);
        if (t != null)
            t.SetParent(toParent, true);
    }

    static void MigratePhoneCanvas(VsUiTheme theme)
    {
        var root = PrefabUtility.LoadPrefabContents(PhoneCanvasPath);
        try
        {
            var canvas = root.GetComponentInChildren<Canvas>(true);
            var content = FindDeep(root.transform, "Content");
            if (content != null)
            {
                var img = content.GetComponent<Image>() ?? content.gameObject.AddComponent<Image>();
                img.color = theme.bgCanvas;
            }

            var browserFeed = FindDeep(root.transform, "PhonePage_BrowserFeed");
            if (browserFeed != null)
                StyleBrowserFeedHeader(browserFeed.Find("Header"), theme);

            RestyleButton(FindDeep(root.transform, "ResumeButton"), theme, VsButtonVariant.Primary, null);
            RestyleButton(FindDeep(root.transform, "QuitButton"), theme, VsButtonVariant.Danger, null);

            if (canvas != null && canvas.GetComponent<PhoneUiRoot>() == null)
                canvas.gameObject.AddComponent<PhoneUiRoot>();

            var canvasScaler = root.GetComponentInChildren<CanvasScaler>(true);
            if (canvasScaler != null)
            {
                canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                canvasScaler.scaleFactor = 1f;
                canvasScaler.referencePixelsPerUnit = 100f;
            }

            var pausePage = FindDeep(root.transform, "PhonePage_Pause");
            if (pausePage != null)
            {
                var pauseBg = pausePage.GetComponent<Image>() ?? pausePage.gameObject.AddComponent<Image>();
                pauseBg.color = theme.bgCanvas;
                // Must stay false — a full-page raycast target steals phone UI clicks from VsButtons.
                pauseBg.raycastTarget = false;
                var pauseTitle = FindDeep(pausePage, "Title")?.GetComponent<TextMeshProUGUI>();
                if (pauseTitle != null)
                    EnsureTextStyle(pauseTitle, theme, VsTextRole.Display, false);
            }

            // Baked Article placeholders collide with runtime PhoneBrowserFeedUI spawns.
            if (content != null)
            {
                for (int i = content.childCount - 1; i >= 0; i--)
                {
                    var child = content.GetChild(i);
                    if (child.name == "Article" || child.name.StartsWith("Article", System.StringComparison.Ordinal))
                        Object.DestroyImmediate(child.gameObject);
                }
            }

            foreach (var tmp in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (tmp.GetComponentInParent<Button>() != null)
                    continue;
                if (pausePage != null && tmp.transform.IsChildOf(pausePage) && tmp.name == "Title")
                    continue;

                Transform titleHeader = tmp.transform.parent;
                bool isBrowserFeedTitle = browserFeed != null && titleHeader != null &&
                                          titleHeader.name == "Header" && titleHeader.IsChildOf(browserFeed);
                if (isBrowserFeedTitle)
                {
                    EnsureTextStyle(tmp, theme, VsTextRole.H1, false);
                    continue;
                }

                if (tmp.fontSize >= 28f)
                    EnsureTextStyle(tmp, theme, VsTextRole.H1, false);
                else
                    EnsureTextStyle(tmp, theme, VsTextRole.H2, false);
            }

            PrefabUtility.SaveAsPrefabAsset(root, PhoneCanvasPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void StylePhoneHeader(Transform header, VsUiTheme theme)
    {
        if (header == null || theme == null)
            return;

        // Prefer a child chrome Image so we do not fight TMP on the same GameObject.
        var chrome = header.Find("KitChrome") as RectTransform;
        if (chrome == null)
        {
            var go = new GameObject("KitChrome", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            chrome = go.GetComponent<RectTransform>();
            chrome.SetParent(header, false);
            chrome.SetAsFirstSibling();
            Stretch(chrome);
        }

        var img = chrome.GetComponent<Image>();
        if (img == null)
            img = chrome.gameObject.AddComponent<Image>();
        if (img == null)
            return;

        img.color = theme.bgHud;
        if (theme.roundedSprite != null)
        {
            img.sprite = theme.roundedSprite;
            img.type = Image.Type.Sliced;
        }

        foreach (var tmp in header.GetComponentsInChildren<TextMeshProUGUI>(true))
            EnsureTextStyle(tmp, theme, VsTextRole.Body, true);
    }

    /// <summary>
    /// Browser feed uses in-app (light) chrome — not HUD pill header.
    /// </summary>
    static void StyleBrowserFeedHeader(Transform header, VsUiTheme theme)
    {
        if (header == null || theme == null)
            return;

        var chrome = header.Find("KitChrome");
        if (chrome != null)
            chrome.gameObject.SetActive(false);

        foreach (var tmp in header.GetComponentsInChildren<TextMeshProUGUI>(true))
            EnsureTextStyle(tmp, theme, VsTextRole.H1, false);
    }

    static void EnsureTextStyle(TextMeshProUGUI tmp, VsUiTheme theme, VsTextRole role, bool onDark, bool secondary = false)
    {
        if (tmp == null || theme == null)
            return;

        var style = tmp.GetComponent<VsUiTextStyle>() ?? tmp.gameObject.AddComponent<VsUiTextStyle>();
        style.Configure(theme, role, onDark, secondary);
    }

    static void MigrateFeedCards(VsUiTheme theme)
    {
        StyleCardPrefab(FeedCardPath, theme);
        StyleCardPrefab(IntroCardPath, theme);
    }

    static void StyleCardPrefab(string path, VsUiTheme theme)
    {
        if (!File.Exists(path))
            return;
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var card = root.GetComponent<VsPanelCard>() ?? root.AddComponent<VsPanelCard>();
            card.Configure(theme);
            var layout = root.GetComponent<LayoutElement>();
            if (layout != null)
            {
                // Content-sized; phoneFontScale 1.5 keeps name+bio readable without giant rows.
                layout.minHeight = 96f;
                layout.preferredHeight = -1f;
            }

            foreach (var tmp in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                bool isTitle = tmp.name == "Name" || tmp.name == "Title";
                if (isTitle)
                    EnsureTextStyle(tmp, theme, VsTextRole.H1, false);
                else
                    EnsureTextStyle(tmp, theme, VsTextRole.H2, false, secondary: true);
            }

            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void MigratePlayerHud(VsUiTheme theme)
    {
        var root = PrefabUtility.LoadPrefabContents(PlayerHudPath);
        try
        {
            var inventory = FindDeep(root.transform, "InventoryPanel");
            if (inventory != null)
            {
                var pill = inventory.GetComponent<VsPanelHudPill>() ?? inventory.gameObject.AddComponent<VsPanelHudPill>();
                pill.Configure(theme);
                foreach (Transform child in inventory)
                {
                    var slot = child.GetComponent<VsHotbarSlot>() ?? child.gameObject.AddComponent<VsHotbarSlot>();
                    slot.Configure(theme);
                }
            }

            // Replace bare prompt text with KeyHint Variant 1 when missing.
            var prompt = FindDeep(root.transform, "InteractionPromptText");
            Transform keyHintTransform = FindDeep(root.transform, "VsKeyHint");
            if (keyHintTransform == null)
            {
                var hintPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/VsKeyHint.prefab");
                if (hintPrefab != null)
                {
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(hintPrefab, root.transform);
                    instance.name = "VsKeyHint";
                    var rt = instance.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = prompt != null
                        ? ((RectTransform)prompt).anchoredPosition
                        : new Vector2(0f, -120f);
                    keyHintTransform = instance.transform;
                    instance.SetActive(false);
                }
            }

            if (prompt != null)
            {
                // Keep legacy TMP for fallback, but hide it when KeyHint exists.
                var tmp = prompt.GetComponent<TextMeshProUGUI>();
                if (tmp != null)
                    tmp.color = new Color(1f, 1f, 1f, 0f);
            }

            PrefabUtility.SaveAsPrefabAsset(root, PlayerHudPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void MigrateSlotUi(VsUiTheme theme)
    {
        if (!File.Exists(SlotUiPath))
            return;
        var root = PrefabUtility.LoadPrefabContents(SlotUiPath);
        try
        {
            var slot = root.GetComponent<VsHotbarSlot>() ?? root.AddComponent<VsHotbarSlot>();
            slot.Configure(theme);
            PrefabUtility.SaveAsPrefabAsset(root, SlotUiPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void WirePlayerKeyHint(VsUiTheme theme)
    {
        var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            var player = root.GetComponent<PlayerController>();
            // KeyHint lives on PlayerHUD canvas in scene/prefab instances.
            var hint = root.GetComponentInChildren<VsKeyHint>(true);
            if (player != null && hint != null)
                player.EditorSetInteractionKeyHint(hint);

            var hudNested = FindDeep(root.transform, "PlayerHUD");
            if (hudNested != null)
            {
                var nestedHint = hudNested.GetComponentInChildren<VsKeyHint>(true);
                if (nestedHint == null)
                {
                    var hintPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/VsKeyHint.prefab");
                    if (hintPrefab != null)
                    {
                        var instance = (GameObject)PrefabUtility.InstantiatePrefab(hintPrefab, hudNested);
                        instance.name = "VsKeyHint";
                        instance.SetActive(false);
                        nestedHint = instance.GetComponent<VsKeyHint>();
                        nestedHint.Configure(theme);
                    }
                }

                if (player != null && nestedHint != null)
                    player.EditorSetInteractionKeyHint(nestedHint);
            }

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        WireKeyHintInScene("Assets/Scenes/SampleScene.unity", theme);
        WireKeyHintInScene("Assets/Scenes/PollingStation.unity", theme);
    }

    static void WireKeyHintInScene(string scenePath, VsUiTheme theme)
    {
        if (!File.Exists(scenePath))
            return;

        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var player = Object.FindAnyObjectByType<PlayerController>();
        var hint = Object.FindAnyObjectByType<VsKeyHint>(FindObjectsInactive.Include);
        if (hint == null)
        {
            var hud = GameObject.Find("PlayerHUD");
            var hintPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsDir + "/VsKeyHint.prefab");
            if (hud != null && hintPrefab != null)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(hintPrefab, hud.transform);
                instance.name = "VsKeyHint";
                instance.SetActive(false);
                hint = instance.GetComponent<VsKeyHint>();
                hint.Configure(theme);
                var prompt = FindDeep(hud.transform, "InteractionPromptText") as RectTransform;
                var rt = instance.GetComponent<RectTransform>();
                if (prompt != null && rt != null)
                {
                    rt.anchorMin = prompt.anchorMin;
                    rt.anchorMax = prompt.anchorMax;
                    rt.pivot = prompt.pivot;
                    rt.anchoredPosition = prompt.anchoredPosition;
                }
            }
        }

        if (player != null && hint != null)
            player.EditorSetInteractionKeyHint(hint);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static void RestyleButton(Transform buttonTransform, VsUiTheme theme, VsButtonVariant variant, string labelOverride)
    {
        if (buttonTransform == null)
            return;

        var button = buttonTransform.GetComponent<Button>();
        if (button == null)
            return;

        // Ensure Face/Lip hierarchy for tactile lip.
        var face = buttonTransform.Find("Face") as RectTransform;
        Image faceImage;
        if (face == null)
        {
            // Convert existing Image into Face child when possible.
            faceImage = buttonTransform.GetComponent<Image>();
            var faceGo = new GameObject("Face", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            face = faceGo.GetComponent<RectTransform>();
            face.SetParent(buttonTransform, false);
            Stretch(face);
            var newFaceImage = faceGo.GetComponent<Image>();
            if (faceImage != null)
            {
                newFaceImage.sprite = faceImage.sprite;
                newFaceImage.type = faceImage.type;
                newFaceImage.color = faceImage.color;
                Object.DestroyImmediate(faceImage);
            }

            faceImage = newFaceImage;

            // Move existing label under Face.
            var existingLabel = buttonTransform.Find("Text (TMP)") ?? buttonTransform.Find("Label") ?? buttonTransform.Find("Text");
            if (existingLabel != null)
                existingLabel.SetParent(face, false);
        }
        else
        {
            faceImage = face.GetComponent<Image>();
        }

        Image lipImage;
        var lip = buttonTransform.Find("Lip") as RectTransform;
        if (lip == null)
        {
            var lipGo = new GameObject("Lip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            lip = lipGo.GetComponent<RectTransform>();
            lip.SetParent(buttonTransform, false);
            lip.SetAsFirstSibling();
            Stretch(lip);
            lipImage = lipGo.GetComponent<Image>();
        }
        else
        {
            lipImage = lip.GetComponent<Image>();
        }

        if (lipImage != null)
            lipImage.raycastTarget = false;

        var label = buttonTransform.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null && labelOverride != null)
            label.text = labelOverride;

        var vs = buttonTransform.GetComponent<VsButton>() ?? buttonTransform.gameObject.AddComponent<VsButton>();
        vs.EditorWire(theme, variant, faceImage, lipImage, label, button);

        var rt = buttonTransform as RectTransform;
        if (rt != null && rt.sizeDelta.y < 48f)
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, 52f);
    }

    static void ApplyBodyFont(TextMeshProUGUI tmp, VsUiTheme theme, Color color)
    {
        if (tmp == null)
            return;
        if (theme.fontBody != null)
        {
            tmp.font = theme.fontBody;
            tmp.fontSharedMaterial = theme.fontBody.material;
        }

        tmp.color = color;
    }

    static void EnsureNamedChild(Transform parent, string name, out RectTransform rt)
    {
        var existing = parent.Find(name) as RectTransform;
        if (existing != null)
        {
            rt = existing;
            return;
        }

        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        rt = go.GetComponent<RectTransform>();
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name)
            return root;
        foreach (Transform child in root)
        {
            var found = FindDeep(child, name);
            if (found != null)
                return found;
        }

        return null;
    }
}
