using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Hierarchy / GameObject menu commands that create auto-fitted colliders for selected
/// render meshes inside the sibling "Colliders" container of a Visual + Colliders prefab wrapper.
/// Colliders stay off FBX child nodes, so they survive FBX reimport and are still fitted
/// automatically from the source mesh bounds / mesh.
/// </summary>
public static class ColliderFromVisualMenu
{
    private const string BoxMenuPath = "GameObject/Voting Sim/Create BoxCollider in Colliders";
    private const string MeshMenuPath = "GameObject/Voting Sim/Create MeshCollider in Colliders";
    private const string VisualName = "Visual";
    private const string CollidersName = "Colliders";
    private const float MinScale = 1e-6f;

    // A MenuCommand item is invoked once per selected object; run the batch only once.
    private static int lastBoxBatchFrame = -1;
    private static int lastMeshBatchFrame = -1;

    [MenuItem(BoxMenuPath, false, 10)]
    private static void CreateBoxColliderMenu(MenuCommand command)
    {
        if (!BeginBatch(command, ref lastBoxBatchFrame))
            return;
        CreateForSelection(false);
    }

    [MenuItem(BoxMenuPath, true)]
    private static bool ValidateCreateBoxColliderMenu()
    {
        return HasEligibleSelection();
    }

    [MenuItem(MeshMenuPath, false, 11)]
    private static void CreateMeshColliderMenu(MenuCommand command)
    {
        if (!BeginBatch(command, ref lastMeshBatchFrame))
            return;
        CreateForSelection(true);
    }

    [MenuItem(MeshMenuPath, true)]
    private static bool ValidateCreateMeshColliderMenu()
    {
        return HasEligibleSelection();
    }

    private static bool BeginBatch(MenuCommand command, ref int lastBatchFrame)
    {
        if (lastBatchFrame == Time.frameCount)
            return false;

        lastBatchFrame = Time.frameCount;

        // Only the invocation for the active object (or a single-object call) runs the batch.
        GameObject context = command != null ? command.context as GameObject : null;
        if (context != null && Selection.gameObjects.Length > 1 && context != Selection.activeGameObject)
        {
            lastBatchFrame = -1;
            return false;
        }

        return true;
    }

    private static bool IsEligible(GameObject go)
    {
        if (go == null || EditorUtility.IsPersistent(go) || !go.scene.IsValid())
            return false;

        MeshFilter filter = go.GetComponent<MeshFilter>();
        return filter != null && filter.sharedMesh != null;
    }

    private static bool HasEligibleSelection()
    {
        foreach (GameObject go in Selection.gameObjects)
        {
            if (IsEligible(go))
                return true;
        }

        return false;
    }

    private static void CreateForSelection(bool useMeshCollider)
    {
        var created = new List<Object>();
        var seen = new HashSet<GameObject>();
        string undoName = useMeshCollider ? "Create MeshCollider in Colliders" : "Create BoxCollider in Colliders";
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(undoName);

        foreach (GameObject visual in Selection.gameObjects)
        {
            if (!IsEligible(visual) || !seen.Add(visual))
                continue;

            GameObject colliderObject = CreateColliderForVisual(visual, useMeshCollider);
            if (colliderObject != null)
                created.Add(colliderObject);
        }

        Undo.CollapseUndoOperations(group);

        if (created.Count > 0)
            Selection.objects = created.ToArray();
    }

    /// <summary>
    /// Creates (or updates) a collider object named after <paramref name="visual"/> inside the
    /// sibling "Colliders" container, fitted to the visual's mesh. Returns the collider object,
    /// or null if <paramref name="visual"/> has no MeshFilter with a mesh.
    /// </summary>
    public static GameObject CreateColliderForVisual(GameObject visual, bool useMeshCollider)
    {
        if (visual == null)
            return null;

        MeshFilter filter = visual.GetComponent<MeshFilter>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null)
        {
            Debug.LogWarning($"[ColliderFromVisualMenu] '{visual.name}' has no MeshFilter with a mesh; skipped.", visual);
            return null;
        }

