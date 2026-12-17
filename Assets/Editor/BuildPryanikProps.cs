using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Imports Tula pryanik textures/materials, builds Visual+Colliders wrappers,
/// and places wrapped prizes on PollingStation desks + unwrapped on Home coffee table.
/// Batch: -executeMethod BuildPryanikProps.Build
/// </summary>
public static class BuildPryanikProps
{
    private const string TexDir = "Assets/Art/Shared/Textures";
    private const string MatDir = "Assets/Art/Shared/Materials";
    private const string ModelsDir = "Assets/Art/Shared/Models";
    private const string PrefabDir = "Assets/Art/Shared/Prefabs";
    private const string PollingScene = "Assets/Scenes/PollingStation.unity";
    private const string HomeScene = "Assets/Scenes/Home.unity";

    // Real-world sizes used in Blender (meters).
    private const float UnwrappedDiameter = 0.09f;
    private const float UnwrappedHeight = 0.020f;
    private const float WrappedDiameter = 0.098f;
    private const float WrappedHeight = 0.028f;

    // Desk tabletop (ChairAndSchoolDesk Unity Y ≈ Blender Z max ~0.76).
    private const float PrizeDeskTopY = 0.76f;
    // CoffeeTable collider: center Y=0.2, size Y=0.4 → top at 0.4; mesh X≈0.36.
    private const float CoffeeTableTopY = 0.402f;
    private const float CoffeeTableSurfaceX = 0.36f;

    [MenuItem("Voting Sim/Build Pryanik Props")]
    public static void BuildMenu()
    {
        string result = Build();
        Debug.Log(result);
        EditorUtility.DisplayDialog("Pryanik Props", result, "OK");
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        AssetDatabase.Refresh();

        EnsureFolder(PrefabDir);

        ConfigureTextures(sb);
        CreateMaterials(sb);

        string[] modelPaths =
        {
            ModelsDir + "/Pryanik.fbx",
            ModelsDir + "/PryanikWrapped.fbx"
        };
        foreach (string path in modelPaths)
        {
            if (!System.IO.File.Exists(path))
                return "FAIL missing " + path + "\n" + sb;
            ConfigureModelImporter(path, sb);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            sb.AppendLine("Imported " + path);
        }

        string unwrappedPrefab = CreateWrapper(
            "Pryanik",
            ModelsDir + "/Pryanik.fbx",
            new Vector3(0f, UnwrappedHeight * 0.5f, 0f),
            new Vector3(UnwrappedDiameter, UnwrappedHeight, UnwrappedDiameter),
            sb);
        string wrappedPrefab = CreateWrapper(
            "PryanikWrapped",
            ModelsDir + "/PryanikWrapped.fbx",
            new Vector3(0f, WrappedHeight * 0.5f, 0f),
            new Vector3(WrappedDiameter, WrappedHeight, WrappedDiameter),
            sb);

        PlaceOnPollingStation(wrappedPrefab, sb);
        PlaceOnHome(unwrappedPrefab, sb);

        AssetDatabase.SaveAssets();
        sb.AppendLine("OK unwrapped=" + unwrappedPrefab + " wrapped=" + wrappedPrefab);
        sb.AppendLine(string.Format(
            "Sizes m: unwrapped diam={0:F3} h={1:F3}; wrapped diam={2:F3} h={3:F3}",
            UnwrappedDiameter, UnwrappedHeight, WrappedDiameter, WrappedHeight));
        return sb.ToString();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace("\\", "/");
        string name = System.IO.Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }

    private static void ConfigureTextures(StringBuilder sb)
    {
        ConfigureAlbedo(TexDir + "/T_PryanikGlaze.png", 512, TextureWrapMode.Clamp, sb);
        ConfigureNormal(TexDir + "/T_PryanikGlaze_N.png", 512, sb);
        ConfigureAlbedo(TexDir + "/T_PryanikLabel.png", 1024, TextureWrapMode.Clamp, sb);
    }

