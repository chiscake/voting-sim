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

    // Classic rectangular Tula (meters) — 140×70×18 mm.
    private const float UnwrappedSizeX = 0.140f;
    private const float UnwrappedSizeZ = 0.070f;
    private const float UnwrappedHeight = 0.018f;
    // Film offset 0.7 mm around the cookie plus short crimped tails (159×71.4×19.4 mm).
    private const float WrappedSizeX = 0.159f;
    private const float WrappedSizeZ = 0.0714f;
    private const float WrappedHeight = 0.0194f;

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
            new Vector3(UnwrappedSizeX, UnwrappedHeight, UnwrappedSizeZ),
            sb);
        string wrappedPrefab = CreateWrapper(
            "PryanikWrapped",
            ModelsDir + "/PryanikWrapped.fbx",
            new Vector3(0f, WrappedHeight * 0.5f, 0f),
            new Vector3(WrappedSizeX, WrappedHeight, WrappedSizeZ),
            sb);

        PlaceOnPollingStation(wrappedPrefab, sb);
        PlaceOnHome(unwrappedPrefab, sb);

        AssetDatabase.SaveAssets();
        sb.AppendLine("OK unwrapped=" + unwrappedPrefab + " wrapped=" + wrappedPrefab);
        sb.AppendLine(string.Format(
            "Sizes m: unwrapped {0:F3}×{1:F3}×{2:F3}; wrapped {3:F3}×{4:F3}×{5:F3}",
            UnwrappedSizeX, UnwrappedSizeZ, UnwrappedHeight,
            WrappedSizeX, WrappedSizeZ, WrappedHeight));
        Debug.Log(sb.ToString());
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
        ConfigureAlbedo(TexDir + "/T_PryanikGlaze.png", 1024, TextureWrapMode.Clamp, sb);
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

    private static void CreateMaterials(StringBuilder sb)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            sb.AppendLine("FAIL URP Lit shader missing");
            return;
        }

        // Glaze — soft bakery dough + sugar glaze
        Material glaze = LoadOrCreateMat(MatDir + "/M_PryanikGlaze.mat", shader, sb);
        glaze.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_PryanikGlaze.png"));
        glaze.SetTexture("_BumpMap", null);
        glaze.DisableKeyword("_NORMALMAP");
        glaze.SetFloat("_Smoothness", 0.12f);
        glaze.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(glaze);

        // Label
        Material label = LoadOrCreateMat(MatDir + "/M_PryanikLabel.mat", shader, sb);
        label.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/T_PryanikLabel.png"));
        label.SetFloat("_Smoothness", 0.28f);
        label.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(label);

        // Cellophane — clear warm film (must stay texture-free; never reuse glaze albedo)
        Material cello = LoadOrCreateMat(MatDir + "/M_PryanikCellophane.mat", shader, sb);
        cello.SetTexture("_BaseMap", null);
        cello.SetTexture("_MainTex", null);
        var film = new Color(0.92f, 0.95f, 0.98f, 0.22f);
        cello.SetColor("_BaseColor", film);
        cello.SetColor("_Color", film);
        cello.SetFloat("_Surface", 1f); // Transparent
        cello.SetFloat("_Blend", 0f);
        cello.SetFloat("_Smoothness", 0.95f);
        cello.SetFloat("_Metallic", 0f);
        cello.SetFloat("_Cutoff", 0.5f);
        cello.SetFloat("_Cull", 0f); // Off — film both sides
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
        importer.importNormals = ModelImporterNormals.Import;
        importer.SaveAndReimport();
        sb.AppendLine("ModelImporter " + path);
    }

    /// <summary>
    /// Force project materials by mesh name so the film never keeps the cookie glaze
    /// (Blender mesh.copy used to leave glaze in slot 0; Unity remaps alone are not enough).
    /// </summary>
    private static void AssignPryanikMaterials(GameObject root, StringBuilder sb)
    {
        Material glaze = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_PryanikGlaze.mat");
        Material cello = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_PryanikCellophane.mat");
        Material label = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_PryanikLabel.mat");
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            string n = renderer.gameObject.name;
            Material mat = null;
            if (n.Contains("Wrapper") || n.Contains("Cellophane"))
                mat = cello;
            else if (n.Contains("Label"))
                mat = label;
            else if (n.Contains("Pryanik"))
                mat = glaze;
            if (mat == null)
                continue;
            var mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                mats[i] = mat;
            renderer.sharedMaterials = mats;
            sb.AppendLine("Assigned " + mat.name + " → " + n);
        }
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
            AssignPryanikMaterials(visualInstance, sb);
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

        // Two ChairAndSchoolDesk tops under Prize (local Z = 0 and 1.21), both yaw 90°.
        // Tabletop ≈ 1.20 m along Prize-Z × 0.50 m along Prize-X (hall −X = front).
        // Wrapped pack ≈ 0.159 × 0.071 → long side along the desk (yaw 90°).
        // Dense 3 rows × 7 cols per desk; only the front row has a few "taken" gaps.
        var layouts = new List<(Vector3 localPos, float yawDeg)>();
        float[] rowXFrontToBack = { -0.16f, 0.00f, 0.16f }; // front (−X / hall) → back
        const int colsPerDesk = 7;
        const float zPitch = 0.155f; // centers: ±0.465 → pack edges stay on ~1.2 m top
        float[] deskCentersZ = { 0.00f, 1.21f };

        // Front-row gaps (taken prizes), col indices 0..6 — not a copy of the sketch, just the idea.
        int[][] frontGapsPerDesk =
        {
            new[] { 1, 4 },       // desk 0
            new[] { 0, 3, 5 },    // desk 1
        };

        for (int d = 0; d < deskCentersZ.Length; d++)
        {
            AppendDeskGrid(
                layouts,
                rowXFrontToBack,
                deskCentersZ[d],
                colsPerDesk,
                zPitch,
                frontGapsPerDesk[d],
                baseYaw: 90f);
        }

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
        sb.AppendLine(string.Format(
            "Placed {0} wrapped pryaniks ({1} desks × {2} rows × {3} cols, front gaps only)",
            i, deskCentersZ.Length, rowXFrontToBack.Length, colsPerDesk));
    }

    private static void AppendDeskGrid(
        List<(Vector3 localPos, float yawDeg)> layouts,
        float[] rowXFrontToBack,
        float deskCenterZ,
        int cols,
        float zPitch,
        int[] frontGaps,
        float baseYaw)
    {
        float z0 = deskCenterZ - 0.5f * (cols - 1) * zPitch;
        for (int r = 0; r < rowXFrontToBack.Length; r++)
        {
            bool front = r == 0;
            for (int c = 0; c < cols; c++)
            {
                if (front && System.Array.IndexOf(frontGaps, c) >= 0)
                    continue;
                float yaw = baseYaw + ((c * 3 + r) % 3 - 1) * 1.2f;
                float z = z0 + c * zPitch;
                layouts.Add((new Vector3(rowXFrontToBack[r], PrizeDeskTopY, z), yaw));
            }
        }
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

        // Exactly one unwrapped pryanik on the coffee table.
        GameObject inst = PrefabUtility.InstantiatePrefab(prefab, cluster.transform) as GameObject;
        inst.name = "Pryanik_0";
        inst.transform.position = new Vector3(CoffeeTableSurfaceX, CoffeeTableTopY, 0f);
        inst.transform.rotation = Quaternion.Euler(0f, 12f, 0f);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("Placed 1 unwrapped pryanik on CoffeeTable");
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
