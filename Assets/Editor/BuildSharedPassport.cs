using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Imports Shared Passport textures/FBX, builds Visual+Colliders prefab,
/// places an instance on the Home dining Table.
/// Batch: -executeMethod BuildSharedPassport.Build
/// </summary>
public static class BuildSharedPassport
{
    private const string TexCover = "Assets/Art/Shared/Textures/T_PassportCover.png";
    private const string TexInner = "Assets/Art/Shared/Textures/T_PassportInnerPage.png";
    private const string MatCover = "Assets/Art/Shared/Materials/M_PassportCover.mat";
    private const string MatInner = "Assets/Art/Shared/Materials/M_PassportInnerPage.mat";
    private const string MatPaper = "Assets/Art/Shared/Materials/M_PassportPaper.mat";
    private const string MatNavy = "Assets/Art/Shared/Materials/M_PassportNavyEdge.mat";
    private const string FbxPath = "Assets/Art/Shared/Models/Passport.fbx";
    private const string PrefabPath = "Assets/Art/Shared/Prefabs/Passport.prefab";
    private const string HomeScenePath = "Assets/Scenes/Home.unity";

    // Table collider from BuildHomeFurnitureWrappers: center (0, 0.385, 2.4), size (1.2, 0.77, 0.6)
    private static readonly Vector3 TableTopCenter = new Vector3(0.12f, 0.772f, 2.35f);

    [MenuItem("Voting Sim/Build Shared Passport")]
    public static void BuildMenu()
    {
        string result = Build();
        Debug.Log(result);
        EditorUtility.DisplayDialog("Shared Passport", result, "OK");
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        AssetDatabase.Refresh();

        ConfigureTexture(TexCover, sb);
        ConfigureTexture(TexInner, sb);

        EnsureLitMaterial(MatCover, TexCover, 0.65f, 0.15f, sb);
        EnsureLitMaterial(MatInner, TexInner, 0.25f, 0f, sb);
        EnsureLitColor(MatPaper, new Color(0.96f, 0.93f, 0.88f), 0.15f, 0f, sb);
        EnsureLitColor(MatNavy, new Color(0.05f, 0.08f, 0.18f), 0.55f, 0.05f, sb);

        if (!System.IO.File.Exists(FbxPath))
            return "FAIL missing " + FbxPath;

        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
        RemapFbxMaterials(FbxPath, sb);
        sb.AppendLine("Imported " + FbxPath);

        string prefabResult = CreateWrapperPrefab(sb);
        if (prefabResult.StartsWith("FAIL"))
            return prefabResult + "\n" + sb;

        string placeResult = PlaceInHome(sb);
        AssetDatabase.SaveAssets();
        return placeResult + "\n" + sb;
    }

