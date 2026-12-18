using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Imports the 60 Quaternius PlayerVariant_* models as humanoid prefabs,
/// builds Assets/Scenes/CharacterPreview.unity, wires CharacterCreationScene,
/// and configures passport portrait sprites.
/// Menu: Tools → Voting Sim → Build Character Roster
/// </summary>
public static class CharacterRosterBuilder
{
    private const string ModelsDir = "Assets/Art/Quaternius/Characters/Models";
    private const string ArtPrefabsDir = "Assets/Art/Quaternius/Characters/Prefabs";
    private const string PlayerPrefabsDir = "Assets/Prefabs/Characters";
    private const string PortraitDir = "Assets/Sprites/PassportPhoto";
    private const string PreviewScenePath = "Assets/Scenes/CharacterPreview.unity";
    private const string CreationScenePath = "Assets/Scenes/CharacterCreationScene.unity";
    private const string LegacyPreviewScenePath = "Assets/Scenes/Preview/CharactersPreview.unity";

    private static readonly string[] StyleOrder = { "Formal", "SemiFormal", "Casual" };
    private static readonly string[] SexOrder = { "M", "F" };

    private static readonly Regex VariantRegex = new Regex(
        @"^PlayerVariant_(M|F)_(Formal|SemiFormal|Casual)_(\d{2})$",
        RegexOptions.Compiled);

