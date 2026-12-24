using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Assets/Scenes/Tests/InteractionRaycastTest.unity: Player prefab plus interactive
/// objects for interaction raycast QA — one sofa, one chair, a lying and a standing
/// passport, and a lying and a standing ballot.
/// Menu: Voting Sim / Build Interaction Raycast Test Scene
/// </summary>
public static class InteractionRaycastTestSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/Tests/InteractionRaycastTest.unity";

    private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
    private const string EventSystemPrefabPath = "Assets/Prefabs/EventSystem.prefab";
    private const string SofaPrefabPath = "Assets/Art/Interior/Home/Prefabs/Sofa.prefab";
    private const string OfficeChairPrefabPath = "Assets/Art/Interior/PollingStation/Prefabs/OfficeChair.prefab";
    private const string PassportPrefabPath = "Assets/Art/Shared/Prefabs/Passport.prefab";
    private const string BallotPrefabPath = "Assets/Prefabs/Ballot.prefab";

    private const float LeftX = -2.5f;
    private const float RightX = 2.5f;
    private const float FurnitureRowZ = 4f;
    private const float PassportRowZ = 8f;
    private const float BallotRowZ = 12f;
    private const float PedestalHeight = 0.75f;
    private const float PlayerStartZ = -1.5f;

    // Matches the sittable "OfficeChair (2)" instance inside DeskAndChairs.prefab.
    private static readonly Vector3 ChairBaseEuler = new Vector3(270f, 90f, 0f);
    private const float ChairScale = 1.95f;
    private static readonly Vector3 ChairSitAnchorLocalPosition = new Vector3(0.01f, -0.09f, 0.14f);
    private static readonly Vector3 ChairSitAnchorLocalEuler = new Vector3(31f, 90f, 90f);

    // Prefab items lie flat in their XZ plane (thickness along Y).
    // Rotating -90 degrees around X stands them upright.
    private static readonly Quaternion LyingRotation = Quaternion.Euler(0f, 0f, 0f);
    private static readonly Quaternion StandingRotation = Quaternion.Euler(-90f, 0f, 0f);

    [MenuItem("Voting Sim/Build Interaction Raycast Test Scene")]
    public static void BuildMenu()
    {
        Debug.Log(Build());
    }

    public static string Build()
    {
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        GameObject eventSystemPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(EventSystemPrefabPath);
        GameObject sofaPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SofaPrefabPath);
        GameObject chairPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OfficeChairPrefabPath);
        GameObject passportPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PassportPrefabPath);
        GameObject ballotPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BallotPrefabPath);

        if (playerPrefab == null) return "FAIL missing " + PlayerPrefabPath;
        if (eventSystemPrefab == null) return "FAIL missing " + EventSystemPrefabPath;
        if (sofaPrefab == null) return "FAIL missing " + SofaPrefabPath;
        if (chairPrefab == null) return "FAIL missing " + OfficeChairPrefabPath;
        if (passportPrefab == null) return "FAIL missing " + PassportPrefabPath;
        if (ballotPrefab == null) return "FAIL missing " + BallotPrefabPath;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        SetupLighting();

        // The Player prefab carries its own Main Camera + AudioListener.
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "Main Camera")
                Object.DestroyImmediate(root);
        }

        CreateFloor();

        GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
        player.name = "Player";
        player.transform.SetPositionAndRotation(
            new Vector3(0f, 0f, PlayerStartZ),
            Quaternion.identity);

        GameObject eventSystem = (GameObject)PrefabUtility.InstantiatePrefab(eventSystemPrefab);
        eventSystem.name = "EventSystem";

        GameObject interactablesRoot = new GameObject("Interactables");
        GameObject sofaGroup = CreateGroup(interactablesRoot.transform, "Sofa");
        GameObject chairGroup = CreateGroup(interactablesRoot.transform, "Chair");
        GameObject passportGroup = CreateGroup(interactablesRoot.transform, "Passport");
        GameObject ballotGroup = CreateGroup(interactablesRoot.transform, "Ballot");

        string result = "OK " + ScenePath;

        PlaceSofa(sofaPrefab, sofaGroup.transform, SofaRowX, FurnitureRowZ);
        result += "\nSofa: 1";

        PlaceChair(chairPrefab, chairGroup.transform, ChairRowX, FurnitureRowZ);
        result += "\nChair: 1";

        result += PlaceTwoStateItems(
            passportPrefab, passportGroup.transform, "Passport", PassportRowZ, 0.9f, false);
        result += PlaceTwoStateItems(
            ballotPrefab, ballotGroup.transform, "Ballot", BallotRowZ, 1.5f, true);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return result;
    }

    private const float SofaRowX = -2.5f;
    private const float ChairRowX = 2.5f;

    private static GameObject CreateGroup(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void SetupLighting()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.70f, 0.72f, 0.76f);
        Light[] lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i].type != LightType.Directional)
                continue;
            lights[i].intensity = 1.6f;
            lights[i].shadows = LightShadows.Soft;
            lights[i].transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }
    }

    private static void CreateFloor()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.position = Vector3.zero;
        floor.transform.localScale = new Vector3(6f, 1f, 6f);
        ApplyColor(floor, "FloorGrey", new Color(0.62f, 0.64f, 0.66f));
    }

    private static void ApplyColor(GameObject go, string name, Color color)
    {
        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer == null)
            return;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            return;

        var mat = new Material(shader);
        mat.name = name;
        mat.color = color;
        renderer.sharedMaterial = mat;
    }

    private static void PlaceSofa(GameObject prefab, Transform parent, float x, float rowZ)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "Sofa";
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = new Vector3(x, 0f, rowZ);
        instance.transform.localRotation = Quaternion.identity;
        CenterAndSnapToFloor(instance.transform, x, rowZ);
    }

    private static void PlaceChair(GameObject prefab, Transform parent, float x, float rowZ)
    {
        GameObject chair = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        chair.name = "Chair";
        chair.transform.SetParent(parent, false);
        chair.transform.localScale = new Vector3(ChairScale, ChairScale, ChairScale);
        chair.transform.localRotation = Quaternion.Euler(ChairBaseEuler);
        chair.transform.localPosition = new Vector3(x, 0f, rowZ);
        PrefabUtility.RecordPrefabInstancePropertyModifications(chair.transform);

        var anchorGo = new GameObject("SitAnchor");
        anchorGo.transform.SetParent(chair.transform, false);
        anchorGo.transform.localPosition = ChairSitAnchorLocalPosition;
        anchorGo.transform.localRotation = Quaternion.Euler(ChairSitAnchorLocalEuler);

        SitInteractable sit = chair.AddComponent<SitInteractable>();
        var so = new SerializedObject(sit);
        so.FindProperty("sitPromptText").stringValue = "[E] Сесть";
        so.FindProperty("occupiedPromptText").stringValue = "";
        so.FindProperty("sitAnchor").objectReferenceValue = anchorGo.transform;
        so.FindProperty("standLocalOffset").vector3Value = new Vector3(0f, 0f, -0.55f);
        so.FindProperty("seatedCameraLocalY").floatValue = 0.98f;
        so.FindProperty("bakedSitPose").enumValueIndex = (int)BakedSitPoseId.OfficeChair;
        so.FindProperty("enableSofaTvZoom").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.RecordPrefabInstancePropertyModifications(sit);

        CenterAndSnapToFloor(chair.transform, x, rowZ);
    }

    private static string PlaceTwoStateItems(
        GameObject prefab,
        Transform parent,
        string label,
        float rowZ,
        float pedestalSize,
        bool useDarkPedestal)
    {
        CreateItemOnPedestal(prefab, parent, label + "_Lying", LeftX, rowZ, pedestalSize, useDarkPedestal, LyingRotation, false);
        CreateItemOnPedestal(prefab, parent, label + "_Standing", RightX, rowZ, pedestalSize, useDarkPedestal, StandingRotation, true);
        return "\n" + label + ": lying + standing";
    }

    private static void CreateItemOnPedestal(
        GameObject prefab,
        Transform parent,
        string instanceName,
        float x,
        float rowZ,
        float pedestalSize,
        bool useDarkPedestal,
        Quaternion rotation,
        bool freezeInPlace)
    {
        GameObject pedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pedestal.name = "Pedestal_" + instanceName;
        pedestal.transform.SetParent(parent, false);
        pedestal.transform.localScale = new Vector3(pedestalSize, PedestalHeight, pedestalSize);
        pedestal.transform.localPosition = new Vector3(x, PedestalHeight * 0.5f, rowZ);
        ApplyColor(
            pedestal,
            useDarkPedestal ? "PedestalDark" : "PedestalLight",
            useDarkPedestal ? new Color(0.22f, 0.24f, 0.27f) : new Color(0.78f, 0.80f, 0.82f));

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = instanceName;
        instance.transform.SetParent(parent, false);
        instance.transform.localRotation = rotation;
        instance.transform.localPosition = new Vector3(x, PedestalHeight + 0.1f, rowZ);
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);

        CenterAndSnapToTop(instance.transform, x, rowZ, PedestalHeight);

        if (freezeInPlace)
        {
            Rigidbody rb = instance.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(rb);
            }
        }
    }

    private static void CenterAndSnapToFloor(Transform target, float centerX, float centerZ)
    {
        Bounds bounds;
        if (!TryGetColliderBounds(target.gameObject, out bounds))
            return;

        Vector3 position = target.localPosition;
        position.x += centerX - bounds.center.x;
        position.z += centerZ - bounds.center.z;
        position.y += -bounds.min.y;
        target.localPosition = position;
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
    }

    private static void CenterAndSnapToTop(Transform target, float centerX, float centerZ, float topY)
    {
        Bounds bounds;
        if (!TryGetColliderBounds(target.gameObject, out bounds))
            return;

        Vector3 position = target.localPosition;
        position.x += centerX - bounds.center.x;
        position.z += centerZ - bounds.center.z;
        position.y += topY + 0.002f - bounds.min.y;
        target.localPosition = position;
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
    }

    private static bool TryGetColliderBounds(GameObject root, out Bounds bounds)
    {
        // Collider.bounds is stale in Edit Mode right after a transform change until physics syncs.
        Physics.SyncTransforms();

        bounds = new Bounds();
        bool hasBounds = false;
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled)
                continue;

            if (!hasBounds)
            {
                bounds = col.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(col.bounds);
            }
        }

        return hasBounds;
    }
}
