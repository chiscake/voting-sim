using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Side and top-down review shots of the three PoseTest setups.
/// Menu: Voting Sim → Capture Pose Test Screenshots
/// </summary>
public static class PoseTestCapture
{
    [MenuItem("Voting Sim/Capture Pose Test Screenshots")]
    public static void CaptureMenu()
    {
        Debug.Log(CaptureAll());
    }

    public static string CaptureAll()
    {
        PoseTestSceneBuilder.ResolveCaptureDirs();
        Directory.CreateDirectory(PoseTestSceneBuilder.OutputDir);
        Directory.CreateDirectory(PoseTestSceneBuilder.MediaDir);

        if (!File.Exists(PoseTestSceneBuilder.ScenePath))
            return "FAIL missing " + PoseTestSceneBuilder.ScenePath;

        EditorSceneManager.OpenScene(PoseTestSceneBuilder.ScenePath, OpenSceneMode.Single);
        EvaluatePoses();
        Brighten();

        CaptureGroup("SofaSetup", "01-sofa-side.png", "01-sofa-top.png");
        CaptureGroup("DeskSetup", "02-desk-side.png", "02-desk-top.png");
        CaptureGroup("ChairSetup", "03-chairs-side.png", "03-chairs-top.png");
        return "OK poses captured";
    }

    private static void EvaluatePoses()
    {
        CharacterPoseDriver[] drivers = Object.FindObjectsByType<CharacterPoseDriver>(FindObjectsInactive.Exclude);
        for (int i = 0; i < drivers.Length; i++)
            drivers[i].Evaluate();
    }

    private static void Brighten()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.78f, 0.80f, 0.84f);
        Light[] lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i].type == LightType.Directional)
            {
                lights[i].intensity = 1.5f;
                lights[i].shadows = LightShadows.None;
                lights[i].transform.rotation = Quaternion.Euler(40f, 200f, 0f);
            }
        }

        if (GameObject.Find("PoseFillLight") == null)
        {
            var fill = new GameObject("PoseFillLight");
            Light light = fill.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.4f;
            light.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(25f, 180f, 0f);
        }
    }

    private static void CaptureGroup(string groupName, string sideFile, string topFile)
    {
        GameObject group = FindGroup(groupName);
        if (group == null)
        {
            Debug.LogError("Missing group " + groupName);
            return;
        }

        SetOnlyGroup(groupName);
        EvaluatePoses();

        Bounds bounds = PoseTestSceneBuilder.ComputeBounds(group.transform);
        Vector3 look = SideLook(groupName, bounds);

        var sideCamGo = new GameObject("PoseSideCam");
        Camera sideCam = sideCamGo.AddComponent<Camera>();
        sideCam.clearFlags = CameraClearFlags.SolidColor;
        sideCam.backgroundColor = new Color(0.78f, 0.80f, 0.84f);
        sideCam.fieldOfView = groupName == "SofaSetup" ? 36f : 32f;
        sideCam.nearClipPlane = 0.05f;
        sideCam.farClipPlane = 40f;
        sideCamGo.transform.position = SideCameraPosition(groupName, bounds, look);
        sideCamGo.transform.LookAt(look);
        WriteShot(sideCam, sideFile);
        Object.DestroyImmediate(sideCamGo);

        var topCamGo = new GameObject("PoseTopCam");
        Camera topCam = topCamGo.AddComponent<Camera>();
        topCam.clearFlags = CameraClearFlags.SolidColor;
        topCam.backgroundColor = new Color(0.78f, 0.80f, 0.84f);
        topCam.orthographic = true;
        topCam.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.45f;
        topCam.nearClipPlane = 0.05f;
        topCam.farClipPlane = 30f;
        topCamGo.transform.position = new Vector3(bounds.center.x, bounds.max.y + 4.5f, bounds.center.z);
        topCamGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        WriteShot(topCam, topFile);
        Object.DestroyImmediate(topCamGo);

        RestoreGroups();
    }

    private static Vector3 SideLook(string groupName, Bounds bounds)
    {
        Vector3 look = bounds.center;
        look.y = 0.72f;
        if (groupName == "SofaSetup")
            look.y = 0.78f;
        return look;
    }

    private static Vector3 SideCameraPosition(string groupName, Bounds bounds, Vector3 look)
    {
        // Three-quarter side so both sitters and the seat contact stay visible.
        if (groupName == "SofaSetup")
            return new Vector3(bounds.center.x, 1.42f, bounds.max.z + 4.4f);
        if (groupName == "DeskSetup")
            return new Vector3(look.x + 1.8f, 1.28f, look.z + 2.6f);
        return new Vector3(bounds.max.x + 2.6f, 1.12f, look.z - 0.6f);
    }

    private static GameObject FindGroup(string groupName)
    {
        Transform[] transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        for (int i = 0; i < transforms.Length; i++)
        {
            if (transforms[i] != null && transforms[i].name == groupName && transforms[i].parent == null)
                return transforms[i].gameObject;
        }

        return null;
    }

    private static void SetOnlyGroup(string groupName)
    {
        string[] names = { "SofaSetup", "DeskSetup", "ChairSetup" };
        for (int i = 0; i < names.Length; i++)
        {
            GameObject go = FindGroup(names[i]);
            if (go != null)
                go.SetActive(names[i] == groupName);
        }
    }

    private static void RestoreGroups()
    {
        string[] names = { "SofaSetup", "DeskSetup", "ChairSetup" };
        for (int i = 0; i < names.Length; i++)
        {
            GameObject go = FindGroup(names[i]);
            if (go != null)
                go.SetActive(true);
        }
    }

    private static void WriteShot(Camera cam, string fileName)
    {
        string output = Path.Combine(PoseTestSceneBuilder.OutputDir, fileName);
        string media = Path.Combine(PoseTestSceneBuilder.MediaDir, fileName);
        RenderCamera(cam, output, 1400, 900);
        File.Copy(output, media, true);
    }

    private static void RenderCamera(Camera cam, string path, int width, int height)
    {
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        RenderTexture previous = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = previous;
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
        Debug.Log("[PoseTestCapture] Wrote " + path);
    }
}