        string undoName = useMeshCollider ? "Create MeshCollider in Colliders" : "Create BoxCollider in Colliders";
        Transform collidersParent = FindOrCreateCollidersContainer(visual.transform, undoName);
        Transform colliderTf = FindDirectChild(collidersParent, visual.name);

        if (colliderTf == null)
        {
            var go = new GameObject(visual.name);
            Undo.RegisterCreatedObjectUndo(go, undoName);
            Undo.SetTransformParent(go.transform, collidersParent, undoName);
            go.layer = visual.layer;
            colliderTf = go.transform;
        }

        Undo.RecordObject(colliderTf, undoName);
        MatchWorldPose(colliderTf, visual.transform, collidersParent);

        GameObject colliderObject = colliderTf.gameObject;
        if (useMeshCollider)
        {
            RemoveComponent<BoxCollider>(colliderObject);
            MeshCollider meshCollider = GetOrAddComponent<MeshCollider>(colliderObject);
            Undo.RecordObject(meshCollider, undoName);
            meshCollider.sharedMesh = mesh;
            meshCollider.convex = false;
            meshCollider.isTrigger = false;
            EditorUtility.SetDirty(meshCollider);
        }
        else
        {
            RemoveComponent<MeshCollider>(colliderObject);
            BoxCollider box = GetOrAddComponent<BoxCollider>(colliderObject);
            Undo.RecordObject(box, undoName);
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size;
            box.isTrigger = false;
            EditorUtility.SetDirty(box);
        }

        EditorUtility.SetDirty(colliderObject);
        MarkDirty(colliderObject);
        return colliderObject;
    }

    private static Transform FindOrCreateCollidersContainer(Transform visual, string undoName)
    {
        Transform visualRoot = null;
        for (Transform t = visual; t != null; t = t.parent)
        {
            if (string.Equals(t.name, VisualName, System.StringComparison.OrdinalIgnoreCase))
            {
                visualRoot = t;
                break;
            }
        }

        Transform wrapper;
        if (visualRoot != null && visualRoot.parent != null)
        {
            wrapper = visualRoot.parent;
        }
        else if (visualRoot != null)
        {
            // "Visual" is itself the root: keep Colliders under it.
            wrapper = visualRoot;
        }
        else
        {
            Transform root = visual.root;
            wrapper = root == visual ? (visual.parent != null ? visual.parent : visual) : root;
        }

        Transform colliders = FindDirectChild(wrapper, CollidersName);
        if (colliders != null)
            return colliders;

        var go = new GameObject(CollidersName);
        Undo.RegisterCreatedObjectUndo(go, undoName);
        Undo.SetTransformParent(go.transform, wrapper, undoName);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    private static Transform FindDirectChild(Transform parent, string name)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == name)
                return child;
        }

        return null;
    }

    private static void MatchWorldPose(Transform colliderTf, Transform visual, Transform collidersParent)
    {
        colliderTf.SetPositionAndRotation(visual.position, visual.rotation);

        Vector3 target = visual.lossyScale;
        Vector3 parentScale = collidersParent.lossyScale;
        colliderTf.localScale = new Vector3(
            SafeDivide(target.x, parentScale.x),
            SafeDivide(target.y, parentScale.y),
            SafeDivide(target.z, parentScale.z));
    }

    private static float SafeDivide(float value, float divisor)
    {
        return Mathf.Abs(divisor) < MinScale ? value : value / divisor;
    }

    private static T GetOrAddComponent<T>(GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        return component != null ? component : Undo.AddComponent<T>(go);
    }

    private static void RemoveComponent<T>(GameObject go) where T : Component
    {
        foreach (T component in go.GetComponents<T>())
            Undo.DestroyObjectImmediate(component);
    }

    private static void MarkDirty(GameObject go)
    {
        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null && stage.scene == go.scene)
        {
            EditorSceneManager.MarkSceneDirty(stage.scene);
            return;
        }

        if (go.scene.IsValid() && !EditorSceneManager.IsPreviewScene(go.scene))
            EditorSceneManager.MarkSceneDirty(go.scene);
    }
}
