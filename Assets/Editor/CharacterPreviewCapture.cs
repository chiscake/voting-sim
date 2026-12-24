using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Renders CharacterPreview cameras to PNGs for roster QA.
/// Menu: Tools → Voting Sim → Capture Character Preview Screenshots
/// Batch: -executeMethod CharacterPreviewCapture.CaptureAll
/// </summary>
public static class CharacterPreviewCapture
{
    private const string ScenePath = "Assets/Scenes/Preview/CharacterPreview.unity";
    public static string OutputDir = "/opt/cursor/artifacts/character-roster";
    public static string MediaDir = "/cursor/stores/self/media/character-roster";

    [MenuItem("Tools/Voting Sim/Capture Character Preview Screenshots")]
    public static void CaptureMenu()
    {
        Debug.Log(CaptureAll());
    }

    public static string CaptureAll()
    {
        Directory.CreateDirectory(OutputDir);
        Directory.CreateDirectory(MediaDir);

        if (!File.Exists(ScenePath))
            return "FAIL missing " + ScenePath;

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // Disable all cameras, then shoot each named one
        var cams = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include);
        foreach (var c in cams)
            c.enabled = false;

        EnsureBrightLighting();

        CaptureOverview("01-overview-all-groups.png");
        CaptureGroup("Formal_M", "02b-formal-men.png");
        CaptureGroup("Formal_F", "02c-formal-women.png");
        CaptureStylePair("Formal_M", "Formal_F", "02-formal-men-women.png");
        CaptureGroup("SemiFormal_M", "03b-semiformal-men.png");
        CaptureGroup("SemiFormal_F", "03c-semiformal-women.png");
        CaptureStylePair("SemiFormal_M", "SemiFormal_F", "03-semiformal-rows.png");
        CaptureGroup("Casual_M", "04b-casual-men.png");
        CaptureGroup("Casual_F", "04c-casual-women.png");
        CaptureStylePair("Casual_M", "Casual_F", "04-casual-rows.png");