    private static void ConfigureTexture(string path, StringBuilder sb)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            sb.AppendLine("WARN no importer " + path);
            return;
        }

        importer.sRGBTexture = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.anisoLevel = 4;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        sb.AppendLine("Texture OK " + path);
    }

    private static void EnsureLitMaterial(string matPath, string texPath, float smoothness, float metallic, StringBuilder sb)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Lit");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = shader;
        }

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        mat.SetTexture("_BaseMap", tex);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(mat);
        sb.AppendLine("Material OK " + matPath);
    }

    private static void EnsureLitColor(string matPath, Color color, float smoothness, float metallic, StringBuilder sb)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = shader;
        }

        mat.SetColor("_BaseColor", color);
        mat.SetTexture("_BaseMap", null);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(mat);
        sb.AppendLine("Material OK " + matPath);
    }

    private static void RemapFbxMaterials(string fbxPath, StringBuilder sb)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
            return;

        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        importer.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName, ModelImporterMaterialSearch.Local);
        // Explicit Shared remaps
        var external = importer.GetExternalObjectMap();
        string[] names = { "M_PassportCover", "M_PassportInnerPage", "M_PassportPaper", "M_PassportNavyEdge" };
        string[] paths = { MatCover, MatInner, MatPaper, MatNavy };
        for (int i = 0; i < names.Length; i++)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(paths[i]);
            if (mat == null)
                continue;
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), names[i]);
            if (external.ContainsKey(id))
                importer.RemoveRemap(id);
            importer.AddRemap(id, mat);
        }

        importer.SaveAndReimport();
        sb.AppendLine("FBX material remaps applied");
    }

    private static string CreateWrapperPrefab(StringBuilder sb)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (fbx == null)
            return "FAIL load FBX";

        var root = new GameObject("Passport");
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var colliders = new GameObject("Colliders");
        colliders.transform.SetParent(root.transform, false);

        var visualInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        visualInstance.name = "Passport";
        visualInstance.transform.SetParent(visual.transform, false);

        var body = new GameObject("Body");
        body.transform.SetParent(colliders.transform, false);
        var box = body.AddComponent<BoxCollider>();
        // Closed passport approx ID-3; slightly taller for reliable raycast hits
        box.center = new Vector3(0.0625f, 0.01f, 0f);
        box.size = new Vector3(0.13f, 0.024f, 0.092f);

        var openable = root.AddComponent<PassportOpenable>();
        var so = new SerializedObject(openable);
        var hinge = visualInstance.transform.Find("Hinge");
        if (hinge != null)
            so.FindProperty("hinge").objectReferenceValue = hinge;
        so.FindProperty("hingeLocalAxis").vector3Value = Vector3.forward;
        so.FindProperty("openAngleDegrees").floatValue = -165f;
        so.FindProperty("startOpen").boolValue = false;
        so.FindProperty("openPromptText").stringValue = "[E] Open passport";
        so.FindProperty("closePromptText").stringValue = "[E] Close passport";
        so.ApplyModifiedPropertiesWithoutUndo();

        if (!AssetDatabase.IsValidFolder("Assets/Art/Shared/Prefabs"))
            AssetDatabase.CreateFolder("Assets/Art/Shared", "Prefabs");

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        if (prefab == null)
            return "FAIL save prefab";

        sb.AppendLine("Prefab OK " + PrefabPath);
        return "OK prefab";
    }

    private static string PlaceInHome(StringBuilder sb)
    {
        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
            return "FAIL open Home";

        // Remove prior Shared passport instances (root named Passport with PassportOpenable)
        foreach (var existing in Object.FindObjectsByType<PassportOpenable>(FindObjectsSortMode.None))
        {
            if (existing != null)
                Object.DestroyImmediate(existing.gameObject);
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
            return "FAIL load prefab for scene";

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "Passport";
        instance.transform.position = TableTopCenter;
        // Lie flat: FBX already Y-up thickness; slight yaw so it sits naturally on the table
        instance.transform.rotation = Quaternion.Euler(0f, -20f, 0f);

        // Parent under Table if present (keeps hierarchy tidy; not CoffeeTable)
        var table = FindNamed("Table");
        if (table != null)
        {
            instance.transform.SetParent(table, true);
            sb.AppendLine("Parented under Table");
        }
        else
        {
            sb.AppendLine("WARN Table not found; left at scene root");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("Placed Passport at " + TableTopCenter + " in " + HomeScenePath);
        return "OK placed";
    }

    private static Transform FindNamed(string name)
    {
        var roots = sceneRoots();
        foreach (var t in roots)
        {
            if (t.name == name)
                return t;
            var child = FindDeep(t, name);
            if (child != null)
                return child;
        }

        return null;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            var c = parent.GetChild(i);
            if (c.name == name)
                return c;
            var d = FindDeep(c, name);
            if (d != null)
                return d;
        }

        return null;
    }

    private static Transform[] sceneRoots()
    {
        var scene = SceneManager.GetActiveScene();
        var roots = scene.GetRootGameObjects();
        var transforms = new Transform[roots.Length];
        for (int i = 0; i < roots.Length; i++)
            transforms[i] = roots[i].transform;
        return transforms;
    }
}
