using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Audits and restores Home Room + PollingStation SchoolSportsHall geometry colliders
/// on durable Visual+Colliders prefab wrappers (survives FBX reimport).
/// Batch: -executeMethod FixRoomGeometryColliders.Run
/// </summary>
public static class FixRoomGeometryColliders
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string PollingScenePath = "Assets/Scenes/PollingStation.unity";
    private const string HomeRoomPrefabPath = "Assets/Art/Interior/Home/Prefabs/Room.prefab";
    private const string HallPrefabDir = "Assets/Art/Interior/PollingStation/Prefabs";
    private const string HallPrefabPath = HallPrefabDir + "/SchoolSportsHall.prefab";
    private const string HallFbxPath = "Assets/Art/Interior/PollingStation/Models/SchoolSportsHall.fbx";
    private const string ReportPath = "Temp/room-geometry-colliders-report.txt";

    private struct BoxSpec
    {
        public string Name;
        public Vector3 Center;
        public Vector3 Size;
    }

    private const string MediaDir = "/cursor/stores/self/media/room-ceiling-collision";

    [MenuItem("Voting Sim/Fix Room Geometry Colliders")]
    public static void RunMenu()
    {
        string result = Run();
        Debug.Log(result);
        EditorUtility.DisplayDialog("Room Geometry Colliders", result, "OK");
    }

    /// <summary>Fix + write proof PNGs under media/room-ceiling-collision.</summary>
    public static string RunAndCapture()
    {
        string result = Run();
        result += "\n" + CaptureProofs();
        return result;
    }

    public static string CaptureProofs()
    {
        var sb = new StringBuilder();
        Directory.CreateDirectory(MediaDir);

        EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        Physics.SyncTransforms();
        Transform room = FindNamed("Room");
        Transform roof = room != null ? room.Find("Colliders/Roof") : null;
        if (roof != null)
        {
            string path = Path.Combine(MediaDir, "home-roof-collider.png");
            CaptureBoundsShot(roof.GetComponent<Collider>().bounds, new Vector3(0f, -1f, 0.35f), path, sb, "Home Roof");
        }

        // CharacterController ceiling probe (no Play Mode): capsule cast up.
        Vector3 probe = new Vector3(1.2f, 1f, 1.5f);
        bool blocked = Physics.SphereCast(probe, 0.32f, Vector3.up, out RaycastHit hit, 3f);
        sb.AppendLine(blocked
            ? $"Home spherecast UP blocked by {hit.collider.name} at y={hit.point.y:F2}"
            : "Home spherecast UP NOT blocked");

        EditorSceneManager.OpenScene(PollingScenePath, OpenSceneMode.Single);
        Physics.SyncTransforms();
        Transform hall = FindNamed("SchoolSportsHall");
        Transform floor = hall != null ? hall.Find("Colliders/Floor") : null;
        Transform hallRoof = hall != null ? hall.Find("Colliders/Roof") : null;
        if (floor != null)
        {
            string path = Path.Combine(MediaDir, "polling-floor-collider.png");
            CaptureBoundsShot(floor.GetComponent<Collider>().bounds, new Vector3(0.2f, 1f, 0.2f), path, sb, "Polling Floor");
        }
        if (hallRoof != null)
        {
            string path = Path.Combine(MediaDir, "polling-roof-collider.png");
            CaptureBoundsShot(hallRoof.GetComponent<Collider>().bounds, new Vector3(0f, -1f, 0.25f), path, sb, "Polling Roof");
        }

        if (hall != null)
        {
            Vector3 origin = hall.TransformPoint(new Vector3(0f, 3f, 0f));
            bool up = Physics.Raycast(origin, Vector3.up, out RaycastHit ru, 10f);
            bool down = Physics.Raycast(origin, Vector3.down, out RaycastHit rd, 10f);
            sb.AppendLine(up
                ? $"Polling clear UP from y=3 hit {ru.collider.name} dist={ru.distance:F2}"
                : "Polling clear UP MISS");
            sb.AppendLine(down
                ? $"Polling clear DOWN from y=3 hit {rd.collider.name} dist={rd.distance:F2}"
                : "Polling clear DOWN MISS");
        }

        File.WriteAllText(Path.Combine(MediaDir, "verify.txt"), sb.ToString());
        Debug.Log(sb.ToString());
        return sb.ToString();
    }

    private static void CaptureBoundsShot(Bounds bounds, Vector3 dirFromCenter, string path, StringBuilder sb, string label)
    {
        var go = new GameObject("TempProofCam");
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.15f, 0.17f, 0.2f, 1f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 80f;
            Vector3 viewDir = dirFromCenter.normalized;
            float dist = Mathf.Max(bounds.extents.magnitude * 1.8f, 2f);
            go.transform.position = bounds.center - viewDir * dist;
            go.transform.LookAt(bounds.center);

            // Draw collider wire via a temporary cube matching bounds (visible in Game/cam render).
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = label + "_ColliderMarker";
            marker.transform.position = bounds.center;
            marker.transform.localScale = bounds.size;
            var rend = marker.GetComponent<Renderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");
            var mat = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            mat.color = new Color(0.2f, 0.9f, 0.35f, 0.35f);
            rend.sharedMaterial = mat;
            Object.DestroyImmediate(marker.GetComponent<Collider>());

            int w = 1280;
            int h = 720;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(marker);
            sb.AppendLine("Wrote " + path + " bounds=" + bounds);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    public static string Run()
    {
        var sb = new StringBuilder();
        AssetDatabase.Refresh();

        sb.AppendLine("=== BEFORE Home Room ===");
        AuditPrefab(HomeRoomPrefabPath, sb);
        EnsureHomeRoomCeiling(sb);
        FixHomeSceneRoofActive(sb);

        sb.AppendLine("=== AFTER Home Room ===");
        AuditPrefab(HomeRoomPrefabPath, sb);

        sb.AppendLine("=== BEFORE Polling Hall (scene FBX / prefab) ===");
        AuditSceneHall(sb);

        BuildOrUpdateHallWrapper(sb);
        ReplaceHallInScene(sb);
        EnsureBallotBoxCollider(sb);

        sb.AppendLine("=== AFTER Polling Hall wrapper ===");
        AuditPrefab(HallPrefabPath, sb);

        sb.AppendLine("=== Raycast verification ===");
        VerifyHomeRays(sb);
        VerifyPollingRays(sb);

        string report = sb.ToString();
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath) ?? "Temp");
        File.WriteAllText(ReportPath, report);
        Debug.Log(report);
        return report;
    }

    private static void FixHomeSceneRoofActive(StringBuilder sb)
    {
        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        Transform room = FindNamed("Room");
        if (room == null)
        {
            sb.AppendLine("WARN Home Room instance missing");
            return;
        }

        Transform roof = FindChildNamed(room, "Roof");
        // Prefer Colliders/Roof over Visual/.../Roof
        Transform colliders = room.Find("Colliders");
        if (colliders != null)
        {
            Transform colliderRoof = colliders.Find("Roof");
            if (colliderRoof != null)
                roof = colliderRoof;
        }

        if (roof == null)
        {
            sb.AppendLine("WARN Colliders/Roof missing on Home Room instance");
            return;
        }

        if (!roof.gameObject.activeSelf)
        {
            roof.gameObject.SetActive(true);
            PrefabUtility.RecordPrefabInstancePropertyModifications(roof.gameObject);
            sb.AppendLine("Re-enabled inactive Colliders/Roof on Home scene Room instance");
        }
        else
        {
            sb.AppendLine("Home Colliders/Roof already active");
        }

        // Drop stale m_IsActive=0 override if still present after SetActive.
        var mods = PrefabUtility.GetPropertyModifications(room.gameObject);
        if (mods != null)
        {
            var kept = new List<PropertyModification>();
            int removed = 0;
            foreach (var mod in mods)
            {
                if (mod != null &&
                    mod.target != null &&
                    mod.target.name == "Roof" &&
                    mod.propertyPath == "m_IsActive" &&
                    mod.value == "0")
                {
                    removed++;
                    continue;
                }
                kept.Add(mod);
            }
            if (removed > 0)
            {
                PrefabUtility.SetPropertyModifications(room.gameObject, kept.ToArray());
                sb.AppendLine($"Removed {removed} Roof m_IsActive=0 prefab override(s)");
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("Saved " + HomeScenePath);
    }

    private static void EnsureHomeRoomCeiling(StringBuilder sb)
    {
        var root = PrefabUtility.LoadPrefabContents(HomeRoomPrefabPath);
        try
        {
            Transform colliders = root.transform.Find("Colliders");
            if (colliders == null)
            {
                colliders = new GameObject("Colliders").transform;
                colliders.SetParent(root.transform, false);
                sb.AppendLine("Created missing Colliders root on Room.prefab");
            }

            // Align Roof box to visual Roof renderer bounds (Unity Y-up).
            Bounds? roofBounds = FindRendererBounds(root.transform, "Roof");
            Transform roof = colliders.Find("Roof");
            if (roof == null)
            {
                roof = new GameObject("Roof").transform;
                roof.SetParent(colliders, false);
                sb.AppendLine("Created missing Colliders/Roof");
            }

            var roofBox = roof.GetComponent<BoxCollider>();
            if (roofBox == null)
                roofBox = roof.gameObject.AddComponent<BoxCollider>();

            if (roofBounds.HasValue)
            {
                Bounds b = roofBounds.Value;
                // Convert world bounds of nested visual into Colliders-local space.
                Vector3 localCenter = colliders.InverseTransformPoint(b.center);
                Vector3 localSize = Quaternion.Inverse(colliders.rotation) * b.size;
                localSize = new Vector3(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y), Mathf.Abs(localSize.z));
                // Thicken slightly so CharacterController jump cannot tunnel thin slabs.
                localSize.y = Mathf.Max(localSize.y, 0.35f);
                roofBox.center = localCenter;
                roofBox.size = localSize;
                roofBox.isTrigger = false;
                roofBox.enabled = true;
                sb.AppendLine($"Roof BoxCollider from visual bounds center={localCenter} size={localSize}");
            }
            else
            {
                roofBox.center = new Vector3(0f, 2.6f, 0f);
                roofBox.size = new Vector3(4.5f, 0.35f, 6.2f);
                roofBox.isTrigger = false;
                roofBox.enabled = true;
                sb.AppendLine("WARN no Roof renderer; used fallback BoxCollider");
            }

            EnsureNamedBox(colliders, "Floor", new Vector3(0f, -0.1f, 0f), new Vector3(4.5f, 0.25f, 6.2f), sb);
            EnsureWallsMeshCollider(root.transform, colliders, "Walls", sb);

            PrefabUtility.SaveAsPrefabAsset(root, HomeRoomPrefabPath);
            sb.AppendLine("Saved " + HomeRoomPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void EnsureBallotBoxCollider(StringBuilder sb)
    {
        const string ballotPrefabPath = "Assets/Art/Interior/PollingStation/Prefabs/BallotBox.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(ballotPrefabPath);
        if (existing == null)
        {
            sb.AppendLine("WARN BallotBox prefab missing");
            return;
        }
        if (existing.GetComponentInChildren<Collider>(true) != null)
        {
            sb.AppendLine("BallotBox already has collider(s)");
            return;
        }

        // Keep current unpacked mesh prefab structure; only add a sibling Colliders/Body box.
        var root = PrefabUtility.LoadPrefabContents(ballotPrefabPath);
        try
        {
            var rend = root.GetComponentInChildren<Renderer>(true);
            Transform colliders = root.transform.Find("Colliders");
            if (colliders == null)
            {
                colliders = new GameObject("Colliders").transform;
                colliders.SetParent(root.transform, false);
            }
            Transform body = colliders.Find("Body");
            if (body == null)
            {
                body = new GameObject("Body").transform;
                body.SetParent(colliders, false);
            }
            var box = body.GetComponent<BoxCollider>();
            if (box == null)
                box = body.gameObject.AddComponent<BoxCollider>();
            if (rend != null)
            {
                Bounds b = rend.bounds;
                box.center = colliders.InverseTransformPoint(b.center);
                Vector3 size = Quaternion.Inverse(colliders.rotation) * b.size;
                box.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            }
            else
            {
                box.center = new Vector3(0f, 0.45f, 0f);
                box.size = new Vector3(0.5f, 0.9f, 0.4f);
            }
            box.isTrigger = false;
            PrefabUtility.SaveAsPrefabAsset(root, ballotPrefabPath);
            sb.AppendLine($"Added BallotBox Colliders/Body center={box.center} size={box.size}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void BuildOrUpdateHallWrapper(StringBuilder sb)
    {
        if (!AssetDatabase.IsValidFolder(HallPrefabDir))
            AssetDatabase.CreateFolder("Assets/Art/Interior/PollingStation", "Prefabs");

        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(HallFbxPath);
        if (fbx == null)
        {
            sb.AppendLine("FAIL missing " + HallFbxPath);
            return;
        }

        // Ensure mesh readable so non-convex MeshColliders cook for walls.
        var hallImporter = AssetImporter.GetAtPath(HallFbxPath) as ModelImporter;
        if (hallImporter != null && !hallImporter.isReadable)
        {
            hallImporter.isReadable = true;
            hallImporter.SaveAndReimport();
            sb.AppendLine("Set isReadable on " + HallFbxPath);
            fbx = AssetDatabase.LoadAssetAtPath<GameObject>(HallFbxPath);
        }

        // Floor/Roof boxes in FBX local space (Unity Y-up). Walls use MeshColliders so
        // door/window openings stay walkable. Scene applies Y=90 on the wrapper root.
        var boxes = new List<BoxSpec>
        {
            new BoxSpec { Name = "Floor", Center = new Vector3(0f, 0f, 0f), Size = new Vector3(24.2f, 0.35f, 12.2f) },
            new BoxSpec { Name = "Roof", Center = new Vector3(0f, 6f, 0f), Size = new Vector3(25.2f, 0.4f, 13.2f) },
        };

        GameObject temp = PrefabUtility.InstantiatePrefab(fbx) as GameObject;
        try
        {
            ApplyVisualBox(temp.transform, boxes, "Floor", "Floor", thickenY: 0.35f);
            ApplyVisualBox(temp.transform, boxes, "Roof", "Roof", thickenY: 0.4f);
        }
        finally
        {
            Object.DestroyImmediate(temp);
        }

        var root = new GameObject("SchoolSportsHall");
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        var visualInstance = PrefabUtility.InstantiatePrefab(fbx, visual.transform) as GameObject;
        if (visualInstance != null)
        {
            visualInstance.name = "SchoolSportsHall";
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.identity;
            visualInstance.transform.localScale = Vector3.one;
            foreach (var col in visualInstance.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);
        }

        var colliders = new GameObject("Colliders");
        colliders.transform.SetParent(root.transform, false);
        foreach (BoxSpec box in boxes)
        {
            var child = new GameObject(box.Name);
            child.transform.SetParent(colliders.transform, false);
            var bc = child.AddComponent<BoxCollider>();
            bc.center = box.Center;
            bc.size = box.Size;
            bc.isTrigger = false;
            sb.AppendLine($"Hall collider {box.Name} center={box.Center} size={box.Size}");
        }

        string[] wallMeshes = { "Wall.001", "Wall.002", "Wall.003", "Wall.004", "MainDoorFrame", "WindowFrame" };
        foreach (string wallName in wallMeshes)
        {
            Transform visualNode = FindChildNamed(root.transform, wallName);
            Mesh mesh = visualNode != null
                ? visualNode.GetComponent<MeshFilter>()?.sharedMesh
                : FindMeshInHierarchy(root.transform, wallName);
            var child = new GameObject(wallName);
            child.transform.SetParent(colliders.transform, false);
            if (visualNode != null)
            {
                // Mesh verts are in the MeshFilter's local space — match that pose under Colliders.
                child.transform.position = visualNode.position;
                child.transform.rotation = visualNode.rotation;
                child.transform.localScale = visualNode.lossyScale;
            }
            var mc = child.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = false;
            mc.isTrigger = false;
            sb.AppendLine(mesh != null
                ? $"Hall MeshCollider {wallName} mesh={mesh.name} pos={child.transform.localPosition}"
                : $"WARN Hall MeshCollider {wallName} mesh NULL");
        }

        // Closed main doors (visual leaves openings in Wall meshes).
        AddDoorBlockerFromVisual(root.transform, colliders.transform, "MainDoor.001", "MainDoor_L", sb);
        AddDoorBlockerFromVisual(root.transform, colliders.transform, "MainDoor.002", "MainDoor_R", sb);

        PrefabUtility.SaveAsPrefabAsset(root, HallPrefabPath);
        Object.DestroyImmediate(root);
        sb.AppendLine("Wrote " + HallPrefabPath);
        AssetDatabase.SaveAssets();
    }

    private static void ReplaceHallInScene(StringBuilder sb)
    {
        var scene = EditorSceneManager.OpenScene(PollingScenePath, OpenSceneMode.Single);
        var hallPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HallPrefabPath);
        if (hallPrefab == null)
        {
            sb.AppendLine("FAIL cannot load hall prefab");
            return;
        }

        // Capture transform + DoorInteractable wiring from existing FBX instance.
        Transform old = FindNamed("SchoolSportsHall");
        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.Euler(0f, 90f, 0f);
        Vector3 scale = Vector3.one;
        string doorPrompt = null;
        string targetScene = null;
        bool changeScene = false;

        if (old != null)
        {
            pos = old.position;
            rot = old.rotation;
            scale = old.localScale;
            var door = old.GetComponentInChildren<DoorInteractable>(true);
            if (door != null)
            {
                var so = new SerializedObject(door);
                changeScene = so.FindProperty("changeScene").boolValue;
                targetScene = so.FindProperty("targetSceneName").stringValue;
                doorPrompt = so.FindProperty("scenePromptText").stringValue;
            }
            Object.DestroyImmediate(old.gameObject);
            sb.AppendLine("Removed old SchoolSportsHall instance (FBX or prior wrapper)");
        }
        else
        {
            sb.AppendLine("WARN no existing SchoolSportsHall; placing default");
        }

        var instance = PrefabUtility.InstantiatePrefab(hallPrefab) as GameObject;
        instance.name = "SchoolSportsHall";
        instance.transform.SetPositionAndRotation(pos, rot);
        instance.transform.localScale = scale;

        // Wire DoorInteractable onto Colliders/MainDoor_L (scene transition back to Home).
        Transform doorCol = instance.transform.Find("Colliders/MainDoor_L");
        if (doorCol != null)
        {
            var door = doorCol.GetComponent<DoorInteractable>();
            if (door == null)
                door = doorCol.gameObject.AddComponent<DoorInteractable>();
            var so = new SerializedObject(door);
            so.FindProperty("changeScene").boolValue = changeScene || true;
            so.FindProperty("targetSceneName").stringValue =
                string.IsNullOrEmpty(targetScene) ? "Home" : targetScene;
            if (!string.IsNullOrEmpty(doorPrompt))
                so.FindProperty("scenePromptText").stringValue = doorPrompt;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(door);
            sb.AppendLine("Wired DoorInteractable on Colliders/MainDoor_L → " +
                          so.FindProperty("targetSceneName").stringValue);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("Saved " + PollingScenePath);
    }

    private static void VerifyHomeRays(StringBuilder sb)
    {
        EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        Physics.SyncTransforms();
        Vector3 origin = new Vector3(0f, 1f, 0f);
        // Off-center so Lamp collider does not steal the ceiling ray.
        Vector3 originOff = new Vector3(1.2f, 1f, 1.5f);
        bool up = Physics.Raycast(originOff, Vector3.up, out RaycastHit hitUp, 10f);
        bool down = Physics.Raycast(origin, Vector3.down, out RaycastHit hitDown, 10f);
        sb.AppendLine(up
            ? $"Home UP(off) hit {hitUp.collider.name} @ {hitUp.point} dist={hitUp.distance:F3}"
            : "Home UP(off) MISS (ceiling broken)");
        sb.AppendLine(down
            ? $"Home DOWN hit {hitDown.collider.name} @ {hitDown.point} dist={hitDown.distance:F3}"
            : "Home DOWN MISS (floor broken)");
        bool east = Physics.Raycast(origin, Vector3.right, out RaycastHit hitE, 10f);
        bool west = Physics.Raycast(origin, Vector3.left, out RaycastHit hitW, 10f);
        bool north = Physics.Raycast(origin, Vector3.forward, out RaycastHit hitN, 10f);
        bool south = Physics.Raycast(origin, Vector3.back, out RaycastHit hitS, 10f);
        sb.AppendLine(east ? $"Home +X hit {hitE.collider.name}" : "Home +X MISS");
        sb.AppendLine(west ? $"Home -X hit {hitW.collider.name}" : "Home -X MISS");
        sb.AppendLine(north ? $"Home +Z hit {hitN.collider.name}" : "Home +Z MISS");
        sb.AppendLine(south ? $"Home -Z hit {hitS.collider.name}" : "Home -Z MISS");
        AuditNamedFurniture(sb, new[] { "Cabinet", "Chair", "CoffeeTable", "Sofa", "Table", "TV", "Room" });
    }

    private static void VerifyPollingRays(StringBuilder sb)
    {
        EditorSceneManager.OpenScene(PollingScenePath, OpenSceneMode.Single);
        Physics.SyncTransforms();
        Transform hall = FindNamed("SchoolSportsHall");
        // Start above furniture (Passport on desks sits near y≈1) so ceiling ray is clean.
        Vector3 origin = hall != null
            ? hall.TransformPoint(new Vector3(0f, 3f, 0f))
            : new Vector3(0f, 3f, 0f);
        Vector3 floorOrigin = hall != null
            ? hall.TransformPoint(new Vector3(0f, 1f, 0f))
            : new Vector3(0f, 1f, 0f);
        bool hitUp = Physics.Raycast(origin, Vector3.up, out RaycastHit ru, 20f);
        bool hitDown = Physics.Raycast(floorOrigin, Vector3.down, out RaycastHit rd, 20f);
        sb.AppendLine(hitUp
            ? $"Polling UP hit {ru.collider.name} @ {ru.point} dist={ru.distance:F3}"
            : "Polling UP MISS (ceiling broken)");
        sb.AppendLine(hitDown
            ? $"Polling DOWN hit {rd.collider.name} @ {rd.point} dist={rd.distance:F3}"
            : "Polling DOWN MISS (floor broken)");

        if (hall != null)
        {
            // Cast in hall local ±X/±Z (accounts for Y=90 scene rotation).
            Vector3 right = hall.TransformDirection(Vector3.right);
            Vector3 forward = hall.TransformDirection(Vector3.forward);
            bool r = Physics.Raycast(floorOrigin, right, out RaycastHit hr, 20f);
            bool l = Physics.Raycast(floorOrigin, -right, out RaycastHit hl, 20f);
            bool f = Physics.Raycast(floorOrigin, forward, out RaycastHit hf, 20f);
            bool b = Physics.Raycast(floorOrigin, -forward, out RaycastHit hb, 20f);
            sb.AppendLine(r ? $"Polling +localX hit {hr.collider.name} dist={hr.distance:F2}" : "Polling +localX MISS");
            sb.AppendLine(l ? $"Polling -localX hit {hl.collider.name} dist={hl.distance:F2}" : "Polling -localX MISS");
            sb.AppendLine(f ? $"Polling +localZ hit {hf.collider.name} dist={hf.distance:F2}" : "Polling +localZ MISS");
            sb.AppendLine(b ? $"Polling -localZ hit {hb.collider.name} dist={hb.distance:F2}" : "Polling -localZ MISS");
        }
        AuditNamedFurniture(sb, new[] { "Booth", "BallotBox", "Desk", "Flagpole", "SchoolSportsHall" });
    }

    private static void AuditNamedFurniture(StringBuilder sb, string[] names)
    {
        foreach (string name in names)
        {
            Transform t = FindNamed(name);
            if (t == null)
            {
                sb.AppendLine($"AUDIT {name}: NOT IN SCENE");
                continue;
            }
            var cols = t.GetComponentsInChildren<Collider>(true);
            int enabled = 0;
            foreach (var c in cols)
            {
                if (c != null && c.enabled && !c.isTrigger)
                    enabled++;
            }
            sb.AppendLine($"AUDIT {name}: colliders={cols.Length} solidEnabled={enabled}");
        }
    }

    private static void AuditPrefab(string path, StringBuilder sb)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null)
        {
            sb.AppendLine("missing prefab " + path);
            return;
        }
        sb.AppendLine("Prefab " + path);
        foreach (var col in go.GetComponentsInChildren<Collider>(true))
        {
            string pathName = AnimationUtility.CalculateTransformPath(col.transform, go.transform);
            if (col is BoxCollider box)
                sb.AppendLine($"  {pathName}: Box enabled={box.enabled} trigger={box.isTrigger} center={box.center} size={box.size}");
            else if (col is MeshCollider mesh)
                sb.AppendLine($"  {pathName}: Mesh enabled={mesh.enabled} trigger={mesh.isTrigger} mesh={(mesh.sharedMesh ? mesh.sharedMesh.name : "NULL")}");
            else
                sb.AppendLine($"  {pathName}: {col.GetType().Name} enabled={col.enabled}");
        }
    }

    private static void AuditSceneHall(StringBuilder sb)
    {
        EditorSceneManager.OpenScene(PollingScenePath, OpenSceneMode.Single);
        Transform hall = FindNamed("SchoolSportsHall");
        if (hall == null)
        {
            sb.AppendLine("No SchoolSportsHall in scene");
            return;
        }
        string asset = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(hall.gameObject);
        sb.AppendLine("Scene hall prefab path=" + asset);
        foreach (var col in hall.GetComponentsInChildren<Collider>(true))
        {
            string pathName = AnimationUtility.CalculateTransformPath(col.transform, hall);
            if (col is BoxCollider box)
                sb.AppendLine($"  {pathName}: Box on={col.gameObject.name} center={box.center} size={box.size}");
            else if (col is MeshCollider mesh)
                sb.AppendLine($"  {pathName}: Mesh on={col.gameObject.name} mesh={(mesh.sharedMesh ? mesh.sharedMesh.name : "NULL")}");
        }

        // Detect floor-named objects without colliders.
        foreach (var t in hall.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != "Floor" && t.name != "Roof")
                continue;
            var cols = t.GetComponents<Collider>();
            sb.AppendLine($"  named {t.name}: colliderCount={cols.Length} renderer={(t.GetComponent<Renderer>() != null)}");
        }
    }

    private static void EnsureNamedBox(Transform colliders, string name, Vector3 center, Vector3 size, StringBuilder sb)
    {
        Transform t = colliders.Find(name);
        if (t == null)
        {
            t = new GameObject(name).transform;
            t.SetParent(colliders, false);
            sb.AppendLine("Created Colliders/" + name);
        }
        var box = t.GetComponent<BoxCollider>();
        if (box == null)
            box = t.gameObject.AddComponent<BoxCollider>();
        box.center = center;
        box.size = size;
        box.isTrigger = false;
        box.enabled = true;
    }

    private static void EnsureWallsMeshCollider(Transform root, Transform colliders, string meshChildName, StringBuilder sb)
    {
        Transform walls = colliders.Find("Walls");
        if (walls == null)
        {
            walls = new GameObject("Walls").transform;
            walls.SetParent(colliders, false);
        }
        Mesh mesh = FindMeshInHierarchy(root, meshChildName);
        var mc = walls.GetComponent<MeshCollider>();
        if (mc == null)
            mc = walls.gameObject.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.convex = false;
        mc.isTrigger = false;
        mc.enabled = true;
        sb.AppendLine(mesh != null
            ? "Walls MeshCollider mesh=" + mesh.name
            : "WARN Walls MeshCollider mesh NULL");

        // Ensure FBX Walls mesh is readable for cooking.
        string fbxPath = AssetDatabase.GetAssetPath(mesh);
        if (!string.IsNullOrEmpty(fbxPath) && fbxPath.EndsWith(".fbx"))
        {
            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer != null && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                sb.AppendLine("Set isReadable on " + fbxPath);
            }
        }
    }

    private static void ApplyVisualBox(Transform fbxRoot, List<BoxSpec> boxes, string boxName, string meshName, float thickenY)
    {
        Bounds? b = FindRendererBounds(fbxRoot, meshName);
        if (!b.HasValue)
            return;
        for (int i = 0; i < boxes.Count; i++)
        {
            if (boxes[i].Name != boxName)
                continue;
            Vector3 size = b.Value.size;
            size.y = Mathf.Max(size.y, thickenY);
            boxes[i] = new BoxSpec
            {
                Name = boxName,
                Center = b.Value.center,
                Size = size
            };
            return;
        }
    }

    private static void AddDoorBlockerFromVisual(
        Transform root,
        Transform colliders,
        string visualName,
        string colliderName,
        StringBuilder sb)
    {
        Bounds? b = FindRendererBounds(root, visualName);
        var child = new GameObject(colliderName);
        child.transform.SetParent(colliders, false);
        var bc = child.AddComponent<BoxCollider>();
        if (b.HasValue)
        {
            Vector3 localCenter = colliders.InverseTransformPoint(b.Value.center);
            Vector3 localSize = Quaternion.Inverse(colliders.rotation) * b.Value.size;
            localSize = new Vector3(
                Mathf.Max(0.08f, Mathf.Abs(localSize.x)),
                Mathf.Max(0.5f, Mathf.Abs(localSize.y)),
                Mathf.Max(0.08f, Mathf.Abs(localSize.z)));
            bc.center = localCenter;
            bc.size = localSize;
            sb.AppendLine($"Door blocker {colliderName} from {visualName} center={localCenter} size={localSize}");
        }
        else
        {
            sb.AppendLine("WARN no visual for door blocker " + visualName);
            Object.DestroyImmediate(child);
        }
    }

    private static Bounds? FindRendererBounds(Transform root, string objectName)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null && r.gameObject.name == objectName)
                return r.bounds;
        }
        return null;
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

    private static Transform FindChildNamed(Transform root, string childName)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t != null && t.name == childName)
                return t;
        }
        return null;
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
}
