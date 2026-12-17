using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;

/// <summary>
/// Scene View captures for sit / TV-zoom QA. Requires a headed Editor (DISPLAY set).
/// Menu: Voting Sim → Capture Sit TV Zoom Screenshots
/// Batch (headed): -executeMethod SitTvZoomCapture.CaptureAll
/// </summary>
public static class SitTvZoomCapture
{
    public static string OutputDir = "/opt/cursor/artifacts/sit-tv-zoom";

    [MenuItem("Voting Sim/Capture Sit TV Zoom Screenshots")]
    public static void CaptureMenu()
    {
        Debug.Log(CaptureAll());
    }

    public static string CaptureAll()
    {
        Directory.CreateDirectory(OutputDir);
        WireSitSeats.Wire();

        var sb = new System.Text.StringBuilder();
        sb.AppendLine(CaptureHome());
        sb.AppendLine(CapturePolling());
        sb.AppendLine("OK → " + OutputDir);
        Debug.Log(sb.ToString());
        return sb.ToString();
    }

    private static string CaptureHome()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Home.unity", OpenSceneMode.Single);
        SitInteractable sofa = null;
        foreach (var s in Object.FindObjectsByType<SitInteractable>(FindObjectsInactive.Include))
        {
            if (s.EnableSofaTvZoom || s.name == "Sofa")
            {
                sofa = s;
                break;
            }
        }

        if (sofa == null)
            return "FAIL sofa";

        // Marker at seated eye
        var marker = CreateMarker(sofa.SitAnchor.position + Vector3.up * 0.875f, Color.cyan, "SofaSitMarker");

        FrameAndShot(sofa.gameObject, Path.Combine(OutputDir, "01-sofa-sit.png"), new Vector3(2.2f, 1.4f, 1.8f));

        // Zoom proof: frame TV tightly (simulates look+zoom subject)
        Transform tv = sofa.TvTarget;
        if (tv == null)
        {
            var p = Object.FindAnyObjectByType<TvScreenPresenter>();
            tv = p != null ? p.transform : GameObject.Find("TV")?.transform;
        }

        if (tv != null)
            FrameAndShot(tv.gameObject, Path.Combine(OutputDir, "03-sofa-tv-zoom.png"), new Vector3(0.9f, 0.2f, 0f), fov: 32f);
        else
            FrameAndShot(sofa.gameObject, Path.Combine(OutputDir, "03-sofa-tv-zoom.png"), new Vector3(1.2f, 0.9f, 0.2f), fov: 32f);

        Object.DestroyImmediate(marker);
        return "Home ok";
    }

    private static string CapturePolling()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/PollingStation.unity", OpenSceneMode.Single);
        SitInteractable chair = null;
        foreach (var s in Object.FindObjectsByType<SitInteractable>(FindObjectsInactive.Include))
        {
            if (s.gameObject.name.Contains("OfficeChair"))
            {
                chair = s;
                break;
            }
        }

        if (chair == null)
            return "FAIL chair";

        var marker = CreateMarker(chair.SitAnchor.position + Vector3.up * 0.875f, Color.yellow, "ChairSitMarker");
        // Pull back so desk + right chair are visible
        FrameAndShot(chair.gameObject, Path.Combine(OutputDir, "02-polling-right-chair-sit.png"), new Vector3(2.5f, 2.0f, 2.0f));
        Object.DestroyImmediate(marker);
        return "Polling ok " + chair.name;
    }

    private static GameObject CreateMarker(Vector3 eye, Color color, string name)
    {
        var marker = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        marker.name = name;
        Object.DestroyImmediate(marker.GetComponent<Collider>());
        marker.transform.position = eye - Vector3.up * 0.55f;
        marker.transform.localScale = new Vector3(0.35f, 0.55f, 0.35f);
        var r = marker.GetComponent<Renderer>();
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        if (r != null && shader != null)
        {
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            r.sharedMaterial = mat;
        }

        return marker;
    }

    private static void FrameAndShot(GameObject target, string path, Vector3 viewOffset, float fov = 50f)
    {
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv == null)
            sv = EditorWindow.CreateWindow<SceneView>();

        Selection.activeGameObject = target;
        sv.FrameSelected(false);

        Bounds b = ComputeBounds(target.transform);
        Vector3 pivot = b.center;
        if (b.size.sqrMagnitude < 0.01f)
            pivot = target.transform.position;

        sv.pivot = pivot;
        sv.rotation = Quaternion.LookRotation(-viewOffset.normalized, Vector3.up);
        float size = Mathf.Max(b.size.magnitude, 1.2f) * 1.1f;
        sv.size = size;
        sv.cameraSettings.fieldOfView = fov;
        sv.drawGizmos = false;
        sv.Repaint();

        // Force camera alignment
        Camera cam = sv.camera;
        if (cam != null)
        {
            cam.transform.position = pivot + viewOffset.normalized * Mathf.Max(size * 1.4f, viewOffset.magnitude);
            cam.transform.LookAt(pivot, Vector3.up);
            cam.fieldOfView = fov;
        }

        sv.Repaint();
        // Give the GUI a tick
        System.Threading.Thread.Sleep(200);

        CaptureSceneView(sv, path);
    }

    private static void CaptureSceneView(SceneView sv, string path)
    {
        sv.Focus();
        sv.Repaint();
        System.Threading.Thread.Sleep(150);

        Rect r = sv.position;
        // Fallback: render SceneView camera to texture
        Camera cam = sv.camera;
        if (cam == null)
        {
            Debug.LogError("No SceneView camera for " + path);
            return;
        }

        int w = 1280;
        int h = 720;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        RenderTexture prev = cam.targetTexture;
        float prevFov = cam.fieldOfView;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = prev;
        cam.fieldOfView = prevFov;
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(rt);
        Debug.Log("Wrote " + path + " bytes=" + new FileInfo(path).Length);
    }

    private static Bounds ComputeBounds(Transform root)
    {
        Bounds b = new Bounds(root.position, Vector3.zero);
        bool has = false;
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }

        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            Bounds lb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = lb.center + Vector3.Scale(lb.extents, new Vector3(
                    (i & 1) == 0 ? -1 : 1,
                    (i & 2) == 0 ? -1 : 1,
                    (i & 4) == 0 ? -1 : 1));
                Vector3 w = mf.transform.TransformPoint(corner);
                if (!has) { b = new Bounds(w, Vector3.zero); has = true; }
                else b.Encapsulate(w);
            }
        }

        return b;
    }
}
