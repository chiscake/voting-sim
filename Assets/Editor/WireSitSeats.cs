using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Wires SitInteractable on Home Sofa (with sofa→TV zoom) and on the single
/// right-side OfficeChair of each DeskAndChairs prefab (OfficeChair (2)).
/// Batch: -executeMethod WireSitSeats.Wire
/// </summary>
public static class WireSitSeats
{
    private const string SofaPrefabPath = "Assets/Art/Interior/Home/Prefabs/Sofa.prefab";
    private const string DeskPrefabPath = "Assets/Art/Interior/PollingStation/Prefabs/DeskAndChairs.prefab";
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string RightChairName = "OfficeChair (2)";

    [MenuItem("Voting Sim/Wire Sit Seats")]
    public static void WireMenu()
    {
        string result = Wire();
        Debug.Log(result);
        EditorUtility.DisplayDialog("Wire Sit Seats", result, "OK");
    }

    public static string Wire()
    {
        var sb = new StringBuilder();
        AssetDatabase.Refresh();

        sb.AppendLine(WireSofaPrefab());
        sb.AppendLine(WireDeskAndChairsPrefab());
        sb.AppendLine(RefreshHomeSofaTvTargets());
        // PollingStation instances inherit SitInteractable from DeskAndChairs.prefab —
        // do not open/save that scene here (avoids stripping unrelated added colliders).

        AssetDatabase.SaveAssets();
        sb.AppendLine("OK WireSitSeats done");
        return sb.ToString();
    }

    private static string WireSofaPrefab()
    {
        var sb = new StringBuilder();
        GameObject root = PrefabUtility.LoadPrefabContents(SofaPrefabPath);
        try
        {
            var sit = root.GetComponent<SitInteractable>();
            if (sit == null)
                sit = root.AddComponent<SitInteractable>();

            Transform anchor = root.transform.Find("SitAnchor");
            if (anchor == null)
            {
                var go = new GameObject("SitAnchor");
                anchor = go.transform;
                anchor.SetParent(root.transform, false);
            }

            PlaceSofaSitAnchor(root.transform, anchor);

            var so = new SerializedObject(sit);
            so.FindProperty("sitAnchor").objectReferenceValue = anchor;
            so.FindProperty("enableSofaTvZoom").boolValue = true;
            so.FindProperty("seatedCameraLocalY").floatValue = 1.34f;
            // SitAnchor faces +X (toward TV); stand in front of the sofa (+Z local = forward).
            so.FindProperty("standLocalOffset").vector3Value = new Vector3(0f, 0f, 0.85f);
            so.FindProperty("sitPromptText").stringValue = "[E] Сесть на диван";
            so.FindProperty("bakedSitPose").enumValueIndex = (int)BakedSitPoseId.Sofa;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, SofaPrefabPath);
            sb.AppendLine("Sofa.prefab: SitInteractable + SitAnchor + TV zoom");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        return sb.ToString();
    }

    private static void PlaceSofaSitAnchor(Transform sofaRoot, Transform anchor)
    {
        // Home Sofa FBX is authored in room space (mesh ≈ x=-1.13). Prefer mesh bounds;
        // fall back to known cushion pose if importers have not populated renderers yet.
        Bounds bounds = ComputeMeshBounds(sofaRoot);
        Vector3 seat;
        if (bounds.size.sqrMagnitude > 0.01f)
        {
            seat = bounds.center;
            seat.y = bounds.min.y + Mathf.Clamp(bounds.size.y * 0.42f, 0.32f, 0.48f);
            // Sit slightly forward of the backrest (toward room / +X).
            seat.x = Mathf.Lerp(bounds.min.x, bounds.max.x, 0.62f);
        }
        else
        {
            seat = sofaRoot.TransformPoint(new Vector3(-1.05f, 0.38f, 0f));
        }

        // Fallback eye line before the baked pose raises the camera to the head.
        const float cameraLocalY = 1.34f;
        const float seatedEyeAboveSeat = 0.84f;
        Vector3 playerPos = seat;
        playerPos.y = seat.y + seatedEyeAboveSeat - cameraLocalY;

        // Face the TV (+X in Home room space).
        Vector3 face = sofaRoot.TransformDirection(Vector3.right);
        face = Vector3.ProjectOnPlane(face, Vector3.up).normalized;
        if (face.sqrMagnitude < 0.01f)
            face = Vector3.right;

        // World-pose then reparent so local values stay correct under identity sofa root.
        anchor.SetParent(null, true);
        anchor.position = playerPos;
        anchor.rotation = Quaternion.LookRotation(face, Vector3.up);
        anchor.SetParent(sofaRoot, true);
    }

