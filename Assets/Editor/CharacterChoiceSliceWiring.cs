using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the two exclusive sex buttons of the legacy character creation sandbox
/// (Assets/Scenes/Tests/CharacterCreationScene.unity). Used by <c>UiKitBootstrap</c>.
/// </summary>
public static class CharacterChoiceSliceWiring
{
    private const string PrimaryButtonPrefabPath = "Assets/Prefabs/UI/VsButton_Primary.prefab";
    private const string SecondaryButtonPrefabPath = "Assets/Prefabs/UI/VsButton_Secondary.prefab";
    private const string ThemePath = "Assets/UI/Theme/VsUiThemeLight.asset";

    /// <summary>
    /// Replaces the Sex TMP_Dropdown with two exclusive kit buttons:
    /// MaleSexButton (Мужской) and FemaleSexButton (Женский).
    /// </summary>
    public static void EnsureSexChoiceButtons()
    {
        Transform sex = FindNamedTransform("Sex");
        if (sex == null)
        {
            Debug.LogError("[CharacterChoiceSliceWiring] Sex row not found.");
            return;
        }

        StripDropdownChrome(sex.gameObject);
        ConfigureSexRowLayout(sex);

        EnsureSexButton(sex, "MaleSexButton", PrimaryButtonPrefabPath, VsButtonVariant.Primary, "Мужской");
        EnsureSexButton(sex, "FemaleSexButton", SecondaryButtonPrefabPath, VsButtonVariant.Secondary, "Женский");
        WireSexButtonsOnController();
    }

    private static void WireSexButtonsOnController()
    {
        var controller = Object.FindAnyObjectByType<PassportDeskCharacterCreation>(FindObjectsInactive.Include);
        if (controller == null)
            return;

        var so = new SerializedObject(controller);
        AssignObject(so, "maleSexButton", FindButton("MaleSexButton"));
        AssignObject(so, "femaleSexButton", FindButton("FemaleSexButton"));
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(controller);
    }

    private static void StripDropdownChrome(GameObject sexGo)
    {
        var dropdown = sexGo.GetComponent<TMP_Dropdown>();
        if (dropdown != null)
            Object.DestroyImmediate(dropdown);

        var image = sexGo.GetComponent<Image>();
        if (image != null)
            Object.DestroyImmediate(image);

        for (int i = sexGo.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = sexGo.transform.GetChild(i);
            if (child.name == "MaleSexButton" || child.name == "FemaleSexButton")
                continue;
            Object.DestroyImmediate(child.gameObject);
        }
    }

    private static void ConfigureSexRowLayout(Transform sex)
    {
        var layout = sex.GetComponent<HorizontalLayoutGroup>();
        if (layout == null)
            layout = sex.gameObject.AddComponent<HorizontalLayoutGroup>();

        VsUiTheme theme = AssetDatabase.LoadAssetAtPath<VsUiTheme>(ThemePath);
        float gap = theme != null ? theme.spaceSm : 10f;
        layout.spacing = gap;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;
        layout.padding = new RectOffset(0, 0, 0, 0);

        var le = sex.GetComponent<LayoutElement>();
        if (le == null)
            le = sex.gameObject.AddComponent<LayoutElement>();
        le.minHeight = 52f;
        le.preferredHeight = 52f;
        le.flexibleHeight = 0f;

        EditorUtility.SetDirty(sex.gameObject);
    }

    private static void EnsureSexButton(
        Transform sex,
        string objectName,
        string prefabPath,
        VsButtonVariant variant,
        string label)
    {
        Transform existing = sex.Find(objectName);
        GameObject buttonGo;
        if (existing != null)
        {
            buttonGo = existing.gameObject;
        }
        else
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogError("[CharacterChoiceSliceWiring] Missing " + prefabPath);
                return;
            }

            buttonGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab, sex);
            buttonGo.name = objectName;
        }

        var rt = buttonGo.transform as RectTransform;
        if (rt != null)
        {
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 52f);
        }

        var le = buttonGo.GetComponent<LayoutElement>();
        if (le == null)
            le = buttonGo.AddComponent<LayoutElement>();
        le.minHeight = 52f;
        le.preferredHeight = 52f;
        le.flexibleWidth = 1f;
        le.flexibleHeight = 1f;

        var vs = buttonGo.GetComponent<VsButton>();
        if (vs != null)
        {
            VsUiTheme theme = AssetDatabase.LoadAssetAtPath<VsUiTheme>(ThemePath);
            vs.Configure(theme, variant, label);
            EditorUtility.SetDirty(vs);
        }

        EditorUtility.SetDirty(buttonGo);
    }

    private static Transform FindNamedTransform(string objectName)
    {
        var transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        for (int i = 0; i < transforms.Length; i++)
        {
            if (transforms[i] != null && transforms[i].name == objectName)
                return transforms[i];
        }
        return null;
    }

    private static Button FindButton(string objectName)
    {
        var buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include);
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] != null && buttons[i].gameObject.name == objectName)
                return buttons[i];
        }
        return null;
    }

    private static void AssignObject(SerializedObject so, string propertyName, Object value)
    {
        SerializedProperty prop = so.FindProperty(propertyName);
        if (prop == null)
        {
            Debug.LogError("[CharacterChoiceSliceWiring] Property " + propertyName + " not found.");
            return;
        }
        prop.objectReferenceValue = value;
    }
}