    private static void ConfigureAlbedo(string path, int maxSize, TextureWrapMode wrap, StringBuilder sb)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            sb.AppendLine("WARN missing tex " + path);
            return;
        }
        importer.sRGBTexture = true;
        importer.textureType = TextureImporterType.Default;
        importer.wrapMode = wrap;
        importer.maxTextureSize = maxSize;
        importer.anisoLevel = 4;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
        sb.AppendLine("Configured albedo " + path);
    }

    private static void ConfigureNormal(string path, int maxSize, StringBuilder sb)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            sb.AppendLine("WARN missing normal " + path);
            return;
        }
        importer.textureType = TextureImporterType.NormalMap;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.maxTextureSize = maxSize;
        importer.anisoLevel = 4;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
        sb.AppendLine("Configured normal " + path);
    }

    private static void CreateMaterials(StringBuilder sb)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            sb.AppendLine("FAIL URP Lit shader missing");
            return;
        }

        // Glaze
        Material glaze = LoadOrCreateMat(MatDir + "/M_PryanikGlaze.mat", shader, sb);
        glaze.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_PryanikGlaze.png"));
        glaze.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_PryanikGlaze_N.png"));
        glaze.EnableKeyword("_NORMALMAP");
        glaze.SetFloat("_Smoothness", 0.45f);
        glaze.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(glaze);

        // Label
        Material label = LoadOrCreateMat(MatDir + "/M_PryanikLabel.mat", shader, sb);
        label.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_PryanikLabel.png"));
        label.SetFloat("_Smoothness", 0.3f);
        label.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(label);

        // Cellophane — transparent like M_Glass / M_FrostedGlass
        Material cello = LoadOrCreateMat(MatDir + "/M_PryanikCellophane.mat", shader, sb);
        cello.SetColor("_BaseColor", new Color(0.95f, 0.95f, 0.9f, 0.22f));
        cello.SetFloat("_Surface", 1f); // Transparent
        cello.SetFloat("_Blend", 0f);
        cello.SetFloat("_Smoothness", 0.85f);
        cello.SetFloat("_Metallic", 0f);
        cello.SetFloat("_Cutoff", 0.5f);
        cello.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        cello.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        cello.renderQueue = (int)RenderQueue.Transparent;
        cello.SetOverrideTag("RenderType", "Transparent");
        cello.SetInt("_SrcBlend", (int)BlendMode.One);
        cello.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        cello.SetInt("_ZWrite", 0);
        cello.doubleSidedGI = true;
        EditorUtility.SetDirty(cello);

        AssetDatabase.SaveAssets();
        sb.AppendLine("Materials ready");
    }

    private static Material LoadOrCreateMat(string path, Shader shader, StringBuilder sb)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            sb.AppendLine("Created " + path);
        }
        else
        {
            sb.AppendLine("Updated " + path);
        }
        return mat;
    }

    private static void ConfigureModelImporter(string path, StringBuilder sb)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null)
            return;
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.SaveAndReimport();
        sb.AppendLine("ModelImporter " + path);
    }

    private static string CreateWrapper(
        string name,
        string fbxPath,
        Vector3 colliderCenter,
        Vector3 colliderSize,
        StringBuilder sb)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbx == null)
            throw new System.InvalidOperationException("FBX missing " + fbxPath);

        var root = new GameObject(name);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        GameObject visualInstance = PrefabUtility.InstantiatePrefab(fbx, visual.transform) as GameObject;
        if (visualInstance != null)
        {
            visualInstance.name = name;
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.identity;
            visualInstance.transform.localScale = Vector3.one;
        }

        var colliders = new GameObject("Colliders");
        colliders.transform.SetParent(root.transform, false);
        var body = new GameObject("Body");
        body.transform.SetParent(colliders.transform, false);
        var bc = body.AddComponent<BoxCollider>();
        bc.center = colliderCenter;
        bc.size = colliderSize;

        string prefabPath = PrefabDir + "/" + name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        sb.AppendLine("Wrote " + prefabPath);
        return prefabPath;
    }

    private static void PlaceOnPollingStation(string wrappedPrefabPath, StringBuilder sb)
    {
        var scene = EditorSceneManager.OpenScene(PollingScene, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            sb.AppendLine("FAIL open PollingStation");
            return;
        }

        // Remove prior placements
        RemoveNamedRoots(new[] { "PryanikWrapped", "PryanikPrizes" }, sb);

        Transform prize = FindNamed("Prize");
        if (prize == null)
        {
            sb.AppendLine("FAIL Prize root missing");
            return;
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(wrappedPrefabPath);
        var cluster = new GameObject("PryanikPrizes");
        cluster.transform.SetParent(prize, false);
        cluster.transform.localPosition = Vector3.zero;

        // Two desks under Prize: Desk at local (0,0,0), Desk (1) at (0,0,1.21), both yaw 90°.
        // Scatter wrapped packs on each tabletop.
        var layouts = new List<(Vector3 localPos, float yawDeg)>
        {
            // Desk 0 (local z≈0) — grid on tabletop
            (new Vector3(-0.25f, PrizeDeskTopY, -0.15f), 12f),
            (new Vector3(-0.12f, PrizeDeskTopY, -0.18f), -8f),
            (new Vector3(0.02f, PrizeDeskTopY, -0.14f), 25f),
            (new Vector3(0.15f, PrizeDeskTopY, -0.20f), -18f),
            (new Vector3(-0.20f, PrizeDeskTopY, 0.05f), 5f),
            (new Vector3(-0.05f, PrizeDeskTopY, 0.08f), -30f),
            (new Vector3(0.10f, PrizeDeskTopY, 0.02f), 40f),
            (new Vector3(0.22f, PrizeDeskTopY, 0.10f), -5f),
            // Desk 1 at local z=1.21
            (new Vector3(-0.22f, PrizeDeskTopY, 1.21f - 0.16f), 15f),
            (new Vector3(-0.08f, PrizeDeskTopY, 1.21f - 0.12f), -22f),
            (new Vector3(0.06f, PrizeDeskTopY, 1.21f - 0.18f), 8f),
            (new Vector3(0.18f, PrizeDeskTopY, 1.21f - 0.08f), -12f),
            (new Vector3(-0.15f, PrizeDeskTopY, 1.21f + 0.06f), 28f),
            (new Vector3(0.00f, PrizeDeskTopY, 1.21f + 0.10f), -6f),
            (new Vector3(0.14f, PrizeDeskTopY, 1.21f + 0.04f), 18f),
            (new Vector3(0.24f, PrizeDeskTopY, 1.21f + 0.12f), -35f),
        };

        int i = 0;
        foreach (var (localPos, yaw) in layouts)
        {
            GameObject inst = PrefabUtility.InstantiatePrefab(prefab, cluster.transform) as GameObject;
            inst.name = "PryanikWrapped_" + i;
            inst.transform.localPosition = localPos;
            inst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            inst.transform.localScale = Vector3.one;
            i++;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("Placed " + i + " wrapped pryaniks under Prize");
    }

    private static void PlaceOnHome(string unwrappedPrefabPath, StringBuilder sb)
    {
        var scene = EditorSceneManager.OpenScene(HomeScene, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            sb.AppendLine("FAIL open Home");
            return;
        }

        RemoveNamedRoots(new[] { "Pryanik", "PryanikHome" }, sb);

        // Prefer a top-level CoffeeTable wrapper; fall back to any CoffeeTable.
        Transform coffee = FindNamed("CoffeeTable");
        if (coffee == null)
        {
            sb.AppendLine("FAIL CoffeeTable missing");
            return;
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(unwrappedPrefabPath);
        var cluster = new GameObject("PryanikHome");
        // World-space on table surface (CoffeeTable root is room-aligned at origin).
        cluster.transform.position = Vector3.zero;

        Vector3[] positions =
        {
            new Vector3(CoffeeTableSurfaceX - 0.08f, CoffeeTableTopY, -0.18f),
            new Vector3(CoffeeTableSurfaceX + 0.06f, CoffeeTableTopY, 0.05f),
            new Vector3(CoffeeTableSurfaceX - 0.02f, CoffeeTableTopY, 0.22f),
        };
        float[] yaws = { 20f, -15f, 55f };

        for (int i = 0; i < positions.Length; i++)
        {
            GameObject inst = PrefabUtility.InstantiatePrefab(prefab, cluster.transform) as GameObject;
            inst.name = "Pryanik_" + i;
            inst.transform.position = positions[i];
            inst.transform.rotation = Quaternion.Euler(0f, yaws[i], 0f);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("Placed " + positions.Length + " unwrapped pryaniks on CoffeeTable");
    }

    private static void RemoveNamedRoots(string[] names, StringBuilder sb)
    {
        var transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        var toDestroy = new List<GameObject>();
        foreach (var t in transforms)
        {
            if (t == null || t.parent != null)
                continue;
            foreach (string name in names)
            {
                if (t.name == name || t.name.StartsWith(name + "_"))
                {
                    toDestroy.Add(t.gameObject);
                    break;
                }
            }
        }
        // Also remove nested PryanikPrizes / PryanikHome under parents
        foreach (var t in transforms)
        {
            if (t == null)
                continue;
            if (t.name == "PryanikPrizes" || t.name == "PryanikHome")
                toDestroy.Add(t.gameObject);
        }
        foreach (var go in toDestroy)
        {
            if (go != null)
            {
                sb.AppendLine("Removed " + go.name);
                Object.DestroyImmediate(go);
            }
        }
    }

    private static Transform FindNamed(string objectName)
    {
        var transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (var t in transforms)
        {
            if (t != null && t.name == objectName && t.parent == null)
                return t;
        }
        foreach (var t in transforms)
        {
            if (t != null && t.name == objectName)
                return t;
        }
        return null;
    }
}