    private static string WireDeskAndChairsPrefab()
    {
        var sb = new StringBuilder();
        GameObject root = PrefabUtility.LoadPrefabContents(DeskPrefabPath);
        try
        {
            Transform rightChair = FindChildRecursive(root.transform, RightChairName);
            if (rightChair == null)
            {
                sb.AppendLine("FAIL: " + RightChairName + " not found under DeskAndChairs");
                return sb.ToString();
            }

            // SitInteractable on the OfficeChair instance root so child BoxColliders resolve via parent.
            var sit = rightChair.GetComponent<SitInteractable>();
            if (sit == null)
                sit = rightChair.gameObject.AddComponent<SitInteractable>();

            Transform anchor = rightChair.Find("SitAnchor");
            if (anchor == null)
            {
                var go = new GameObject("SitAnchor");
                anchor = go.transform;
                anchor.SetParent(rightChair, false);
            }

            PlaceChairSitAnchor(rightChair, anchor);

            var so = new SerializedObject(sit);
            so.FindProperty("sitAnchor").objectReferenceValue = anchor;
            so.FindProperty("enableSofaTvZoom").boolValue = false;
            // Lower than sofa — desk eye line felt too tall at 1.18.
            so.FindProperty("seatedCameraLocalY").floatValue = 0.98f;
            // SitAnchor forward faces the desk; stand back into the aisle (-Z local).
            so.FindProperty("standLocalOffset").vector3Value = new Vector3(0f, 0f, -0.55f);
            so.FindProperty("sitPromptText").stringValue = "[E] Сесть";
            so.FindProperty("bakedSitPose").enumValueIndex = (int)BakedSitPoseId.OfficeChair;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Ensure left-side chairs are NOT sittable.
            DisableSitOnNamed(root.transform, "OfficeChair", sb);
            DisableSitOnNamed(root.transform, "OfficeChair (1)", sb);

            PrefabUtility.SaveAsPrefabAsset(root, DeskPrefabPath);
            sb.AppendLine("DeskAndChairs.prefab: SitInteractable on " + RightChairName + " only");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        return sb.ToString();
    }

    private static void DisableSitOnNamed(Transform root, string name, StringBuilder sb)
    {
        Transform t = FindChildRecursive(root, name);
        if (t == null)
            return;
        var sit = t.GetComponent<SitInteractable>();
        if (sit != null)
        {
            Object.DestroyImmediate(sit);
            sb.AppendLine("Removed SitInteractable from " + name);
        }
    }

    private static void PlaceChairSitAnchor(Transform chair, Transform anchor)
    {
        // Face the Desk sibling — do NOT use -chair.up. OfficeChair (2) has an extra +90° Y,
        // so -up points sideways and parked the player behind the backrest.
        Vector3 face = ResolveChairFaceTowardDesk(chair);
        // Player right while seated facing the desk.
        Vector3 right = Vector3.Cross(Vector3.up, face);
        if (right.sqrMagnitude < 0.01f)
            right = Vector3.right;
        else
            right.Normalize();

        // Prefer the fabric/seat mesh over metal base (base AABB pulls the combined center).
        Bounds bounds = ComputeNamedMeshBounds(chair, "Fabric_plastic_part");
        if (bounds.size.sqrMagnitude < 0.01f)
            bounds = ComputeMeshBounds(chair);

        Vector3 seat;
        if (bounds.size.sqrMagnitude > 0.01f)
        {
            float cushionY = bounds.min.y + Mathf.Clamp(bounds.size.y * 0.28f, 0.32f, 0.48f);
            // Onto the cushion (away from backrest) and left of the AABB center — QA shows
            // fabric+backrest AABB / visual still parks the FPS body right of the pad.
            const float forwardOntoCushion = 0.1f;
            const float leftOfCenter = 0.14f;
            seat = bounds.center + face * forwardOntoCushion - right * leftOfCenter;
            seat.y = cushionY;
        }
        else
        {
            seat = chair.position + Vector3.up * 0.42f + face * 0.18f - right * 0.14f;
        }

        // Match SitInteractable.seatedCameraLocalY for chairs (lower than sofa).
        const float cameraLocalY = 0.98f;
        const float seatedEyeAboveSeat = 0.55f;
        Vector3 playerPos = seat;
        playerPos.y = seat.y + seatedEyeAboveSeat - cameraLocalY;

        Transform parent = chair;
        anchor.SetParent(null, true);
        anchor.position = playerPos;
        anchor.rotation = Quaternion.LookRotation(face, Vector3.up);
        anchor.SetParent(parent, true);
    }

    private static Vector3 ResolveChairFaceTowardDesk(Transform chair)
    {
        Transform desk = null;
        if (chair.parent != null)
        {
            desk = chair.parent.Find("Desk");
            if (desk == null)
            {
                for (int i = 0; i < chair.parent.childCount; i++)
                {
                    Transform c = chair.parent.GetChild(i);
                    if (c.name == "Desk" || c.name.StartsWith("Desk"))
                    {
                        desk = c;
                        break;
                    }
                }
            }
        }

        if (desk != null)
        {
            Vector3 toDesk = Vector3.ProjectOnPlane(desk.position - chair.position, Vector3.up);
            if (toDesk.sqrMagnitude > 0.01f)
                return toDesk.normalized;
        }

        // Fallbacks for odd layouts.
        Vector3 face = Vector3.ProjectOnPlane(-chair.up, Vector3.up);
        if (face.sqrMagnitude < 0.01f)
            face = Vector3.ProjectOnPlane(chair.forward, Vector3.up);
        if (face.sqrMagnitude < 0.01f)
            face = Vector3.forward;
        return face.normalized;
    }

    private static string RefreshHomeSofaTvTargets()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
            return "FAIL open Home";

        TvScreenPresenter tv = Object.FindAnyObjectByType<TvScreenPresenter>();
        Transform tvRoot = tv != null ? tv.transform : GameObject.Find("TV")?.transform;

        SitInteractable[] seats = Object.FindObjectsByType<SitInteractable>(FindObjectsInactive.Include);
        int wired = 0;
        foreach (var seat in seats)
        {
            if (!seat.EnableSofaTvZoom && seat.gameObject.name != "Sofa")
                continue;

            var so = new SerializedObject(seat);
            // Prefab may already have enableSofaTvZoom; ensure TV ref on scene instances.
            if (so.FindProperty("enableSofaTvZoom").boolValue || seat.gameObject.name == "Sofa")
            {
                so.FindProperty("enableSofaTvZoom").boolValue = true;
                so.FindProperty("tvTarget").objectReferenceValue = tvRoot;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(seat);
                wired++;
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        sb.AppendLine("Home.unity: TV targets on " + wired + " sofa seat(s); tv=" +
                      (tvRoot != null ? tvRoot.name : "null"));
        return sb.ToString();
    }

    private static Bounds ComputeMeshBounds(Transform root)
    {
        Bounds b = new Bounds();
        bool has = false;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null)
                continue;
            Bounds wb = TransformBounds(mf.transform, mf.sharedMesh.bounds);
            if (!has)
            {
                b = wb;
                has = true;
            }
            else
            {
                b.Encapsulate(wb);
            }
        }

        return has ? b : new Bounds(root.position, Vector3.zero);
    }