    [MenuItem("Tools/Voting Sim/Build Character Roster")]
    public static void BuildAll()
    {
        string previous = SceneManager.GetActiveScene().path;
        try
        {
            EnsureFolder(PlayerPrefabsDir);
            EnsureFolder(ArtPrefabsDir);

            ForceReimportVariantModels();
            ConfigureHumanoidRigs(ModelsDir);
            ConvertEmbeddedMaterialsToUrpLit(ModelsDir);
            BuildPrefabs();
            ConfigurePortraitSprites();
            BuildPreviewScene();
            WireCharacterCreationScene();
            // Keep legacy preview in sync with art prefabs (optional nicety)
            RebuildLegacyArtPreview();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CharacterRosterBuilder] Roster build complete (60 variants).");
        }
        finally
        {
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous))
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }
    }

    private static List<string> ListVariantModelPaths()
    {
        return AssetDatabase.FindAssets("t:Model", new[] { ModelsDir })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => VariantRegex.IsMatch(Path.GetFileNameWithoutExtension(p)))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ForceReimportVariantModels()
    {
        foreach (string path in ListVariantModelPaths())
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
        AssetDatabase.Refresh();
        Debug.Log($"[CharacterRosterBuilder] Force-reimported {ListVariantModelPaths().Count} variant models.");
    }

    private static void ConfigureHumanoidRigs(string folder)
    {
        foreach (string path in ListVariantModelPaths())
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
                continue;

            bool dirty = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                dirty = true;
            }

            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                dirty = true;
            }

            if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
        }
    }

    private static void ConvertEmbeddedMaterialsToUrpLit(string folder)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[CharacterRosterBuilder] URP Lit shader not found.");
            return;
        }

        int converted = 0;
        foreach (string modelPath in ListVariantModelPaths())
        {
            foreach (Material mat in AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>())
            {
                if (mat.shader == urpLit)
                    continue;

                Color baseColor = Color.white;
                if (mat.HasProperty("_Color"))
                    baseColor = mat.GetColor("_Color");
                else if (mat.HasProperty("_BaseColor"))
                    baseColor = mat.GetColor("_BaseColor");

                mat.shader = urpLit;
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", baseColor);
                if (mat.HasProperty("_Smoothness"))
                    mat.SetFloat("_Smoothness", 0.35f);
                if (mat.HasProperty("_Metallic"))
                    mat.SetFloat("_Metallic", 0f);
                EditorUtility.SetDirty(mat);
                converted++;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[CharacterRosterBuilder] Converted {converted} embedded materials to URP Lit.");
    }

    private static void BuildPrefabs()
    {
        AnimationClip idleClip = FindIdleClip();
        foreach (string modelPath in ListVariantModelPaths())
        {
            string name = Path.GetFileNameWithoutExtension(modelPath);
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelAsset == null)
            {
                Debug.LogError($"[CharacterRosterBuilder] Missing model {modelPath}");
                continue;
            }

            // Art pack prefab (raw model instance)
            SavePrefabInstance(modelAsset, $"{ArtPrefabsDir}/{name}.prefab", name, idleClip);

            // Player-facing prefab used by CharacterCreation carousel
            SavePrefabInstance(modelAsset, $"{PlayerPrefabsDir}/{name}.prefab", name, idleClip);
        }
    }

    private static AnimationClip FindIdleClip()
    {
        string animPath = "Assets/Art/Quaternius/Characters/Animations/Animations.fbx";
        foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(animPath).OfType<AnimationClip>())
        {
            if (clip.name.IndexOf("Idle", StringComparison.OrdinalIgnoreCase) >= 0 &&
                !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                return clip;
        }
        return null;
    }

    private static void SavePrefabInstance(GameObject modelAsset, string prefabPath, string name, AnimationClip idleClip)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
        try
        {
            instance.name = name;
            instance.transform.position = Vector3.zero;
            if (idleClip != null)
            {
                var animator = instance.GetComponentInChildren<Animator>();
                if (animator != null)
                {
                    // Simple runtime override via AnimatorPlayOnEnable helper would need a component;
                    // for preview, bake a default controller if missing.
                    if (animator.runtimeAnimatorController == null)
                    {
                        string controllerPath = $"{ArtPrefabsDir}/CharacterIdle.controller";
                        var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(controllerPath);
                        if (controller == null)
                        {
                            controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPathWithClip(
                                controllerPath, idleClip);
                        }
                        animator.runtimeAnimatorController = controller;
                        animator.applyRootMotion = false;
                        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    }
                }
            }
            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(instance);
        }
    }

    private static void ConfigurePortraitSprites()
    {
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { PortraitDir });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(path);
            if (!VariantRegex.IsMatch(name) && !name.StartsWith("PlayerVariant_", StringComparison.Ordinal))
                continue;

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
                continue;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                dirty = true;
            }

            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                dirty = true;
            }

            if (importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
        }
    }

    private static void BuildPreviewScene()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.52f, 0.54f, 0.58f);

        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.6f;
        light.shadows = LightShadows.None;
        lightGo.transform.rotation = Quaternion.Euler(42f, -30f, 0f);

        var fillGo = new GameObject("Fill Light");
        var fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.55f;
        fill.shadows = LightShadows.None;
        fillGo.transform.rotation = Quaternion.Euler(20f, 140f, 0f);

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(6f, 1f, 5f);
        if (urpLit != null)
        {
            var mr = ground.GetComponent<MeshRenderer>();
            var mat = new Material(urpLit);
            mat.SetColor("_BaseColor", new Color(0.82f, 0.83f, 0.86f));
            mat.SetFloat("_Smoothness", 0.08f);
            EnsureFolder("Assets/Scenes/Preview/Materials");
            string matPath = "Assets/Scenes/Preview/Materials/CharacterPreviewGround_Mat.mat";
            AssetDatabase.CreateAsset(mat, matPath);
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        }

        var root = new GameObject("CharacterRoster");
        float colSpacing = 1.7f;
        float rowSpacing = 2.6f;
        int rowIndex = 0;

        foreach (string style in StyleOrder)
        {
            foreach (string sex in SexOrder)
            {
                var group = new GameObject($"{style}_{sex}");
                group.transform.SetParent(root.transform, false);
                group.transform.position = new Vector3(0f, 0f, rowIndex * rowSpacing);

                var prefabs = LoadOrderedPrefabs(sex, style);
                float startX = -0.5f * (prefabs.Count - 1) * colSpacing;
                for (int i = 0; i < prefabs.Count; i++)
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i]);
                    inst.name = prefabs[i].name;
                    inst.transform.SetParent(group.transform, false);
                    inst.transform.position = new Vector3(startX + i * colSpacing, 0f, group.transform.position.z);
                    inst.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                    SnapBottomToZero(inst);
                }

                rowIndex++;
            }
        }

        // Overview camera looking at the grid
        float gridDepth = (rowIndex - 1) * rowSpacing;
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.fieldOfView = 40f;
        cam.farClipPlane = 100f;
        camGo.transform.position = new Vector3(0f, 4.2f, -8.5f);
        camGo.transform.LookAt(new Vector3(0f, 1.0f, gridDepth * 0.45f));

        // Secondary cameras for style close-ups (disabled)
        AddStyleCamera("Cam_Formal", new Vector3(0f, 1.7f, -4.2f), new Vector3(0f, 1.0f, 0f * rowSpacing));
        AddStyleCamera("Cam_SemiFormal", new Vector3(0f, 1.7f, rowSpacing * 2f - 4.2f), new Vector3(0f, 1.0f, rowSpacing * 2.5f));
        AddStyleCamera("Cam_Casual", new Vector3(0f, 1.7f, rowSpacing * 4f - 4.2f), new Vector3(0f, 1.0f, rowSpacing * 4.5f));

        EditorSceneManager.SaveScene(scene, PreviewScenePath);
        Debug.Log($"[CharacterRosterBuilder] Saved {PreviewScenePath}");
    }

    private static void AddStyleCamera(string name, Vector3 pos, Vector3 lookAt)
    {
        var go = new GameObject(name);
        var cam = go.AddComponent<Camera>();
        cam.enabled = false;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.fieldOfView = 32f;
        go.transform.position = pos;
        go.transform.LookAt(lookAt);
    }

    private static List<GameObject> LoadOrderedPrefabs(string sex, string style)
    {
        var list = new List<GameObject>();
        for (int i = 1; i <= 10; i++)
        {
            string name = $"PlayerVariant_{sex}_{style}_{i:00}";
            string path = $"{PlayerPrefabsDir}/{name}.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
                list.Add(prefab);
            else
                Debug.LogWarning($"[CharacterRosterBuilder] Missing prefab {path}");
        }
        return list;
    }

    private static void WireCharacterCreationScene()
    {
        if (!File.Exists(CreationScenePath))
        {
            Debug.LogError($"[CharacterRosterBuilder] Missing {CreationScenePath}");
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(CreationScenePath, OpenSceneMode.Single);
        var controller = UnityEngine.Object.FindAnyObjectByType<CharacterCreationController>();
        if (controller == null)
        {
            Debug.LogError("[CharacterRosterBuilder] CharacterCreationController not found in scene.");
            return;
        }

        var malePrefabs = new List<GameObject>();
        var femalePrefabs = new List<GameObject>();
        var malePortraits = new List<Sprite>();
        var femalePortraits = new List<Sprite>();

        foreach (string style in StyleOrder)
        {
            for (int i = 1; i <= 10; i++)
            {
                string mName = $"PlayerVariant_M_{style}_{i:00}";
                string fName = $"PlayerVariant_F_{style}_{i:00}";
                malePrefabs.Add(AssetDatabase.LoadAssetAtPath<GameObject>($"{PlayerPrefabsDir}/{mName}.prefab"));
                femalePrefabs.Add(AssetDatabase.LoadAssetAtPath<GameObject>($"{PlayerPrefabsDir}/{fName}.prefab"));
                malePortraits.Add(LoadPortraitSprite(mName));
                femalePortraits.Add(LoadPortraitSprite(fName));
            }
        }

        var so = new SerializedObject(controller);
        AssignObjectArray(so, "malePrefabs", malePrefabs.Cast<UnityEngine.Object>().ToArray());
        AssignObjectArray(so, "femalePrefabs", femalePrefabs.Cast<UnityEngine.Object>().ToArray());
        AssignObjectArray(so, "malePortraits", malePortraits.Cast<UnityEngine.Object>().ToArray());
        AssignObjectArray(so, "femalePortraits", femalePortraits.Cast<UnityEngine.Object>().ToArray());
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[CharacterRosterBuilder] Wired CharacterCreationScene: {malePrefabs.Count} male + {femalePrefabs.Count} female.");
    }

    private static Sprite LoadPortraitSprite(string variantName)
    {
        string path = $"{PortraitDir}/{variantName}.png";
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null)
        {
            // Fallback: any texture at path after sprite import
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null)
                Debug.LogWarning($"[CharacterRosterBuilder] Portrait {path} is not a Sprite yet.");
            else
                Debug.LogWarning($"[CharacterRosterBuilder] Missing portrait {path}");
        }
        return sprite;
    }

    private static void AssignObjectArray(SerializedObject so, string propertyName, UnityEngine.Object[] values)
    {
        SerializedProperty prop = so.FindProperty(propertyName);
        if (prop == null || !prop.isArray)
        {
            Debug.LogError($"[CharacterRosterBuilder] Property {propertyName} not found or not an array.");
            return;
        }

        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    private static void RebuildLegacyArtPreview()
    {
        // Refresh art prefabs listing used by QuaterniusShowcaseBuilder path if present
        if (!AssetDatabase.IsValidFolder("Assets/Scenes/Preview"))
            return;

        // Leave legacy scene rebuild to QuaterniusShowcaseBuilder; no-op here beyond art prefabs.
        _ = LegacyPreviewScenePath;
    }

    private static void SnapBottomToZero(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);

        if (Mathf.Abs(b.min.y) > 0.0001f)
            go.transform.position += new Vector3(0f, -b.min.y, 0f);
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath))
            return;

        string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
        string folderName = Path.GetFileName(assetPath);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);

        AssetDatabase.CreateFolder(parent, folderName);
    }
}
