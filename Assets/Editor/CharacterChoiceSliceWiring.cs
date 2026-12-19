using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Wires CharacterCreationScene to the two VS-27 choice models:
/// PlayerVariant_M_Casual_01 and PlayerVariant_F_Casual_01.
/// Keeps the remaining roster prefabs on disk.
/// Menu: Tools → Voting Sim → Wire Character Choice (two models)
/// Batch: -executeMethod CharacterChoiceSliceWiring.WireBatch
/// </summary>
public static class CharacterChoiceSliceWiring
{
    public const string MalePrefabName = "PlayerVariant_M_Casual_01";
    public const string FemalePrefabName = "PlayerVariant_F_Casual_01";

    private const string PlayerPrefabsDir = "Assets/Prefabs/Characters";
    private const string PortraitDir = "Assets/Sprites/PassportPhoto";
    private const string CreationScenePath = "Assets/Scenes/CharacterCreationScene.unity";
    private const string PrimaryButtonPrefabPath = "Assets/Prefabs/UI/VsButton_Primary.prefab";
    private const string SecondaryButtonPrefabPath = "Assets/Prefabs/UI/VsButton_Secondary.prefab";
    private const string ThemePath = "Assets/UI/Theme/VsUiThemeLight.asset";
    private const string AnimationsPath = "Assets/Art/Quaternius/Characters/Animations/Animations.fbx";
    private const string PreviewIdleControllerPath = "Assets/Art/Quaternius/Characters/Prefabs/CharacterCreationIdle.controller";
    private const string NeutralIdleClipName = "CharacterArmature|Idle_Neutral";

    [MenuItem("Tools/Voting Sim/Wire Character Choice (two models)")]
    public static void WireFromMenu()
    {
        Debug.Log(Wire());
    }

    public static void WireBatch()
    {
        string result = Wire();
        Debug.Log(result);
        if (Application.isBatchMode)
            EditorApplication.Exit(result.StartsWith("OK", System.StringComparison.Ordinal) ? 0 : 1);
    }