    private static Bounds ComputeNamedMeshBounds(Transform root, string meshObjectName)
    {
        Bounds b = new Bounds();
        bool has = false;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf == null || mf.sharedMesh == null)
                continue;
            if (mf.gameObject.name != meshObjectName && !mf.gameObject.name.StartsWith(meshObjectName))
                continue;
            Bounds wb = TransformBounds(mf.transform, mf.sharedMesh.bounds);
            if (!has)
            {
                b = wb;
                has = true;
            }
            else
            {
                b.Encapsulate(wb);
            }
        }

        return has ? b : new Bounds(root.position, Vector3.zero);
    }

    private static Bounds TransformBounds(Transform t, Bounds local)
    {
        Vector3 c = local.center;
        Vector3 e = local.extents;
        Bounds world = new Bounds(t.TransformPoint(c), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = c + new Vector3(
                (i & 1) == 0 ? -e.x : e.x,
                (i & 2) == 0 ? -e.y : e.y,
                (i & 4) == 0 ? -e.z : e.z);
            world.Encapsulate(t.TransformPoint(corner));
        }

        return world;
    }

    private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    private static Transform FindChildRecursive(Transform root, string name)
    {
        if (root.name == name)
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildRecursive(root.GetChild(i), name);
            if (found != null)
                return found;
        }

        return null;
    }
}
