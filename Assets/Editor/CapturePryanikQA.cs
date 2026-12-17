using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Frames the pryanik props in the Scene View for desktop screenshots (camera.Render is blank on llvmpipe).
/// </summary>
public static class CapturePryanikQA
{
    private const string PollingScene = "Assets/Scenes/PollingStation.unity";
    private const string HomeScene = "Assets/Scenes/Home.unity";

    [MenuItem("Voting Sim/QA/Frame Pryanik Prizes (PollingStation)")]
    public static void FramePrizes()
    {
        EditorSceneManager.OpenScene(PollingScene, OpenSceneMode.Single);
        HideBigArchitecture();
        GameObject cluster = GameObject.Find("PryanikPrizes");
        GameObject go = cluster != null ? cluster : FindByPrefix("PryanikWrapped_");
        if (go == null)
            throw new System.InvalidOperationException("No PryanikWrapped in PollingStation");
        Frame(go, new Vector3(0.55f, 0.45f, -0.55f), 0.5f);
    }

    [MenuItem("Voting Sim/QA/Frame Pryanik (Home)")]
    public static void FrameHome()
    {
        EditorSceneManager.OpenScene(HomeScene, OpenSceneMode.Single);
        HideBigArchitecture();
        GameObject go = GameObject.Find("Pryanik_0");
        if (go == null)
            throw new System.InvalidOperationException("No Pryanik_0 in Home");
        Frame(go, new Vector3(0.16f, 0.12f, -0.14f), 0.22f);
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

    private static void Frame(GameObject target, Vector3 camOffset, float minSize)
    {
        Selection.activeGameObject = null;
        SceneView sv = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
        sv.in2DMode = false;
        sv.orthographic = false;
        sv.drawGizmos = false;

        Bounds b = GetRendererBounds(target);
        float frameSize = Mathf.Max(b.extents.magnitude * 2.4f, minSize);
        sv.LookAt(b.center, Quaternion.LookRotation(-camOffset.normalized, Vector3.up), frameSize);
        sv.Repaint();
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