    public static string Wire()
    {
        if (!File.Exists(CreationScenePath))
            return "FAIL missing " + CreationScenePath;

        string previous = SceneManager.GetActiveScene().path;
        try
        {
            Scene scene = EditorSceneManager.OpenScene(CreationScenePath, OpenSceneMode.Single);
            var controller = Object.FindAnyObjectByType<CharacterCreationController>(FindObjectsInactive.Include);
            if (controller == null)
                return "FAIL CharacterCreationController not found in " + CreationScenePath;

            GameObject malePrefab = LoadPrefab(MalePrefabName);
            GameObject femalePrefab = LoadPrefab(FemalePrefabName);
            Sprite malePortrait = LoadPortrait(MalePrefabName);
            Sprite femalePortrait = LoadPortrait(FemalePrefabName);
            if (malePrefab == null || femalePrefab == null)
                return "FAIL missing Casual_01 player prefab(s).";
            if (malePortrait == null || femalePortrait == null)
                return "FAIL missing Casual_01 passport portrait(s).";

            var so = new SerializedObject(controller);
            AssignObjectArray(so, "malePrefabs", new Object[] { malePrefab });
            AssignObjectArray(so, "femalePrefabs", new Object[] { femalePrefab });
            AssignObjectArray(so, "malePortraits", new Object[] { malePortrait });
            AssignObjectArray(so, "femalePortraits", new Object[] { femalePortrait });

            EnsureSexChoiceButtons();

            Button previousNav = FindButton("PreviousButton");
            Button nextNav = FindButton("NextButton");
            AssignObject(so, "previousButton", previousNav);
            AssignObject(so, "nextButton", nextNav);
            AssignObject(so, "maleSexButton", FindButton("MaleSexButton"));
            AssignObject(so, "femaleSexButton", FindButton("FemaleSexButton"));
            RuntimeAnimatorController previewIdle = EnsurePreviewIdleController();
            if (previewIdle == null)
                return "FAIL missing Idle_Neutral clip for character-creation preview.";
            AssignObject(so, "previewIdleController", previewIdle);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(controller);

            // One prefab per sex: carousel is unused for this slice.
            if (previousNav != null)
                previousNav.gameObject.SetActive(false);
            if (nextNav != null)
                nextNav.gameObject.SetActive(false);

            // Overlay canvas backdrop must not hide the 3D preview.
            MakePreviewBackdropTransparent();
            ApplyPreviewFraming();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return "OK wired " + MalePrefabName + " + " + FemalePrefabName;
        }
        finally
        {
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous) && previous != CreationScenePath)
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }
    }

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
        var controller = Object.FindAnyObjectByType<CharacterCreationController>(FindObjectsInactive.Include);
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

    /// <summary>
    /// Preview-only idle controller. Shared CharacterIdle stays on Idle_Gun.
    /// </summary>
    private static RuntimeAnimatorController EnsurePreviewIdleController()
    {
        AnimationClip idleClip = FindAnimationClip(NeutralIdleClipName);
        if (idleClip == null)
        {
            Debug.LogError("[CharacterChoiceSliceWiring] Missing clip " + NeutralIdleClipName);
            return null;
        }

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(PreviewIdleControllerPath);
        if (controller == null)
        {
            controller = AnimatorController.CreateAnimatorControllerAtPathWithClip(
                PreviewIdleControllerPath, idleClip);
        }
        else
        {
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState state = machine.defaultState;
            if (state == null && machine.states.Length > 0)
                state = machine.states[0].state;
            if (state != null)
            {
                if (state.motion != idleClip)
                    state.motion = idleClip;
                if (state.name != idleClip.name)
                    state.name = idleClip.name;
                EditorUtility.SetDirty(controller);
            }
        }

        return controller;
    }

    private static AnimationClip FindAnimationClip(string clipName)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(AnimationsPath);
        for (int i = 0; i < assets.Length; i++)
        {
            var clip = assets[i] as AnimationClip;
            if (clip == null || clip.name.StartsWith("__preview__", System.StringComparison.Ordinal))
                continue;
            if (clip.name == clipName || clip.name.EndsWith("|" + clipName, System.StringComparison.Ordinal))
                return clip;
        }
        return null;
    }

    private static GameObject LoadPrefab(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"{PlayerPrefabsDir}/{name}.prefab");
    }

    private static Sprite LoadPortrait(string variantName)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>($"{PortraitDir}/{variantName}.png");
    }

    /// <summary>
    /// Character-select framing: closer than the old wide shot, full body
    /// with head-to-toe margin, preview kept left of the form panel.
    /// </summary>
    private static void ApplyPreviewFraming()
    {
        Transform spawn = FindNamedTransform("ModelSpawnPoint");
        Camera cam = Camera.main;
        if (cam == null)
        {
            var cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include);
            if (cameras.Length > 0)
                cam = cameras[0];
        }

        if (spawn != null)
        {
            spawn.position = new Vector3(-1.85f, 0f, -5f);
            spawn.rotation = Quaternion.Euler(0f, 180f, 0f);
            spawn.localScale = Vector3.one;
            EditorUtility.SetDirty(spawn);
        }

        if (cam != null)
        {
            cam.fieldOfView = 46f;
            cam.nearClipPlane = 0.2f;
            cam.transform.position = new Vector3(-1.48f, 0.92f, -8.05f);
            cam.transform.rotation = Quaternion.identity;
            EditorUtility.SetDirty(cam);
            EditorUtility.SetDirty(cam.transform);
        }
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

    private static void MakePreviewBackdropTransparent()
    {
        var images = Object.FindObjectsByType<UnityEngine.UI.Image>(FindObjectsInactive.Include);
        for (int i = 0; i < images.Length; i++)
        {
            if (images[i] == null || images[i].gameObject.name != "KitBackdrop")
                continue;

            Color c = images[i].color;
            c.a = 0f;
            images[i].color = c;
            images[i].raycastTarget = false;
            EditorUtility.SetDirty(images[i]);
        }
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

    private static void AssignObjectArray(SerializedObject so, string propertyName, Object[] values)
    {
        SerializedProperty prop = so.FindProperty(propertyName);
        if (prop == null || !prop.isArray)
        {
            Debug.LogError("[CharacterChoiceSliceWiring] Property " + propertyName + " not found or not an array.");
            return;
        }

        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }
}
