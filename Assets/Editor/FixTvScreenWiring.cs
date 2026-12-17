using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Dedupes Home TV wrappers, keeps a single TvScreenPresenter, rewires studio RT.
/// Batch: -executeMethod FixTvScreenWiring.Run
/// </summary>
public static class FixTvScreenWiring
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string TvPrefabPath = "Assets/Art/Interior/Home/Prefabs/TV.prefab";

    public static string Run()
    {
        var sb = new StringBuilder();

        // Prefab: one presenter on wrapper root
        var prefabRoot = PrefabUtility.LoadPrefabContents(TvPrefabPath);
        try
        {
            foreach (var p in prefabRoot.GetComponentsInChildren<TvScreenPresenter>(true))
            {
                if (p.gameObject != prefabRoot)
                {
                    sb.AppendLine("prefab remove nested presenter");
                    Object.DestroyImmediate(p);
                }
            }

            var presenter = prefabRoot.GetComponent<TvScreenPresenter>();
            if (presenter == null)
                presenter = prefabRoot.AddComponent<TvScreenPresenter>();

            DestroyLeakedDisplayMeshes(prefabRoot.transform, sb);

            presenter.EnsureDisplayReady();
            presenter.CleanupEditorPreview();

            var so = new SerializedObject(presenter);
            so.FindProperty("displayMeshOffset").floatValue = 0.012f;
            so.FindProperty("screenRoot").objectReferenceValue = presenter.ScreenRoot;
            so.FindProperty("screenRenderer").objectReferenceValue = presenter.ScreenRenderer;
            if (presenter.ScreenRoot != null)
            {
                so.FindProperty("screenMeshFilter").objectReferenceValue =
                    presenter.ScreenRoot.GetComponent<MeshFilter>();
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            DestroyLeakedDisplayMeshes(prefabRoot.transform, sb);
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, TvPrefabPath);
            sb.AppendLine("Saved TV.prefab offset=0.012 screen=" +
                          (presenter.ScreenRoot != null ? presenter.ScreenRoot.name : "null"));
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        var tvPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TvPrefabPath);
        string tvGuid = AssetDatabase.AssetPathToGUID(TvPrefabPath);

        // Destroy EVERY scene instance of the TV wrapper prefab (duplicates break RT bind).
        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.identity;
        Vector3 scale = Vector3.one;
        bool capturedPose = false;
        int removed = 0;

        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null || t.parent != null)
                continue;

            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
            if (path != TvPrefabPath && t.name != "TV")
                continue;

            // Only remove TV wrappers / raw TV roots
            bool isTvPrefab = path == TvPrefabPath;
            bool isNamedTv = t.name == "TV";
            if (!isTvPrefab && !isNamedTv)
                continue;

            if (!capturedPose)
            {
                pos = t.position;
                rot = t.rotation;
                scale = t.localScale;
                capturedPose = true;
            }

            Object.DestroyImmediate(t.gameObject);
            removed++;
        }

        sb.AppendLine("Removed TV roots=" + removed);

        // Also strip any remaining presenters (orphans)
        foreach (var p in Object.FindObjectsByType<TvScreenPresenter>(FindObjectsInactive.Include))
        {
            if (p == null)
                continue;
            sb.AppendLine("destroy leftover presenter on " + GetPath(p.transform));
            Object.DestroyImmediate(p);
        }

        DestroyLeakedDisplayMeshes(null, sb);

        var tvInstance = (GameObject)PrefabUtility.InstantiatePrefab(tvPrefab, scene);
        tvInstance.name = "TV";
        tvInstance.transform.SetPositionAndRotation(pos, rot);
        tvInstance.transform.localScale = scale;
        sb.AppendLine("Placed single TV at " + pos);

        var wrapperPresenter = tvInstance.GetComponent<TvScreenPresenter>();
        if (wrapperPresenter == null)
            wrapperPresenter = tvInstance.AddComponent<TvScreenPresenter>();
        wrapperPresenter.EnsureDisplayReady();
        wrapperPresenter.CleanupEditorPreview();

        // Persist before BuildTvNewsStudio — it reopens Home from disk.
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        string studio = BuildTvNewsStudio.Build();
        sb.AppendLine(studio);

        // Build may have touched TV; strip any nested presenters again, keep root only.
        scene = EditorSceneManager.GetActiveScene();
        foreach (var p in Object.FindObjectsByType<TvScreenPresenter>(FindObjectsInactive.Include))
        {
            if (p == null || !p.gameObject.scene.IsValid())
                continue;
            if (p.transform.parent == null && p.gameObject.name == "TV")
                continue;
            sb.AppendLine("post-studio remove " + GetPath(p.transform));
            Object.DestroyImmediate(p);
        }

        // Ensure controller points at root presenter
        wrapperPresenter = null;
        foreach (var p in Object.FindObjectsByType<TvScreenPresenter>(FindObjectsInactive.Include))
        {
            if (p != null && p.gameObject.scene.IsValid() && p.transform.parent == null && p.name == "TV")
            {
                wrapperPresenter = p;
                break;
            }
        }
        var rig = GameObject.Find("TvStudioRig");
        if (rig != null && wrapperPresenter != null)
        {
            var studioController = rig.GetComponent<TvStudioController>();
            if (studioController != null)
            {
                var cso = new SerializedObject(studioController);
                cso.FindProperty("screenPresenter").objectReferenceValue = wrapperPresenter;
                cso.ApplyModifiedPropertiesWithoutUndo();
                sb.AppendLine("rewired controller → root TV presenter");
            }
        }

        int scenePresenters = 0;
        foreach (var p in Object.FindObjectsByType<TvScreenPresenter>(FindObjectsInactive.Include))
        {
            // Count only scene objects (not assets)
            if (p != null && p.gameObject.scene.IsValid())
                scenePresenters++;
        }
        sb.AppendLine("scenePresenters=" + scenePresenters);

        var boundController = Object.FindAnyObjectByType<TvStudioController>();
        if (boundController != null)
        {
            var cso = new SerializedObject(boundController);
            var bound = cso.FindProperty("screenPresenter").objectReferenceValue as TvScreenPresenter;
            sb.AppendLine("controller→" + (bound != null ? GetPath(bound.transform) : "null"));
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        sb.AppendLine("OK guid=" + tvGuid);
        Debug.Log(sb.ToString());
        return sb.ToString();
    }

    private static void DestroyLeakedDisplayMeshes(Transform root, StringBuilder sb)
    {
        Transform[] transforms = root != null
            ? root.GetComponentsInChildren<Transform>(true)
            : Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);

        foreach (var t in transforms)
        {
            if (t == null)
                continue;
            if (t.name == "TvScreenDisplayMesh" || t.name.StartsWith("TvScreenDisplayMesh"))
            {
                sb.AppendLine("destroy " + GetPath(t));
                Object.DestroyImmediate(t.gameObject);
            }
        }
    }

    private static string GetPath(Transform t)
    {
        string p = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            p = t.name + "/" + p;
        }
        return p;
    }
}
