using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Desktop Scene View capture via ReadScreenPixel (camera.Render is blank on llvmpipe).
/// Menu: Voting Sim → Capture Pryanik QA Screenshots
/// </summary>
public static class CapturePryanikQA
{
    private const string PollingScene = "Assets/Scenes/PollingStation.unity";
    private const string HomeScene = "Assets/Scenes/Home.unity";
    private const string OutWrapped = "/cursor/stores/self/media/pryanik-wrapped-pollingstation.png";
    private const string OutHome = "/cursor/stores/self/media/pryanik-unwrapped-home.png";
    private const string ArtifactsWrapped = "/opt/cursor/artifacts/pryanik-wrapped-pollingstation.png";
    private const string ArtifactsHome = "/opt/cursor/artifacts/pryanik-unwrapped-home.png";

    [MenuItem("Voting Sim/Capture Pryanik QA Screenshots")]
    public static void CaptureMenu()
    {
        Capture();
    }

    public static void Capture()
    {
        var sv = EditorWindow.GetWindow<SceneView>();
        sv.Show();
        sv.Focus();
        EditorApplication.delayCall += () =>
        {
            try
            {
                CaptureWrapped();
                EditorApplication.delayCall += () =>
                {
                    try
                    {
                        CaptureHome();
                        Debug.Log("CapturePryanikQA done");
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogError("CapturePryanikQA home failed: " + ex);
                    }
                };
            }
            catch (System.Exception ex)
            {
                Debug.LogError("CapturePryanikQA wrapped failed: " + ex);
            }
        };
    }

    public static void CaptureWrapped()
    {
        EditorSceneManager.OpenScene(PollingScene, OpenSceneMode.Single);
        HideBigArchitecture();
        // Prefer a cluster overview of several wrapped prizes
        GameObject cluster = GameObject.Find("PryanikPrizes");
        GameObject go = cluster != null ? cluster : FindByPrefix("PryanikWrapped_");
        if (go == null)
            throw new System.InvalidOperationException("No PryanikWrapped in PollingStation");
        FrameAndGrab(go, OutWrapped, ArtifactsWrapped, new Vector3(0.55f, 0.45f, -0.55f), 1.6f);
    }

    public static void CaptureHome()
    {
        EditorSceneManager.OpenScene(HomeScene, OpenSceneMode.Single);
        HideBigArchitecture();
        GameObject go = GameObject.Find("Pryanik_0");
        if (go == null)
            throw new System.InvalidOperationException("No Pryanik_0 in Home");

        int count = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (t.name.StartsWith("Pryanik_") && t.name.Length > 8 && char.IsDigit(t.name[8]))
                count++;
        }
        Debug.Log("CapturePryanikQA Home unwrapped count=" + count);
        FrameAndGrab(go, OutHome, ArtifactsHome, new Vector3(0.16f, 0.12f, -0.14f), 0.22f);
    }

    private static GameObject FindByPrefix(string prefix)
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (t.name.StartsWith(prefix))
                return t.gameObject;
        }
        return null;
    }

    private static void HideBigArchitecture()
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            string n = t.name;
            if (n == "Hall" || n == "Building" || n == "Room" || n == "Walls" || n == "Floor"
                || n == "SportsHall" || n == "Greybox" || n.StartsWith("Wall_") || n.StartsWith("Ceiling"))
            {
                t.gameObject.SetActive(false);
            }
        }
    }

    private static void FrameAndGrab(GameObject target, string outPath, string artifactPath, Vector3 camOffset, float size)
    {
        Selection.activeGameObject = target;
        SceneView sv = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
        sv.maximized = true;
        sv.in2DMode = false;
        sv.orthographic = false;
        sv.drawGizmos = false;

        Bounds b = GetRendererBounds(target);
        Vector3 pivot = b.center;
        float frameSize = Mathf.Max(b.extents.magnitude * 2.4f, size);
        Vector3 dir = camOffset.normalized;
        sv.LookAt(pivot, Quaternion.LookRotation(-dir, Vector3.up), frameSize);
        sv.Repaint();
        sv.Focus();

        // Screen-space grab of the SceneView window (works on software GL)
        Rect wr = sv.position;
        // position is in screen points; ReadScreenPixel wants bottom-left origin
        int x = Mathf.RoundToInt(wr.x);
        int y = Mathf.RoundToInt(wr.y);
        int w = Mathf.Max(64, Mathf.RoundToInt(wr.width));
        int h = Mathf.Max(64, Mathf.RoundToInt(wr.height));

        // Unity GUI y is top-down for EditorWindow.position on some platforms;
        // InternalEditorUtility.ReadScreenPixel uses bottom-left.
        // Convert: screenHeight - y - height
        int screenH = Screen.currentResolution.height;
        // Fallback: Display.main
        if (screenH < 100)
            screenH = Display.main != null ? Display.main.systemHeight : 1080;
        int readY = screenH - y - h;
        if (readY < 0)
            readY = 0;

        Color[] pixels = UnityEditorInternal.InternalEditorUtility.ReadScreenPixel(
            new Vector2(x, readY), w, h);
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.SetPixels(pixels);
        tex.Apply();

        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);
        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        File.WriteAllBytes(outPath, png);
        Directory.CreateDirectory(Path.GetDirectoryName(artifactPath));
        File.WriteAllBytes(artifactPath, png);
        Debug.Log("Wrote " + outPath + " bytes=" + png.Length + " rect=" + w + "x" + h
                  + " at " + x + "," + readY + " bounds=" + b.size);
    }

    private static Bounds GetRendererBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(go.transform.position, Vector3.one * 0.1f);
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);
        return b;
    }
}
