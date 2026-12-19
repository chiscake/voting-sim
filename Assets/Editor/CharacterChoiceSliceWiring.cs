using System.IO;
using UnityEditor;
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

            Button previousNav = FindButton("PreviousButton");
            Button nextNav = FindButton("NextButton");
            AssignObject(so, "previousButton", previousNav);
            AssignObject(so, "nextButton", nextNav);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(controller);

            // One prefab per sex: carousel is unused for this slice.
            if (previousNav != null)
                previousNav.gameObject.SetActive(false);
            if (nextNav != null)
                nextNav.gameObject.SetActive(false);

            // Overlay canvas backdrop must not hide the 3D preview.
            MakePreviewBackdropTransparent();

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

    private static GameObject LoadPrefab(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"{PlayerPrefabsDir}/{name}.prefab");
    }

    private static Sprite LoadPortrait(string variantName)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>($"{PortraitDir}/{variantName}.png");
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