        AssetDatabase.Refresh();
        string msg = "OK → " + OutputDir + " and " + MediaDir;
        Debug.Log("[CharacterPreviewCapture] " + msg);
        return msg;
    }

    private static void EnsureBrightLighting()
    {
        // Bright flat ambient so software-GL overview keeps albedo readable
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.72f, 0.74f, 0.78f);
        RenderSettings.ambientIntensity = 1.2f;
        RenderSettings.reflectionIntensity = 0f;

        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (light.type == LightType.Directional)
            {
                light.intensity = 2.2f;
                light.shadows = LightShadows.None; // software GL shadows crush albedo
                light.transform.rotation = Quaternion.Euler(55f, -20f, 0f);
            }
        }

        var fillGo = new GameObject("CaptureFillLight");
        var fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 1.1f;
        fill.shadows = LightShadows.None;
        fillGo.transform.rotation = Quaternion.Euler(25f, 155f, 0f);

        var rimGo = new GameObject("CaptureRimLight");
        var rim = rimGo.AddComponent<Light>();
        rim.type = LightType.Directional;
        rim.intensity = 0.55f;
        rim.shadows = LightShadows.None;
        rimGo.transform.rotation = Quaternion.Euler(10f, 80f, 0f);
    }

    private static void CaptureOverview(string fileName)
    {
        var roster = GameObject.Find("CharacterRoster");
        if (roster == null)
        {
            Debug.LogWarning("[CharacterPreviewCapture] Missing CharacterRoster");
            return;
        }

        Bounds b = ComputeBounds(roster.transform);
        var temp = new GameObject("TempOverviewCam");
        var cam = temp.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.78f, 0.80f, 0.84f);
        cam.fieldOfView = 38f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 120f;

        Vector3 center = b.center + Vector3.up * 0.4f;
        float dist = Mathf.Max(b.size.x, b.size.z) * 0.95f + 6f;
        temp.transform.position = new Vector3(center.x, 5.5f, b.min.z - dist * 0.55f);
        temp.transform.LookAt(center);

        // Sample animators so Idle isn't stuck on first frame T-pose
        SampleAnimators();

        RenderCamera(cam, Path.Combine(OutputDir, fileName), 1800, 1000);
        File.Copy(Path.Combine(OutputDir, fileName), Path.Combine(MediaDir, fileName), true);
        Object.DestroyImmediate(temp);
    }

    private static void CaptureStylePair(string groupA, string groupB, string fileName)
    {
        var a = GameObject.Find(groupA);
        var b = GameObject.Find(groupB);
        if (a == null || b == null)
        {
            Debug.LogWarning($"[CharacterPreviewCapture] Missing pair {groupA}/{groupB}");
            return;
        }

        var roster = GameObject.Find("CharacterRoster");
        var hidden = new System.Collections.Generic.List<GameObject>();
        if (roster != null)
        {
            foreach (Transform child in roster.transform)
            {
                if (child.gameObject == a || child.gameObject == b)
                    continue;
                if (child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
                    hidden.Add(child.gameObject);
                }
            }
        }

        Bounds bounds = ComputeBounds(a.transform);
        bounds.Encapsulate(ComputeBounds(b.transform));

        var temp = new GameObject("TempPairCam");
        var cam = temp.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.78f, 0.80f, 0.84f);
        cam.fieldOfView = 32f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 100f;

        Vector3 center = bounds.center + Vector3.up * 0.2f;
        float dist = Mathf.Max(bounds.size.x, bounds.size.z) * 1.05f + 3.5f;
        temp.transform.position = new Vector3(center.x, center.y + 1.2f, bounds.min.z - dist);
        temp.transform.LookAt(center);

        SampleAnimators();
        RenderCamera(cam, Path.Combine(OutputDir, fileName), 1600, 900);
        File.Copy(Path.Combine(OutputDir, fileName), Path.Combine(MediaDir, fileName), true);
        Object.DestroyImmediate(temp);

        foreach (var go in hidden)
            go.SetActive(true);
    }

    private static void SampleAnimators()
    {
        foreach (var animator in Object.FindObjectsByType<Animator>(FindObjectsInactive.Exclude))
        {
            if (animator.runtimeAnimatorController == null)
                continue;
            animator.Update(0.35f);
        }
    }

    private static void CaptureGroup(string groupName, string fileName)
    {
        var group = GameObject.Find(groupName);
        if (group == null)
        {
            Debug.LogWarning("[CharacterPreviewCapture] Missing group " + groupName);
            return;
        }

        // Hide sibling style rows so the shot is only this group
        var roster = GameObject.Find("CharacterRoster");
        var hidden = new System.Collections.Generic.List<GameObject>();
        if (roster != null)
        {
            foreach (Transform child in roster.transform)
            {
                if (child.gameObject == group)
                    continue;
                if (child.gameObject.activeSelf)
                {
                    child.gameObject.SetActive(false);
                    hidden.Add(child.gameObject);
                }
            }
        }

        Bounds b = ComputeBounds(group.transform);
        var temp = new GameObject("TempCaptureCam");
        var cam = temp.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.78f, 0.80f, 0.84f);
        cam.fieldOfView = 28f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 80f;

        Vector3 center = b.center + Vector3.up * 0.15f;
        float halfW = Mathf.Max(b.extents.x, 1f);
        float halfH = Mathf.Max(b.extents.y, 1f);
        float dist = Mathf.Max(halfW / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), halfH * 2.2f) + 1.5f;
        temp.transform.position = new Vector3(center.x, center.y + 0.35f, b.min.z - dist);
        temp.transform.LookAt(center);

        SampleAnimators();
        RenderCamera(cam, Path.Combine(OutputDir, fileName), 1600, 720);
        File.Copy(Path.Combine(OutputDir, fileName), Path.Combine(MediaDir, fileName), true);
        Object.DestroyImmediate(temp);

        foreach (var go in hidden)
            go.SetActive(true);
    }

    private static void RenderCamera(Camera cam, string path, int w, int h)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        RenderTexture prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = prev;
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
        Debug.Log("[CharacterPreviewCapture] Wrote " + path);
    }

    private static Bounds ComputeBounds(Transform root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(root.position, Vector3.one);

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);
        return b;
    }
}
