using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the greybox TV-news studio outside the Home playable area and wires
/// studio camera → RenderTexture → Room TV (M_ScreenOff slot).
/// Batch: -executeMethod BuildTvNewsStudio.Build
/// </summary>
public static class BuildTvNewsStudio
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string StudioRootName = "TvNewsStudio";
    private const string ControllerName = "TvStudioRig";
    private const string LayerName = "TvStudio";

    // Parked past the room so players never walk into it; layer also culls from gameplay cams.
    private static readonly Vector3 StudioOrigin = new Vector3(0f, 0f, -28f);

    [MenuItem("Voting Sim/Build TV News Studio (Home)")]
    public static void BuildMenu()
    {
        string result = Build();
        Debug.Log(result);
        EditorUtility.DisplayDialog("TV News Studio", result, "OK");
    }

    /// <summary>
    /// Batch: -executeMethod BuildTvNewsStudio.CaptureProof
    /// Writes studio + TV-facing PNGs under Library media path when available.
    /// </summary>
    public static void CaptureProof()
    {
        string result = CaptureProofInternal();
        Debug.Log(result);
    }

    public static string CaptureProofInternal()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
            return "FAIL: open Home";

        Camera studioCam = null;
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (cam != null && cam.name == "TvStudioCamera")
            {
                studioCam = cam;
                break;
            }
        }

        if (studioCam == null)
            return "FAIL: TvStudioCamera missing";

        string mediaDir = "/cursor/stores/self/media/tv-studio";
        if (!System.IO.Directory.Exists(mediaDir))
            System.IO.Directory.CreateDirectory(mediaDir);

        string studioPath = mediaDir + "/tv-studio-camera.png";
        if (!CaptureCamera(studioCam, 1280, 720, studioPath, sb))
            return sb.ToString();

        Transform tv = FindNamedTransform("TV");
        if (tv != null)
        {
            var presenter = tv.GetComponent<TvScreenPresenter>();
            RenderTexture rt = null;
            Material[] originalMats = null;
            Renderer tvRenderer = null;
            Material previewMat = null;

            var previewCamGo = new GameObject("TvPreviewCam_Temp");
            try
            {
                if (presenter != null)
                {
                    rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                    rt.Create();
                    studioCam.targetTexture = rt;
                    studioCam.enabled = true;
                    studioCam.Render();
                    presenter.EnsureDisplayReady();
                    previewMat = ForceBindTvPreview(presenter, rt, out tvRenderer, out originalMats);
                }

                var previewCam = previewCamGo.AddComponent<Camera>();
                previewCam.clearFlags = CameraClearFlags.Skybox;
                previewCam.fieldOfView = 50f;
                var tvRend = tv.GetComponent<Renderer>();
                Bounds b = tvRend != null ? tvRend.bounds : new Bounds(tv.position, Vector3.one);
                Vector3 center = b.center;
                sb.AppendLine($"TV bounds center={center} size={b.size} mats={(tvRend != null ? tvRend.sharedMaterials.Length : 0)}");
                if (tvRend != null)
                {
                    foreach (var m in tvRend.sharedMaterials)
                        sb.AppendLine("  mat: " + (m != null ? m.name : "null"));
                }

                Transform overlay = tv.Find("TvScreenDisplayMesh");
                sb.AppendLine("overlay=" + (overlay != null ? "yes" : "no"));

                float distance = Mathf.Max(b.extents.y, b.extents.z) * 2.4f + 1.2f;
                // Capture both thin-axis sides; keep the larger (more colorful) file as primary.
                string bestPath = null;
                int bestBytes = -1;
                foreach (float sign in new[] { 1f, -1f })
                {
                    previewCam.transform.position = center + new Vector3(sign * distance, 0.1f, 0f);
                    previewCam.transform.LookAt(center);
                    previewCam.cullingMask = ~0;
                    string sidePath = mediaDir + $"/tv-screen-side-{(sign > 0 ? "px" : "nx")}.png";
                    CaptureCamera(previewCam, 1280, 720, sidePath, sb);
                    int len = System.IO.File.Exists(sidePath)
                        ? (int)new System.IO.FileInfo(sidePath).Length
                        : 0;
                    if (len > bestBytes)
                    {
                        bestBytes = len;
                        bestPath = sidePath;
                    }
                }

                if (bestPath != null)
                {
                    string tvPath = mediaDir + "/tv-screen-in-room.png";
                    System.IO.File.Copy(bestPath, tvPath, true);
                    sb.AppendLine("Primary TV shot from " + bestPath);
                }
            }
            finally
            {
                if (tvRenderer != null && originalMats != null)
                    tvRenderer.sharedMaterials = originalMats;
                if (previewMat != null)
                    Object.DestroyImmediate(previewMat);
                Object.DestroyImmediate(previewCamGo);
                if (studioCam != null)
                {
                    studioCam.targetTexture = null;
                    studioCam.enabled = false;
                }

                if (rt != null)
                {
                    rt.Release();
                    Object.DestroyImmediate(rt);
                }
            }
        }

        sb.AppendLine("OK");
        return sb.ToString();
    }

    private static Material ForceBindTvPreview(
        TvScreenPresenter presenter,
        RenderTexture rt,
        out Renderer renderer,
        out Material[] originalMats)
    {
        renderer = null;
        originalMats = null;

        presenter.EnsureDisplayReady();
        var so = new SerializedObject(presenter);
        so.Update();
        renderer = so.FindProperty("screenRenderer").objectReferenceValue as Renderer;
        int index = so.FindProperty("screenMaterialIndex").intValue;
        if (renderer == null || index < 0)
            return null;

        originalMats = renderer.sharedMaterials;
        var mats = (Material[])originalMats.Clone();

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Texture");
        var mat = new Material(shader) { name = "TvScreenRT_Preview" };
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_BaseMap"))
            mat.SetTexture("_BaseMap", rt);
        if (mat.HasProperty("_MainTex"))
            mat.SetTexture("_MainTex", rt);

        if (index < mats.Length)
        {
            mats[index] = mat;
            renderer.sharedMaterials = mats;
        }

        // Overlay quad (built by EnsureDisplayReady) gets the same preview mat.
        Transform overlay = renderer.transform.Find("TvScreenDisplayMesh");
        if (overlay != null)
        {
            var quadRenderer = overlay.GetComponent<MeshRenderer>();
            if (quadRenderer != null)
                quadRenderer.sharedMaterial = mat;
        }

        return mat;
    }

    private static bool CaptureCamera(Camera cam, int width, int height, string path, StringBuilder sb)
    {
        bool wasEnabled = cam.enabled;
        RenderTexture prev = cam.targetTexture;
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        rt.Create();
        cam.targetTexture = rt;
        cam.enabled = true;
        cam.Render();

        RenderTexture prevActive = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();
        RenderTexture.active = prevActive;

        byte[] png = tex.EncodeToPNG();
        System.IO.File.WriteAllBytes(path, png);
        sb.AppendLine("Wrote " + path + " (" + png.Length + " bytes)");

        Object.DestroyImmediate(tex);
        cam.targetTexture = prev;
        cam.enabled = wasEnabled;
        rt.Release();
        Object.DestroyImmediate(rt);
        return png.Length > 0;
    }

    public static string Build()
    {
        var sb = new StringBuilder();

        int layer = EnsureTvStudioLayer(sb);
        if (layer < 0)
            return "FAIL: could not allocate TvStudio layer\n" + sb;

        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
            return "FAIL: could not open " + HomeScenePath;

        // Remove prior prototype if re-run.
        var existingRoot = GameObject.Find(StudioRootName);
        if (existingRoot != null)
            Object.DestroyImmediate(existingRoot);
        var existingRig = GameObject.Find(ControllerName);
        if (existingRig != null)
            Object.DestroyImmediate(existingRig);

        Transform tv = FindNamedTransform("TV");
        if (tv == null)
            return "FAIL: Room/TV not found in Home scene";

        var tvPresenter = tv.GetComponent<TvScreenPresenter>();
        if (tvPresenter == null)
            tvPresenter = tv.gameObject.AddComponent<TvScreenPresenter>();
        var presenterSo = new SerializedObject(tvPresenter);
        presenterSo.FindProperty("screenOutwardLocal").vector3Value = new Vector3(-1f, 0f, 0f);
        presenterSo.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("TV presenter on " + tv.name);

        GameObject studioRoot = BuildStudioZone(layer, sb);
        Camera studioCam = studioRoot.GetComponentInChildren<Camera>(true);
        if (studioCam == null)
            return "FAIL: studio camera missing\n" + sb;

        GameObject rigGo = new GameObject(ControllerName);
        var controller = rigGo.AddComponent<TvStudioController>();
        controller.Configure(studioCam, tvPresenter, studioRoot.transform, layer, 16f / 9f);

        // Persist SerializeField refs via SerializedObject (Configure sets private fields).
        var so = new SerializedObject(controller);
        so.FindProperty("studioCamera").objectReferenceValue = studioCam;
        so.FindProperty("screenPresenter").objectReferenceValue = tvPresenter;
        so.FindProperty("studioRoot").objectReferenceValue = studioRoot.transform;
        so.FindProperty("studioLayer").intValue = layer;
        so.FindProperty("rtAspect").floatValue = 16f / 9f;
        so.ApplyModifiedPropertiesWithoutUndo();

        sb.AppendLine("Wired TvStudioController → " + studioCam.name + " → TvScreenPresenter");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        sb.AppendLine("Saved " + HomeScenePath);
        sb.AppendLine("OK");
        return sb.ToString();
    }

    private static GameObject BuildStudioZone(int layer, StringBuilder sb)
    {
        var root = new GameObject(StudioRootName);
        root.transform.position = StudioOrigin;
        SetLayerRecursive(root, layer);

        // Backdrop wall
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "StudioWall";
        wall.transform.SetParent(root.transform, false);
        wall.transform.localPosition = new Vector3(0f, 1.4f, 1.2f);
        wall.transform.localScale = new Vector3(4.5f, 2.8f, 0.12f);
        ApplyUnlitColor(wall, new Color(0.12f, 0.22f, 0.45f));

        // Desk = stretched cube
        var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
        desk.name = "StudioDesk";
        desk.transform.SetParent(root.transform, false);
        desk.transform.localPosition = new Vector3(0f, 0.55f, 0.15f);
        desk.transform.localScale = new Vector3(2.2f, 0.12f, 0.9f);
        ApplyUnlitColor(desk, new Color(0.35f, 0.28f, 0.2f));

        // Anchor = multi-color cube (news presenter placeholder)
        var anchor = BuildColorCube("NewsAnchor");
        anchor.transform.SetParent(root.transform, false);
        anchor.transform.localPosition = new Vector3(0f, 1.15f, 0.05f);
        anchor.transform.localScale = Vector3.one * 0.55f;
        anchor.AddComponent<NewsAnchorSpinner>();

        // Key light for the RT cam
        var lightGo = new GameObject("StudioKeyLight");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.localPosition = new Vector3(-1.2f, 2.4f, -1.5f);
        lightGo.transform.localRotation = Quaternion.Euler(35f, 35f, 0f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        light.color = new Color(1f, 0.97f, 0.92f);
        light.shadows = LightShadows.None;
        light.cullingMask = 1 << layer;

        // Studio camera looking at desk / anchor
        var camGo = new GameObject("TvStudioCamera");
        camGo.transform.SetParent(root.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.25f, -3.2f);
        camGo.transform.localRotation = Quaternion.Euler(5f, 0f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.tag = "Untagged";
        // Disabled until TvStudioController assigns a targetTexture at runtime.
        cam.enabled = false;
        if (layer >= 0)
            cam.cullingMask = 1 << layer;

        SetLayerRecursive(root, layer);
        sb.AppendLine("Built " + StudioRootName + " at " + StudioOrigin);
        return root;
    }

    /// <summary>
    /// Cube with six differently colored face quads (Unity default cube is one material).
    /// </summary>
    private static GameObject BuildColorCube(string name)
    {
        var root = new GameObject(name);
        Color[] colors =
        {
            new Color(0.9f, 0.2f, 0.2f), // +X red
            new Color(0.2f, 0.75f, 0.3f), // -X green
            new Color(0.25f, 0.45f, 0.95f), // +Y blue
            new Color(0.95f, 0.85f, 0.15f), // -Y yellow
            new Color(0.95f, 0.45f, 0.1f), // +Z orange
            new Color(0.7f, 0.25f, 0.85f) // -Z purple
        };

        Vector3[] positions =
        {
            new Vector3(0.5f, 0f, 0f),
            new Vector3(-0.5f, 0f, 0f),
            new Vector3(0f, 0.5f, 0f),
            new Vector3(0f, -0.5f, 0f),
            new Vector3(0f, 0f, 0.5f),
            new Vector3(0f, 0f, -0.5f)
        };

        Vector3[] euler =
        {
            new Vector3(0f, 90f, 0f),
            new Vector3(0f, -90f, 0f),
            new Vector3(-90f, 0f, 0f),
            new Vector3(90f, 0f, 0f),
            Vector3.zero,
            new Vector3(0f, 180f, 0f)
        };

        for (int i = 0; i < 6; i++)
        {
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            face.name = "Face_" + i;
            face.transform.SetParent(root.transform, false);
            face.transform.localPosition = positions[i];
            face.transform.localRotation = Quaternion.Euler(euler[i]);
            face.transform.localScale = Vector3.one;
            Object.DestroyImmediate(face.GetComponent<Collider>());
            ApplyUnlitColor(face, colors[i]);
        }

        return root;
    }

    private static void ApplyUnlitColor(GameObject go, Color color)
    {
        var renderer = go.GetComponent<Renderer>();
        if (renderer == null)
            return;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Color");
        var mat = new Material(shader) { name = go.name + "_Mat", color = color };
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", color);
        renderer.sharedMaterial = mat;
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform)
            SetLayerRecursive(child.gameObject, layer);
    }

    private static Transform FindNamedTransform(string objectName)
    {
        var transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (var t in transforms)
        {
            if (t != null && t.name == objectName)
                return t;
        }

        return null;
    }

    /// <summary>
    /// Ensures user layer "TvStudio" exists (first free slot after built-ins).
    /// </summary>
    private static int EnsureTvStudioLayer(StringBuilder sb)
    {
        int existing = LayerMask.NameToLayer(LayerName);
        if (existing >= 0)
        {
            sb.AppendLine("Layer " + LayerName + " = " + existing);
            return existing;
        }

        var tagManager = new SerializedObject(
            AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        for (int i = 8; i < layers.arraySize; i++)
        {
            SerializedProperty sp = layers.GetArrayElementAtIndex(i);
            if (sp == null)
                continue;
            if (!string.IsNullOrEmpty(sp.stringValue))
                continue;

            sp.stringValue = LayerName;
            tagManager.ApplyModifiedProperties();
            sb.AppendLine("Created layer " + LayerName + " at index " + i);
            return i;
        }

        sb.AppendLine("No free user layer slot for " + LayerName);
        return -1;
    }
}
