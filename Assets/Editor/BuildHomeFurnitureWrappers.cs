using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Home art prefab wrappers (Visual FBX + sibling Colliders) after the Room
/// furniture split, then places them in Home.unity and rewires TV/Door.
/// Batch: -executeMethod BuildHomeFurnitureWrappers.Build
/// </summary>
public static class BuildHomeFurnitureWrappers
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string PrefabDir = "Assets/Art/Interior/Home/Prefabs";
    private const string ModelsDir = "Assets/Art/Interior/Home/Models";
    private const string RoomFbxGuid = "13f363fa78f160149b99b633629cbd86";

    private static readonly string[] FurnitureNames =
    {
        "Cabinet", "Chair", "CoffeeTable", "Sofa", "Table", "TV"
    };

    private struct BoxSpec
    {
        public string Name;
        public Vector3 Center;
        public Vector3 Size;
        public bool DoorInteractable;
        public bool MeshFromVisual;
        public string MeshChildName;
    }

    [MenuItem("Voting Sim/Build Home Furniture Wrappers")]
    public static void BuildMenu()
    {
        string result = Build();
        Debug.Log(result);
        EditorUtility.DisplayDialog("Home Furniture Wrappers", result, "OK");
    }

    public static string Build()
    {
        var sb = new StringBuilder();
        AssetDatabase.Refresh();

        if (!AssetDatabase.IsValidFolder(PrefabDir))
        {
            if (!AssetDatabase.IsValidFolder("Assets/Art/Interior/Home"))
                AssetDatabase.CreateFolder("Assets/Art/Interior", "Home");
            AssetDatabase.CreateFolder("Assets/Art/Interior/Home", "Prefabs");
        }

        // Import / rematerialize FBXs
        string[] modelPaths =
        {
            ModelsDir + "/Room.fbx",
            ModelsDir + "/Cabinet.fbx",
            ModelsDir + "/Chair.fbx",
            ModelsDir + "/CoffeeTable.fbx",
            ModelsDir + "/Sofa.fbx",
            ModelsDir + "/Table.fbx",
            ModelsDir + "/TV.fbx"
        };
        foreach (string path in modelPaths)
        {
            if (!System.IO.File.Exists(path))
                return "FAIL missing " + path;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            sb.AppendLine("Imported " + path);
        }

        EnsureLocalMaterialRemaps(ModelsDir + "/Room.fbx", new[] { "M_Floor", "M_Wallpaper" }, sb);
        EnsureScreenOffRemap(ModelsDir + "/TV.fbx", sb);

        // Room shell wrapper
        var roomBoxes = new List<BoxSpec>
        {
            new BoxSpec { Name = "Floor", Center = new Vector3(0f, -0.1f, 0f), Size = new Vector3(4.5f, 0.2f, 6.2f) },
            new BoxSpec { Name = "Roof", Center = new Vector3(0f, 2.6f, 0f), Size = new Vector3(4.5f, 0.2f, 6.2f) },
            new BoxSpec { Name = "Window", Center = new Vector3(0f, 1.475f, 2.8745f), Size = new Vector3(2.244f, 1.485f, 0.0763f) },
            new BoxSpec { Name = "Door", Center = new Vector3(2.027f, 1.005f, -1.9f), Size = new Vector3(0.0659f, 2f, 0.99f), DoorInteractable = true },
            new BoxSpec { Name = "Blackout", Center = new Vector3(3.25f, 1.15f, -1.9f), Size = new Vector3(2f, 2.7f, 2f) },
            new BoxSpec { Name = "Lamp", Center = new Vector3(0f, 2.425f, 0f), Size = new Vector3(0.3f, 0.09f, 0.3f) },
            new BoxSpec { Name = "LightSwitch", Center = new Vector3(1.945f, 0.9f, -1.2f), Size = new Vector3(0.02f, 0.06f, 0.06f) },
            new BoxSpec { Name = "LightSwitchButton", Center = new Vector3(2.006f, 0.728f, -1.2f), Size = new Vector3(0.004f, 0.045f, 0.045f) },
            new BoxSpec { Name = "Walls", MeshFromVisual = true, MeshChildName = "Walls" }
        };
        string roomPrefab = CreateWrapper("Room", ModelsDir + "/Room.fbx", roomBoxes, sb);

        // Furniture wrappers — centers match prior Room FBX child overrides (room space).
        CreateWrapper("Cabinet", ModelsDir + "/Cabinet.fbx", new List<BoxSpec>
        {
            new BoxSpec { Name = "Body", Center = new Vector3(1.6685f, 1.05f, 0f), Size = new Vector3(0.563f, 2.1f, 2.2f) }
        }, sb);
        CreateWrapper("Chair", ModelsDir + "/Chair.fbx", new List<BoxSpec>
        {
            // Match monolithic Room Unity bounds (Z was flipped when Chair kept rotZ=180).
            new BoxSpec { Name = "Body", Center = new Vector3(0f, 0.438f, 2.158f), Size = new Vector3(0.42f, 0.877f, 0.484f) }
        }, sb);
        CreateWrapper("CoffeeTable", ModelsDir + "/CoffeeTable.fbx", new List<BoxSpec>
        {
            // Match monolithic Room Unity bounds (loc -0.36 Blender → +0.36 Unity X).
            new BoxSpec { Name = "Body", Center = new Vector3(0.36f, 0.2f, 0f), Size = new Vector3(0.52f, 0.4f, 1.05f) }
        }, sb);
        CreateWrapper("Sofa", ModelsDir + "/Sofa.fbx", new List<BoxSpec>
        {
            // MeshCollider tracks Visual/Sofa (box center had wrong X sign vs mesh at x≈-1.13).
            new BoxSpec { Name = "Body", MeshFromVisual = true, MeshChildName = "Sofa" }
        }, sb);
        CreateWrapper("Table", ModelsDir + "/Table.fbx", new List<BoxSpec>
        {
            new BoxSpec { Name = "Body", Center = new Vector3(0f, 0.385f, 2.4f), Size = new Vector3(1.2f, 0.77f, 0.6f) }
        }, sb);
        string tvPrefab = CreateWrapper("TV", ModelsDir + "/TV.fbx", new List<BoxSpec>
        {
            new BoxSpec { Name = "Body", Center = new Vector3(1.717f, 0.927f, 0f), Size = new Vector3(0.08f, 0.656f, 0.984f) }
        }, sb, addTvPresenter: true);

        // Place into Home scene
        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
            return "FAIL open Home\n" + sb;

        // Capture prior Room root transform (identity expected).
        Transform oldRoom = FindNamed("Room");
        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.identity;
        Vector3 scale = Vector3.one;
        if (oldRoom != null)
        {
            pos = oldRoom.position;
            rot = oldRoom.rotation;
            scale = oldRoom.localScale;
            Object.DestroyImmediate(oldRoom.gameObject);
            sb.AppendLine("Removed old Room instance");
        }
        else
        {
            // PrefabInstance root may still be named Room via override
            RemoveRoomPrefabInstances(sb);
        }

        // Also remove any leftover raw furniture roots if present
        foreach (string name in FurnitureNames)
        {
            Transform t = FindNamed(name);
            if (t != null && PrefabUtility.IsPartOfPrefabInstance(t.gameObject))
            {
                // Only destroy if it was a top-level leftover, not under a wrapper we just placed
            }
        }

        GameObject roomInstance = PrefabUtility.InstantiatePrefab(
            AssetDatabase.LoadAssetAtPath<GameObject>(roomPrefab), scene) as GameObject;
        roomInstance.transform.SetPositionAndRotation(pos, rot);
        roomInstance.transform.localScale = scale;
        sb.AppendLine("Placed Room wrapper");

        foreach (string name in FurnitureNames)
        {
            string prefabPath = PrefabDir + "/" + name + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
                return "FAIL missing prefab " + prefabPath + "\n" + sb;
            GameObject inst = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
            inst.transform.SetPositionAndRotation(pos, rot);
            inst.transform.localScale = scale;
            sb.AppendLine("Placed " + name);
        }

        // Wire TvScreenPresenter onto TV wrapper (finds Screen under Visual)
        Transform tvRoot = FindNamed("TV");
        if (tvRoot == null)
            return "FAIL TV wrapper missing after place\n" + sb;
        var presenter = tvRoot.GetComponent<TvScreenPresenter>();
        if (presenter == null)
            presenter = tvRoot.gameObject.AddComponent<TvScreenPresenter>();
        presenter.EnsureDisplayReady();
        presenter.CleanupEditorPreview();
        sb.AppendLine("TvScreenPresenter on TV wrapper; screenRoot=" +
                      (presenter.ScreenRoot != null ? presenter.ScreenRoot.name : "null"));

        // Persist presenter SerializeFields
        var soPresenter = new SerializedObject(presenter);
        soPresenter.FindProperty("screenRoot").objectReferenceValue = presenter.ScreenRoot;
        soPresenter.FindProperty("screenRenderer").objectReferenceValue = presenter.ScreenRenderer;
        if (presenter.ScreenRoot != null)
        {
            soPresenter.FindProperty("screenMeshFilter").objectReferenceValue =
                presenter.ScreenRoot.GetComponent<MeshFilter>();
        }
        soPresenter.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.RecordPrefabInstancePropertyModifications(presenter);

        // DoorInteractable already on Room Colliders/Door from wrapper bake; verify settings
        var doors = Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include);
        foreach (var door in doors)
        {
            var so = new SerializedObject(door);
            so.FindProperty("changeScene").boolValue = true;
            so.FindProperty("targetSceneName").stringValue = "PollingStation";
            so.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine("DoorInteractable → PollingStation on " + door.gameObject.name);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        // Re-wire TV news studio controller to new TV presenter
        string studioResult = BuildTvNewsStudio.Build();
        sb.AppendLine(studioResult);

        sb.AppendLine("OK roomPrefab=" + roomPrefab + " tvPrefab=" + tvPrefab);
        return sb.ToString();
    }

    private static string CreateWrapper(
        string name,
        string fbxPath,
        List<BoxSpec> boxes,
        StringBuilder sb,
        bool addTvPresenter = false)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbx == null)
            throw new System.InvalidOperationException("FBX missing " + fbxPath);

        var root = new GameObject(name);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        GameObject visualInstance = PrefabUtility.InstantiatePrefab(fbx, visual.transform) as GameObject;
        if (visualInstance != null)
        {
            visualInstance.name = name;
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.identity;
            visualInstance.transform.localScale = Vector3.one;
        }

        var colliders = new GameObject("Colliders");
        colliders.transform.SetParent(root.transform, false);

        foreach (BoxSpec box in boxes)
        {
            var child = new GameObject(box.Name);
            child.transform.SetParent(colliders.transform, false);
            if (box.MeshFromVisual)
            {
                Mesh mesh = FindMeshInHierarchy(visual.transform, box.MeshChildName);
                var mc = child.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
                mc.convex = false;
            }
            else
            {
                var bc = child.AddComponent<BoxCollider>();
                bc.center = box.Center;
                bc.size = box.Size;
                if (box.DoorInteractable)
                {
                    var door = child.AddComponent<DoorInteractable>();
                    var so = new SerializedObject(door);
                    so.FindProperty("changeScene").boolValue = true;
                    so.FindProperty("targetSceneName").stringValue = "PollingStation";
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        if (addTvPresenter)
        {
            var presenter = root.AddComponent<TvScreenPresenter>();
            presenter.EnsureDisplayReady();
            presenter.CleanupEditorPreview();
            var soPresenter = new SerializedObject(presenter);
            soPresenter.FindProperty("displayMeshOffset").floatValue = 0.012f;
            soPresenter.FindProperty("screenRoot").objectReferenceValue = presenter.ScreenRoot;
            soPresenter.FindProperty("screenRenderer").objectReferenceValue = presenter.ScreenRenderer;
            if (presenter.ScreenRoot != null)
            {
                soPresenter.FindProperty("screenMeshFilter").objectReferenceValue =
                    presenter.ScreenRoot.GetComponent<MeshFilter>();
            }
            soPresenter.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine("TV prefab Screen=" + (presenter.ScreenRoot != null ? presenter.ScreenRoot.name : "null"));
        }

        string prefabPath = PrefabDir + "/" + name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        sb.AppendLine("Wrote " + prefabPath + " boxes=" + boxes.Count);
        return prefabPath;
    }

    private static Mesh FindMeshInHierarchy(Transform root, string childName)
    {
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf != null && mf.gameObject.name == childName && mf.sharedMesh != null)
                return mf.sharedMesh;
        }
        return null;
    }

    private static void EnsureLocalMaterialRemaps(string fbxPath, string[] materialNames, StringBuilder sb)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
            return;
        bool dirty = false;
        foreach (string matName in materialNames)
        {
            string matPath = matName == "M_Floor" || matName == "M_Wallpaper"
                ? "Assets/Art/Interior/Home/Materials/" + matName + ".mat"
                : "Assets/Art/Shared/Materials/" + matName + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                sb.AppendLine("WARN missing mat " + matPath);
                continue;
            }
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), matName), mat);
            dirty = true;
        }
        if (dirty)
        {
            importer.SaveAndReimport();
            sb.AppendLine("Remapped location mats on " + fbxPath);
        }
    }

    private static void EnsureScreenOffRemap(string fbxPath, StringBuilder sb)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
            return;
        var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Shared/Materials/M_ScreenOff.mat");
        if (mat == null)
        {
            sb.AppendLine("WARN missing M_ScreenOff");
            return;
        }
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_ScreenOff"), mat);
        var matte = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Shared/Materials/M_Matte.mat");
        if (matte != null)
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_Matte"), matte);
        importer.SaveAndReimport();
        sb.AppendLine("Remapped TV screen mats on " + fbxPath);
    }

    private static Transform FindNamed(string objectName)
    {
        var transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (var t in transforms)
        {
            if (t != null && t.name == objectName && t.parent == null)
                return t;
        }
        foreach (var t in transforms)
        {
            if (t != null && t.name == objectName)
                return t;
        }
        return null;
    }

    private static void RemoveRoomPrefabInstances(StringBuilder sb)
    {
        var transforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (var t in transforms)
        {
            if (t == null || t.parent != null)
                continue;
            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject);
            if (!string.IsNullOrEmpty(path) && path.EndsWith("Room.fbx"))
            {
                Object.DestroyImmediate(t.gameObject);
                sb.AppendLine("Removed raw Room.fbx instance");
            }
        }
    }
}
