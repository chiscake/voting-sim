using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Imports Shared Passport textures/FBX, builds the Visual+Colliders prefab and places it on the Home Table.
/// Batch: -executeMethod BuildSharedPassport.BuildBatch   (then PassportPlayModeCheck.Run)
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

    // Table top is x[-0.6,0.6] z[2.1,2.7]; the Chair collider box (x +-0.21, z<=2.40, y<=0.88) swallows
    // anything placed in front of it, so keep the passport clear of the chair on the +X side.
    // Yaw 160 deg: the cover text reads upright for a player standing on the room side (-Z) of the table.
    private static readonly Vector3 TablePosition = new Vector3(0.34f, 0.772f, 2.45f);
    private const float TableYaw = 160f;

    [MenuItem("Voting Sim/Build Shared Passport")]
    public static void BuildMenu()
    {
        string result = Build();
        Debug.Log(result);
        EditorUtility.DisplayDialog("Shared Passport", result, "OK");
    }

    public static void BuildBatch()
    {
        string result = Build();
        Debug.Log("[BUILD] " + result);
        EditorApplication.Exit(result.StartsWith("OK") ? 0 : 1);
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        AssetDatabase.Refresh();

        ConfigureTexture(TexCover, sb);
        ConfigureTexture(TexInner, sb);
        EnsureLitMaterial(MatCover, TexCover, 0.3f, 0f, sb);
        EnsureLitMaterial(MatInner, TexInner, 0.2f, 0f, sb);
        EnsureLitColor(MatPaper, new Color(0.917f, 0.859f, 0.799f), 0.2f, 0f, sb);
        EnsureLitColor(MatNavy, new Color(0.05f, 0.08f, 0.18f), 0.45f, 0f, sb);

        if (!File.Exists(FbxPath))
            return "FAIL missing " + FbxPath;

        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
        RemapFbxMaterials(FbxPath);

        string prefabResult = CreateWrapperPrefab(sb);
        if (!prefabResult.StartsWith("OK"))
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

        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.mipmapEnabled = true;
        importer.anisoLevel = 16;
        // Source sheets are non power-of-two; "ToNearest" (the default) resampled the cover to 1024x512.
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 4096;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.compressionQuality = 100;
        importer.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        sb.AppendLine("Texture OK " + path + " " + (tex != null ? tex.width + "x" + tex.height : "?"));
    }

    private static void EnsureLitMaterial(string matPath, string texPath, float smoothness, float metallic, StringBuilder sb)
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

        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        mat.SetColor("_BaseColor", Color.white);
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

    private static void RemapFbxMaterials(string fbxPath)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
            return;

        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        // QuickOutline reads/writes vertices, normals, UV3 and triangles on every child mesh.
        importer.isReadable = true;
        string[] names = { "M_PassportCover", "M_PassportInnerPage", "M_PassportPaper", "M_PassportNavyEdge" };
        string[] paths = { MatCover, MatInner, MatPaper, MatNavy };
        var external = importer.GetExternalObjectMap();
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

        Transform coverBack = FindDeep(visualInstance.transform, "CoverBack");
        Transform coverFront = FindDeep(visualInstance.transform, "CoverFront");
        Transform pageLeft = FindDeep(visualInstance.transform, "PageLeft");
        Transform pageRight = FindDeep(visualInstance.transform, "PageRight");
        Transform spine = FindDeep(visualInstance.transform, "Spine");
        if (coverBack == null || coverFront == null || pageLeft == null || pageRight == null || spine == null)
        {
            Object.DestroyImmediate(root);
            return "FAIL FBX needs CoverBack/CoverFront/PageLeft/PageRight/Spine";
        }

        if (pageLeft.parent != coverFront)
        {
            Object.DestroyImmediate(root);
            return "FAIL PageLeft must be a child of CoverFront";
        }

        sb.AppendLine("FBX hierarchy as imported:");
        DumpHierarchy(visualInstance.transform, "  ", sb);

        // Blender's FBX exporter leaves a stray 90 deg X rotation and a wrong offset on grandchildren
        // (PageLeft under CoverFront). Its mesh is already baked correctly, so only the node transform is reset:
        // the block hangs directly under the cover (cover bottom face -> block top face).
        float coverT = coverFront.GetComponent<MeshFilter>().sharedMesh.bounds.size.y;
        float blockT = pageLeft.GetComponent<MeshFilter>().sharedMesh.bounds.size.y;
        pageLeft.localRotation = Quaternion.identity;
        pageLeft.localScale = Vector3.one;
        pageLeft.localPosition = new Vector3(0f, -(coverT + blockT) * 0.5f, 0f);
        sb.AppendLine("PageLeft reset under CoverFront localPos=" + pageLeft.localPosition.ToString("F5"));

        var bodyBack = AddBox("BodyBack", colliders.transform);
        FitBox(bodyBack, bodyBack.transform, new[] { coverBack, pageRight }, sb);

        // The spine's inner ramp is nearly edge-on to the light; receiving shadows there shows acne.
        var spineRenderer = spine.GetComponent<MeshRenderer>();
        if (spineRenderer != null)
        {
            spineRenderer.receiveShadows = false;
            spineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        var bodySpine = AddBox("BodySpine", colliders.transform);
        FitBox(bodySpine, bodySpine.transform, new[] { spine }, sb);

        // Follows the hinge, so the front half (cover + thick PageLeft block) stays clickable when open.
        var bodyFront = AddBox("BodyFront", coverFront);
        FitBox(bodyFront, coverFront, new[] { coverFront, pageLeft }, sb);

        // Same hover pattern as Sphere / inventory items: Outline on the IInteractable root so every Body*
        // collider resolves to one outline that covers the whole passport.
        var outline = root.AddComponent<Outline>();
        outline.OutlineMode = Outline.Mode.OutlineVisible;
        outline.OutlineColor = Color.white;
        outline.OutlineWidth = 6f;
        root.AddComponent<TurnOffOutline>();

        var openable = root.AddComponent<PassportOpenable>();
        root.AddComponent<PassportDataPage>();
        var so = new SerializedObject(openable);
        so.FindProperty("hinge").objectReferenceValue = coverFront;
        so.FindProperty("coverBack").objectReferenceValue = coverBack;
        so.FindProperty("spine").objectReferenceValue = spine.GetComponent<MeshFilter>();
        so.FindProperty("spineCollider").objectReferenceValue = bodySpine;
        so.FindProperty("openAngleDegrees").floatValue = 180f;
        so.FindProperty("startOpen").boolValue = false;
        so.FindProperty("openPromptText").stringValue = "[F] Открыть паспорт";
        so.FindProperty("closePromptText").stringValue = "[F] Закрыть паспорт";
        so.FindProperty("openCloseDuration").floatValue = 0.45f;
        so.ApplyModifiedPropertiesWithoutUndo();

        if (!AssetDatabase.IsValidFolder("Assets/Art/Shared/Prefabs"))
            AssetDatabase.CreateFolder("Assets/Art/Shared", "Prefabs");
        if (File.Exists(PrefabPath))
            AssetDatabase.DeleteAsset(PrefabPath);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        if (prefab == null)
            return "FAIL save prefab";

        sb.AppendLine("Prefab OK " + PrefabPath);
        return "OK prefab";
    }

    private static BoxCollider AddBox(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.AddComponent<BoxCollider>();
    }

    /// <summary>Box in <paramref name="space"/> local coordinates around the given renderers' mesh bounds.</summary>
    private static void FitBox(BoxCollider box, Transform space, Transform[] sources, StringBuilder sb)
    {
        Bounds b = default;
        bool any = false;
        foreach (Transform src in sources)
        {
            var mf = src.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
                continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 toSpace = space.worldToLocalMatrix * src.localToWorldMatrix;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 p = toSpace.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3(sx, sy, sz)));
                if (!any)
                {
                    b = new Bounds(p, Vector3.zero);
                    any = true;
                }
                else
                {
                    b.Encapsulate(p);
                }
            }
        }

        if (!any)
        {
            sb.AppendLine("WARN no meshes for " + box.name);
            return;
        }

        box.center = b.center;
        box.size = b.size + new Vector3(0.001f, 0.0005f, 0.001f);
        sb.AppendLine("Collider " + box.name + " center=" + box.center.ToString("F4") + " size=" + box.size.ToString("F4"));
    }

    private static string PlaceInHome(StringBuilder sb)
    {
        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
            return "FAIL open Home";

        foreach (var existing in Object.FindObjectsByType<PassportOpenable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (existing != null)
                Object.DestroyImmediate(existing.gameObject);
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
            return "FAIL load prefab for scene";

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "Passport";
        var table = FindNamed("Table");
        if (table != null)
        {
            instance.transform.SetParent(table, false);
            sb.AppendLine("Parented under Table");
        }
        else
        {
            sb.AppendLine("WARN Table not found; left at scene root");
        }

        instance.transform.position = TablePosition;
        instance.transform.rotation = Quaternion.Euler(0f, TableYaw, 0f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("Placed Passport at world " + instance.transform.position.ToString("F3") + " yaw " + instance.transform.eulerAngles.y.ToString("F1") + " local " + instance.transform.localPosition.ToString("F3"));
        return "OK placed";
    }

    private static void DumpHierarchy(Transform t, string indent, StringBuilder sb)
    {
        sb.AppendLine(indent + t.name + " pos=" + t.localPosition.ToString("F4") + " rot=" + t.localEulerAngles.ToString("F1"));
        for (int i = 0; i < t.childCount; i++)
            DumpHierarchy(t.GetChild(i), indent + "  ", sb);
    }

    private static Transform FindNamed(string name)
    {
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name == name)
                return root.transform;
            var child = FindDeep(root.transform, name);
            if (child != null)
                return child;
        }

        return null;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent.name == name)
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var f = FindDeep(parent.GetChild(i), name);
            if (f != null)
                return f;
        }

        return null;
    }
}
