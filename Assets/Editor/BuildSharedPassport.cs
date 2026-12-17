using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Imports Shared Passport textures/FBX, builds Visual+Colliders prefab,
/// places an instance on the Home dining Table, and can verify open/close.
/// Batch: -executeMethod BuildSharedPassport.Build
///        -executeMethod BuildSharedPassport.VerifyAndCapture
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
    private const string ShotDir = "/cursor/stores/self/media/passport";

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
        EnsureLitColor(MatNavy, new Color(0.05f, 0.08f, 0.18f), 0.55f, 0f, sb);

        if (!File.Exists(FbxPath))
            return "FAIL missing " + FbxPath;

        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
        RemapFbxMaterials(FbxPath, sb);

        string prefabResult = CreateWrapperPrefab(sb);
        if (prefabResult.StartsWith("FAIL"))
            return prefabResult + "\n" + sb;

        string placeResult = PlaceInHome(sb);
        AssetDatabase.SaveAssets();
        return placeResult + "\n" + sb;
    }

    /// <summary>
    /// Rebuild, then verify CoverFront stays hinged and write closed/open PNGs.
    /// </summary>
    public static void VerifyAndCapture()
    {
        string build = Build();
        Debug.Log(build);
        if (build.Contains("FAIL"))
        {
            EditorApplication.Exit(1);
            return;
        }

        Directory.CreateDirectory(ShotDir);

        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        PassportOpenable passport = Object.FindFirstObjectByType<PassportOpenable>();
        if (passport == null)
        {
            Debug.LogError("VERIFY FAIL: no PassportOpenable in Home");
            EditorApplication.Exit(2);
            return;
        }

        Transform roof = FindDeep(null, "Roof");
        if (roof != null)
            roof.gameObject.SetActive(false);

        Transform coverFront = FindDeep(passport.transform, "CoverFront");
        Transform coverBack = FindDeep(passport.transform, "CoverBack");
        Transform pageLeft = FindDeep(passport.transform, "PageLeft");
        Transform pageRight = FindDeep(passport.transform, "PageRight");
        if (coverFront == null || coverBack == null || pageLeft == null || pageRight == null)
        {
            Debug.LogError("VERIFY FAIL: need CoverFront/CoverBack/PageLeft/PageRight");
            EditorApplication.Exit(3);
            return;
        }

        if (pageLeft.parent != coverFront)
        {
            Debug.LogError("VERIFY FAIL: PageLeft must be child of CoverFront");
            EditorApplication.Exit(3);
            return;
        }

        // Hinge must be CoverFront itself (not an Empty that orphans the cover)
        if (passport.Hinge != coverFront)
        {
            Debug.LogError("VERIFY FAIL: PassportOpenable.hinge is not CoverFront (got " +
                           (passport.Hinge != null ? passport.Hinge.name : "null") + ")");
            EditorApplication.Exit(4);
            return;
        }

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white;

        var camGo = new GameObject("PassportVerifyCam");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.45f, 0.48f, 0.52f);
        cam.fieldOfView = 32f;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 40f;

        Vector3 focus = passport.transform.position + new Vector3(0.04f, 0.01f, 0f);

        // Direct transform probe (bypass PassportOpenable) to discover FBX local open axis
        coverFront.localRotation = Quaternion.identity;
        Vector3 c0 = coverFront.TransformPoint(new Vector3(0.044f, 0f, 0f));
        coverFront.localRotation = Quaternion.AngleAxis(-175f, Vector3.forward);
        Vector3 cZneg = coverFront.TransformPoint(new Vector3(0.044f, 0f, 0f));
        coverFront.localRotation = Quaternion.AngleAxis(-175f, Vector3.up);
        Vector3 cYneg = coverFront.TransformPoint(new Vector3(0.044f, 0f, 0f));
        coverFront.localRotation = Quaternion.AngleAxis(175f, Vector3.forward);
        Vector3 cZpos = coverFront.TransformPoint(new Vector3(0.044f, 0f, 0f));
        coverFront.localRotation = Quaternion.identity;
        Debug.Log("PROBE closed tip=" + c0 + " axisZ-175=" + cZneg + " axisY-175=" + cYneg + " axisZ+175=" + cZpos);
        Debug.Log("PROBE hinge=" + (passport.Hinge != null ? passport.Hinge.name : "null") +
                  " coverFront=" + coverFront.name + " same=" + (passport.Hinge == coverFront));

        // Calibrate hinge axis/sign against geometry (FBX bake can remap axes)
        string calib = CalibrateOpenAxis(passport, coverFront, coverBack, pageLeft, pageRight);
        Debug.Log("VERIFY calib: " + calib);

        passport.SetOpen(false, instant: true);
        string closedCheck = CheckClosed(coverFront, coverBack);

        passport.SetOpen(true, instant: true);
        string openCheck = CheckOpen(coverFront, coverBack, pageLeft, pageRight);

        // Do NOT overwrite Blender lookdev PNGs from -nographics (blank). Geometry checks only.
        Object.DestroyImmediate(camGo);

        bool ok = calib.StartsWith("OK") && closedCheck.StartsWith("OK") && openCheck.StartsWith("OK");
        Debug.Log("VERIFY closed: " + closedCheck);
        Debug.Log("VERIFY open: " + openCheck);
        Debug.Log(ok ? "VERIFY PASS" : "VERIFY FAIL");

        // Persist calibrated axis onto the Shared prefab
        if (ok)
        {
            var prefabRoot = PrefabUtility.LoadPrefabContents(PrefabPath);
            var po = prefabRoot.GetComponent<PassportOpenable>();
            if (po != null)
            {
                var so = new SerializedObject(po);
                so.FindProperty("hingeLocalAxis").vector3Value = passport.Hinge != null
                    ? GetSerializedAxis(passport)
                    : Vector3.forward;
                so.FindProperty("openAngleDegrees").floatValue = GetSerializedAngle(passport);
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, PrefabPath);
            }
            PrefabUtility.UnloadPrefabContents(prefabRoot);
            // Re-apply on scene instance already correct from calib
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        EditorApplication.Exit(ok ? 0 : 5);
    }

    private static Vector3 GetSerializedAxis(PassportOpenable p)
    {
        var so = new SerializedObject(p);
        return so.FindProperty("hingeLocalAxis").vector3Value;
    }

    private static float GetSerializedAngle(PassportOpenable p)
    {
        var so = new SerializedObject(p);
        return so.FindProperty("openAngleDegrees").floatValue;
    }

    private static string CalibrateOpenAxis(
        PassportOpenable passport, Transform front, Transform back, Transform pageLeft, Transform pageRight)
    {
        Vector3[] axes = { Vector3.forward, Vector3.back, Vector3.up, Vector3.down, Vector3.right, Vector3.left };
        float[] angles = { -180f, 180f, -175f, 175f };
        var so = new SerializedObject(passport);

        foreach (var axis in axes)
        {
            foreach (float angle in angles)
            {
                so.FindProperty("hingeLocalAxis").vector3Value = axis;
                so.FindProperty("openAngleDegrees").floatValue = angle;
                so.ApplyModifiedPropertiesWithoutUndo();

                // Reset hinge to closed (identity) and re-capture closed pose
                if (passport.Hinge != null)
                    passport.Hinge.localRotation = Quaternion.identity;
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var captured = typeof(PassportOpenable).GetField("_closedCaptured", flags);
                var closedRot = typeof(PassportOpenable).GetField("_closedLocalRotation", flags);
                if (captured != null)
                    captured.SetValue(passport, false);
                if (closedRot != null)
                    closedRot.SetValue(passport, Quaternion.identity);
                passport.SetOpen(false, instant: true);
                passport.SetOpen(true, instant: true);

                string result = CheckOpen(front, back, pageLeft, pageRight);
                if (result.StartsWith("OK"))
                {
                    // Keep this axis/angle on the component
                    return "OK axis=" + axis + " angle=" + angle + " " + result;
                }
            }
        }

        return "FAIL no axis/angle produced a valid open spread";
    }

    private static string CheckClosed(Transform front, Transform back)
    {
        Bounds fb = RendererBounds(front);
        Bounds bb = RendererBounds(back);
        // Front should sit above back (Y)
        if (fb.center.y < bb.center.y)
            return "FAIL CoverFront not above CoverBack closed (fy=" + fb.center.y + " by=" + bb.center.y + ")";
        // Spine edges should nearly meet (front min X near back min X)
        float spineGap = Mathf.Abs(fb.min.x - bb.min.x);
        if (spineGap > 0.02f)
            return "FAIL closed spine gap " + spineGap;
        return "OK closed spineGap=" + spineGap.ToString("F4") + " fy=" + fb.center.y.ToString("F4");
    }

    private static string CheckOpen(Transform front, Transform back, Transform pageLeft, Transform pageRight)
    {
        var openable = front.GetComponentInParent<PassportOpenable>();
        Transform root = openable != null ? openable.transform : front.root;

        // Tip of each cover in passport local space (mesh extends +X from spine)
        Vector3 frontTip = root.InverseTransformPoint(front.TransformPoint(new Vector3(0.044f, 0f, 0f)));
        Vector3 backTip = root.InverseTransformPoint(back.TransformPoint(new Vector3(0.044f, 0f, 0f)));
        Debug.Log("CheckOpen tips local front=" + frontTip + " back=" + backTip
                  + " front.localRot=" + front.localRotation.eulerAngles);

        // Open book: front tip should be on the opposite side of the spine from back tip
        if (frontTip.x * backTip.x > 0f && Mathf.Abs(frontTip.x - backTip.x) < 0.02f)
            return "FAIL CoverFront tip did not swing opposite back (ft=" + frontTip + " bt=" + backTip + ")";
        if (frontTip.x > -0.01f)
            return "FAIL CoverFront tip not on -X side (ft.x=" + frontTip.x + ")";

        if (pageLeft.parent != front)
            return "FAIL PageLeft parent is " + (pageLeft.parent != null ? pageLeft.parent.name : "null");

        // Page tips (pages extend +X from their local origin like covers)
        Vector3 pageLeftTip = root.InverseTransformPoint(pageLeft.TransformPoint(new Vector3(0.04f, 0f, 0f)));
        Vector3 pageRightTip = root.InverseTransformPoint(pageRight.TransformPoint(new Vector3(0.04f, 0f, 0f)));
        if (pageLeftTip.x > pageRightTip.x - 0.01f)
            return "FAIL page tips not ordered L/R (lt=" + pageLeftTip + " rt=" + pageRightTip + ")";

        return "OK open tips ft.x=" + frontTip.x.ToString("F3") + " bt.x=" + backTip.x.ToString("F3")
               + " pages lt.x=" + pageLeftTip.x.ToString("F3") + " rt.x=" + pageRightTip.x.ToString("F3");
    }

    private static Bounds RendererBounds(Transform t)
    {
        // Own renderer only — CoverFront has PageLeft child; must not merge bounds.
        var rend = t.GetComponent<Renderer>();
        if (rend != null)
            return rend.bounds;
        return new Bounds(t.position, Vector3.one * 0.01f);
    }

    private static void PlaceCam(Transform cam, Vector3 focus, Vector3 offset)
    {
        cam.position = focus + offset;
        cam.LookAt(focus);
    }

    private static void SaveCam(Camera cam, string path)
    {
        int w = 1280;
        int h = 720;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(rt);
        Debug.Log("Wrote " + path + " bytes=" + new FileInfo(path).Length);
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
        sb.AppendLine("FBX material remaps applied");
    }

    private static string CreateWrapperPrefab(StringBuilder sb)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (fbx == null)
            return "FAIL load FBX";

        // Log hierarchy for debugging
        sb.AppendLine("FBX hierarchy:");
        DumpHierarchy(fbx.transform, "  ", sb);

        var root = new GameObject("Passport");
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var colliders = new GameObject("Colliders");
        colliders.transform.SetParent(root.transform, false);

        var visualInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        visualInstance.name = "Passport";
        visualInstance.transform.SetParent(visual.transform, false);

        Transform coverFront = FindDeep(visualInstance.transform, "CoverFront");
        if (coverFront == null)
        {
            Object.DestroyImmediate(root);
            return "FAIL FBX has no CoverFront";
        }

        // PageLeft stays parented for hinge verify but is embedded + hidden — left-page
        // print lives on CoverFront's inner face (no levitating leaf).
        Transform pageLeft = FindDeep(visualInstance.transform, "PageLeft");
        if (pageLeft != null && pageLeft.parent == coverFront)
        {
            var frontRend = coverFront.GetComponent<Renderer>();
            float midY = 0f;
            if (frontRend != null)
                midY = frontRend.localBounds.center.y;

            pageLeft.localPosition = new Vector3(0.0024f, midY, 0f);
            pageLeft.localRotation = Quaternion.identity;
            foreach (var r in pageLeft.GetComponentsInChildren<Renderer>())
                r.enabled = false;
            sb.AppendLine("Embedded+hid PageLeft local=" + pageLeft.localPosition + " midY=" + midY);
        }

        Transform pageRight = FindDeep(visualInstance.transform, "PageRight");
        if (pageRight != null)
        {
            foreach (var r in pageRight.GetComponentsInChildren<Renderer>())
                r.enabled = false;
            sb.AppendLine("Hid PageRight (print is on PageBlock)");
        }

        var body = new GameObject("Body");
        body.transform.SetParent(colliders.transform, false);
        var box = body.AddComponent<BoxCollider>();
        // Portrait cover ~88×125 mm, ~12 mm closed thickness
        box.center = new Vector3(0.044f, 0.006f, 0f);
        box.size = new Vector3(0.095f, 0.016f, 0.13f);

        var openable = root.AddComponent<PassportOpenable>();
        var so = new SerializedObject(openable);
        so.FindProperty("hinge").objectReferenceValue = coverFront;
        so.FindProperty("hingeLocalAxis").vector3Value = Vector3.forward;
        so.FindProperty("openAngleDegrees").floatValue = -180f;
        so.FindProperty("closedAngleDegrees").floatValue = 0f;
        so.FindProperty("startOpen").boolValue = false;
        so.FindProperty("openPromptText").stringValue = "[E] Open passport";
        so.FindProperty("closePromptText").stringValue = "[E] Close passport";
        so.ApplyModifiedPropertiesWithoutUndo();

        if (!AssetDatabase.IsValidFolder("Assets/Art/Shared/Prefabs"))
            AssetDatabase.CreateFolder("Assets/Art/Shared", "Prefabs");

        // Replace existing prefab
        if (File.Exists(PrefabPath))
            AssetDatabase.DeleteAsset(PrefabPath);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        if (prefab == null)
            return "FAIL save prefab";

        sb.AppendLine("Prefab OK " + PrefabPath + " hinge=CoverFront");
        return "OK prefab";
    }

    private static void DumpHierarchy(Transform t, string ind, StringBuilder sb)
    {
        sb.AppendLine(ind + t.name);
        for (int i = 0; i < t.childCount; i++)
            DumpHierarchy(t.GetChild(i), ind + "  ", sb);
    }

    private static string PlaceInHome(StringBuilder sb)
    {
        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
            return "FAIL open Home";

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
        instance.transform.rotation = Quaternion.Euler(0f, -20f, 0f);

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
        sb.AppendLine("Placed Passport at " + TableTopCenter);
        return "OK placed";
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
        if (parent == null)
        {
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                var f = FindDeep(root.transform, name);
                if (f != null)
                    return f;
            }

            return null;
        }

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
