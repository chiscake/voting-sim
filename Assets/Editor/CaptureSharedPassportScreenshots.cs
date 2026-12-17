using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Offline camera captures of the Shared Passport on the Home Table (closed + open).
/// Works in batchmode (-nographics). Prefer this over SceneView for Cloud Agents.
/// Batch: -executeMethod CaptureSharedPassportScreenshots.Capture
/// </summary>
public static class CaptureSharedPassportScreenshots
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string OutDir = "/cursor/stores/self/media/passport";

    public static void Capture()
    {
        Directory.CreateDirectory(OutDir);
        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("FAIL open Home");
            EditorApplication.Exit(1);
            return;
        }

        PassportOpenable passport = Object.FindFirstObjectByType<PassportOpenable>();
        if (passport == null)
        {
            Debug.LogError("FAIL no PassportOpenable in Home");
            EditorApplication.Exit(2);
            return;
        }

        Transform roof = FindDeep(null, "Roof");
        if (roof != null)
            roof.gameObject.SetActive(false);

        // Unlit-ish look under software GL: disable realtime lights contribution via ambient
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white;

        var camGo = new GameObject("PassportCaptureCam");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.55f, 0.58f, 0.62f);
        cam.fieldOfView = 35f;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 50f;
        cam.allowHDR = false;
        cam.allowMSAA = false;

        Vector3 focus = passport.transform.position + new Vector3(0.05f, 0.01f, 0f);

        passport.SetOpen(false, instant: true);
        PlaceCam(camGo.transform, focus, new Vector3(0.22f, 0.28f, -0.18f));
        SaveCam(cam, Path.Combine(OutDir, "passport-closed-on-table.png"));

        passport.SetOpen(true, instant: true);
        PlaceCam(camGo.transform, focus + new Vector3(-0.02f, 0.02f, 0f), new Vector3(0.18f, 0.32f, -0.22f));
        SaveCam(cam, Path.Combine(OutDir, "passport-open-on-table.png"));

        Object.DestroyImmediate(camGo);
        Debug.Log("OK screenshots → " + OutDir);
        EditorApplication.Exit(0);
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
        var prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = prev;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(rt);
        long len = new FileInfo(path).Length;
        Debug.Log("Wrote " + path + " bytes=" + len);
        if (len < 1000)
            Debug.LogWarning("Screenshot suspiciously small: " + path);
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
