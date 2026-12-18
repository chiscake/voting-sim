using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Configures Quaternius character rigs, URP nature materials, prefabs,
/// and builds grid preview scenes under Assets/Scenes/Preview/.
/// </summary>
public static class QuaterniusShowcaseBuilder
{
    private const string CharactersRoot = "Assets/Art/Quaternius/Characters";
    private const string CharactersModelsDir = CharactersRoot + "/Models";
    private const string CharactersAnimationsDir = CharactersRoot + "/Animations";
    private const string CharactersPrefabsDir = CharactersRoot + "/Prefabs";

    private const string UsnRoot = "Assets/Art/Quaternius/Nature/UltimateStylizedNature";
    private const string MegaKitRoot = "Assets/Art/Quaternius/Nature/StylizedNatureMegaKit";

    private const string PreviewScenesDir = "Assets/Scenes/Preview";
    private const string CharactersPreviewScenePath = PreviewScenesDir + "/CharactersPreview.unity";
    private const string NaturePreviewScenePath = PreviewScenesDir + "/NaturePreview.unity";

    private sealed class MaterialSpec
    {
        public string MaterialName;
        public string DiffuseTex;
        public string NormalTex;
        public bool AlphaClip;
        public bool DoubleSided;
        public float Smoothness;
    }

    private static readonly MaterialSpec[] UsnMaterialSpecs =
    {
        new MaterialSpec { MaterialName = "BirchTree_Bark", DiffuseTex = "BirchTree_Bark", NormalTex = "BirchTree_Bark_Normal", Smoothness = 0.15f },
        new MaterialSpec { MaterialName = "BirchTree_Leaves", DiffuseTex = "BirchTree_Leaves", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Bush_Leaves", DiffuseTex = "Bush_Leaves", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Flowers", DiffuseTex = "Flowers", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Grass", DiffuseTex = "Grass", AlphaClip = false, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "MapleTree_Bark", DiffuseTex = "MapleTree_Bark", NormalTex = "MapleTree_Bark_Normal", Smoothness = 0.15f },
        new MaterialSpec { MaterialName = "MapleTree_Leaves", DiffuseTex = "MapleTree_Leaves", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "NormalTree_Bark", DiffuseTex = "NormalTree_Bark", NormalTex = "NormalTree_Bark_Normal", Smoothness = 0.15f },
        new MaterialSpec { MaterialName = "NormalTree_Leaves", DiffuseTex = "NormalTree_Leaves", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "PalmTree_Leaves", DiffuseTex = "PalmTree_Leaves", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "PalmTree_Trunk", DiffuseTex = "PalmTree_Trunk", NormalTex = "PalmTree_Trunk_Normal", Smoothness = 0.15f },
        new MaterialSpec { MaterialName = "PineTree_Bark", DiffuseTex = "PineTree_Bark", NormalTex = "PineTree_Bark_Normal", Smoothness = 0.15f },
        new MaterialSpec { MaterialName = "PineTree_Leaves", DiffuseTex = "PineTree_Leaves", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Rock", DiffuseTex = "Rocks", Smoothness = 0.2f },
    };

    private static readonly MaterialSpec[] MegaKitMaterialSpecs =
    {
        new MaterialSpec { MaterialName = "Bark_DeadTree", DiffuseTex = "Bark_DeadTree", NormalTex = "Bark_DeadTree_Normal", Smoothness = 0.15f },
        new MaterialSpec { MaterialName = "Bark_NormalTree", DiffuseTex = "Bark_NormalTree", NormalTex = "Bark_NormalTree_Normal", Smoothness = 0.15f },
        new MaterialSpec { MaterialName = "Bark_TwistedTree", DiffuseTex = "Bark_TwistedTree", NormalTex = "Bark_TwistedTree_Normal", Smoothness = 0.15f },
        new MaterialSpec { MaterialName = "Flowers", DiffuseTex = "Flowers", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Grass", DiffuseTex = "Grass", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Leaves", DiffuseTex = "Leaves", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Leaves_NormalTree", DiffuseTex = "Leaves_NormalTree_C", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Leaves_Pine", DiffuseTex = "Leaf_Pine_C", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Leaves_TwistedTree", DiffuseTex = "Leaves_TwistedTree_C", AlphaClip = true, DoubleSided = true, Smoothness = 0.1f },
        new MaterialSpec { MaterialName = "Mushrooms", DiffuseTex = "Mushrooms", Smoothness = 0.2f },
        new MaterialSpec { MaterialName = "PathRocks", DiffuseTex = "PathRocks_Diffuse", Smoothness = 0.2f },
        new MaterialSpec { MaterialName = "Rocks", DiffuseTex = "Rocks_Diffuse", Smoothness = 0.2f },
    };

    [MenuItem("Tools/Quaternius/Setup Materials & Build Preview Scenes")]
    public static void RunAll()
    {
        string previousScenePath = SceneManager.GetActiveScene().path;
        try
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[QuaterniusShowcaseBuilder] Shader 'Universal Render Pipeline/Lit' not found.");
                return;
            }

            ConfigureHumanoidRigs(CharactersModelsDir);
            ConfigureHumanoidRigs(CharactersAnimationsDir);
            BuildPrefabsFromModels(CharactersModelsDir, CharactersPrefabsDir);

            SetupNaturePack(UsnRoot, UsnMaterialSpecs, urpLit);
            SetupNaturePack(MegaKitRoot, MegaKitMaterialSpecs, urpLit);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EnsureFolder(PreviewScenesDir);
            BuildCharactersPreviewScene(urpLit);
            BuildNaturePreviewScene(urpLit);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[QuaterniusShowcaseBuilder] Completed setup of materials, prefabs, and preview scenes.");
        }
        finally
        {
            if (!string.IsNullOrEmpty(previousScenePath) && File.Exists(previousScenePath))
            {
                EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
            }
        }
    }

    private static void ConfigureHumanoidRigs(string folder)
    {
        if (!AssetDatabase.IsValidFolder(folder))
            return;

        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { folder });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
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

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }
    }

    private static void SetupNaturePack(string packRoot, MaterialSpec[] specs, Shader urpLit)
    {
        string modelsDir = packRoot + "/Models";
        string texturesDir = packRoot + "/Textures";
        string materialsDir = packRoot + "/Materials";
        string prefabsDir = packRoot + "/Prefabs";

        EnsureFolder(materialsDir);
        EnsureFolder(prefabsDir);

        // 1. Mark normal maps as NormalMap texture type
        var texByName = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { texturesDir });
        foreach (string guid in texGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
            {
                var texImporter = AssetImporter.GetAtPath(path) as TextureImporter;
                if (texImporter != null && texImporter.textureType != TextureImporterType.NormalMap)
                {
                    texImporter.textureType = TextureImporterType.NormalMap;
                    texImporter.SaveAndReimport();
                }
            }

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null)
            {
                texByName[name] = tex;
            }
        }

        // 2. Create or update URP/Lit materials
        var matByName = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        foreach (MaterialSpec spec in specs)
        {
            string matPath = $"{materialsDir}/{spec.MaterialName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", spec.Smoothness);
            mat.SetFloat("_Metallic", 0f);

            if (!string.IsNullOrEmpty(spec.DiffuseTex) && texByName.TryGetValue(spec.DiffuseTex, out Texture2D diffTex))
            {
                mat.SetTexture("_BaseMap", diffTex);
            }

            if (!string.IsNullOrEmpty(spec.NormalTex) && texByName.TryGetValue(spec.NormalTex, out Texture2D normTex))
            {
                mat.SetTexture("_BumpMap", normTex);
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.SetTexture("_BumpMap", null);
                mat.DisableKeyword("_NORMALMAP");
            }

            if (spec.AlphaClip)
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", 0.5f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else
            {
                mat.SetFloat("_AlphaClip", 0f);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)RenderQueue.Geometry;
            }

            mat.SetFloat("_Cull", spec.DoubleSided ? 0f : 2f);
            mat.SetFloat("_Surface", 0f);
            EditorUtility.SetDirty(mat);
            matByName[spec.MaterialName] = mat;
        }

        AssetDatabase.SaveAssets();

        // 3. Remap model material slots to URP materials
        string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { modelsDir });
        foreach (string guid in modelGuids)
        {
            string modelPath = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null)
                continue;

            bool remapped = false;
            var embeddedMats = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>().ToList();
            foreach (Material emb in embeddedMats)
            {
                if (matByName.TryGetValue(emb.name, out Material targetMat))
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), emb.name);
                    importer.AddRemap(id, targetMat);
                    remapped = true;
                }
            }

            if (remapped)
            {
                importer.SaveAndReimport();
            }
        }

        // 4. Build prefabs for every model
        BuildPrefabsFromModels(modelsDir, prefabsDir);
    }

    private static void BuildPrefabsFromModels(string modelsDir, string prefabsDir)
    {
        EnsureFolder(prefabsDir);
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { modelsDir });
        foreach (string guid in guids)
        {
            string modelPath = AssetDatabase.GUIDToAssetPath(guid);
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelAsset == null)
                continue;

            string prefabName = Path.GetFileNameWithoutExtension(modelPath);
            string prefabPath = $"{prefabsDir}/{prefabName}.prefab";

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            try
            {
                instance.name = prefabName;
                instance.transform.position = Vector3.zero;
                // Keep the imported root rotation: Ultimate Stylized Nature FBX roots carry the
                // -90 deg X axis conversion (and authored tilts); resetting it lays them on their side.
                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }
    }

    private static void BuildCharactersPreviewScene(Shader urpLit)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SetupLightingAndGround("CharactersGround", 18f, 12f, new Color(0.84f, 0.85f, 0.87f), urpLit);

        var root = new GameObject("Characters");
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { CharactersPrefabsDir });
        var prefabs = prefabGuids
            .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(p => p != null)
            .OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        float spacing = 1.8f;
        float startX = -0.5f * (prefabs.Count - 1) * spacing;
        for (int i = 0; i < prefabs.Count; i++)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i]);
            inst.name = prefabs[i].name;
            inst.transform.SetParent(root.transform, false);
            inst.transform.position = new Vector3(startX + i * spacing, 0f, 0f);
            inst.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            SnapBottomToZero(inst);
        }

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.fieldOfView = 35f;
        camGo.transform.position = new Vector3(0f, 1.55f, -5.8f);
        camGo.transform.LookAt(new Vector3(0f, 1.0f, 0f));

        EditorSceneManager.SaveScene(scene, CharactersPreviewScenePath);
        Debug.Log($"[QuaterniusShowcaseBuilder] Saved {CharactersPreviewScenePath} ({prefabs.Count} characters).");
    }

    private static void BuildNaturePreviewScene(Shader urpLit)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var usnRoot = new GameObject("UltimateStylizedNature");
        Bounds usnBounds = LayoutPrefabsInGrid(
            UsnRoot + "/Prefabs",
            usnRoot.transform,
            origin: Vector3.zero,
            columns: 8,
            minCellSize: 4.5f,
            padding: 1.8f);

        float secondPackZ = usnBounds.max.z + 10f;
        var megaRoot = new GameObject("StylizedNatureMegaKit");
        Bounds megaBounds = LayoutPrefabsInGrid(
            MegaKitRoot + "/Prefabs",
            megaRoot.transform,
            origin: new Vector3(0f, 0f, secondPackZ),
            columns: 8,
            minCellSize: 4.5f,
            padding: 1.8f);

        Bounds total = usnBounds;
        total.Encapsulate(megaBounds);

        float groundW = Mathf.Max(40f, total.size.x + 24f);
        float groundD = Mathf.Max(40f, total.size.z + 24f);
        GameObject ground = SetupLightingAndGround("NatureGround", groundW, groundD, new Color(0.55f, 0.66f, 0.45f), urpLit);
        ground.transform.position = new Vector3(total.center.x, 0f, total.center.z);

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.fieldOfView = 45f;
        cam.farClipPlane = 500f;
        camGo.transform.position = new Vector3(total.center.x, 28f, total.min.z - 22f);
        camGo.transform.LookAt(new Vector3(total.center.x, 2f, total.center.z));

        EditorSceneManager.SaveScene(scene, NaturePreviewScenePath);
        Debug.Log($"[QuaterniusShowcaseBuilder] Saved {NaturePreviewScenePath}.");
    }

    private static Bounds LayoutPrefabsInGrid(
        string prefabsDir,
        Transform parent,
        Vector3 origin,
        int columns,
        float minCellSize,
        float padding)
    {
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { prefabsDir });
        var prefabs = guids
            .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(p => p != null)
            .OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Group by prefix (category) so similar trees/rocks/bushes sit together
        var instances = new List<(GameObject go, Bounds localBounds)>(prefabs.Count);
        foreach (GameObject prefab in prefabs)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = prefab.name;
            inst.transform.SetParent(parent, false);
            inst.transform.position = Vector3.zero;
            Bounds b = CalculateWorldBounds(inst);
            instances.Add((inst, b));
        }

        int rows = Mathf.CeilToInt(instances.Count / (float)columns);
        float zCursor = origin.z;
        Bounds totalBounds = new Bounds(origin, Vector3.zero);
        bool hasTotal = false;

        for (int r = 0; r < rows; r++)
        {
            int rowStart = r * columns;
            int rowCount = Mathf.Min(columns, instances.Count - rowStart);

            float rowDepth = minCellSize;
            for (int c = 0; c < rowCount; c++)
            {
                Bounds b = instances[rowStart + c].localBounds;
                rowDepth = Mathf.Max(rowDepth, b.size.z + padding);
            }

            float xCursor = origin.x;
            for (int c = 0; c < rowCount; c++)
            {
                var item = instances[rowStart + c];
                float cellW = Mathf.Max(minCellSize, item.localBounds.size.x + padding);
                float posX = xCursor + cellW * 0.5f;
                float posZ = zCursor + rowDepth * 0.5f;

                item.go.transform.position = new Vector3(posX, 0f, posZ);
                SnapBottomToZero(item.go);

                Bounds wb = CalculateWorldBounds(item.go);
                if (!hasTotal)
                {
                    totalBounds = wb;
                    hasTotal = true;
                }
                else
                {
                    totalBounds.Encapsulate(wb);
                }

                xCursor += cellW;
            }

            zCursor += rowDepth;
        }

        return totalBounds;
    }

    private static GameObject SetupLightingAndGround(string groundName, float width, float depth, Color groundColor, Shader urpLit)
    {
        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        light.shadows = LightShadows.Soft;
        lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = groundName;
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(width * 0.1f, 1f, depth * 0.1f);

        var renderer = ground.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            string matDir = PreviewScenesDir + "/Materials";
            EnsureFolder(matDir);
            string matPath = $"{matDir}/{groundName}_Mat.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetColor("_BaseColor", groundColor);
            mat.SetFloat("_Smoothness", 0.1f);
            EditorUtility.SetDirty(mat);
            renderer.sharedMaterial = mat;
        }

        return ground;
    }

    private static Bounds CalculateWorldBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(go.transform.position, Vector3.one);

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }
        return b;
    }

    private static void SnapBottomToZero(GameObject go)
    {
        Bounds b = CalculateWorldBounds(go);
        if (Mathf.Abs(b.min.y) > 0.0001f)
        {
            go.transform.position += new Vector3(0f, -b.min.y, 0f);
        }
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath))
            return;

        string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
        string folderName = Path.GetFileName(assetPath);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, folderName);
    }
}
