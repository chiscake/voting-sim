using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Assets/Scenes/PoseTest.unity: sofa, desk, and chair sit setups
/// driven by <see cref="CharacterPose"/>.
/// Menu: Voting Sim → Build Pose Test Scene
/// Batch: -executeMethod PoseTestSceneBuilder.BuildAndCapture
/// </summary>
public static class PoseTestSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/PoseTest.unity";
    private const string UalPath = "Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx";
    private const string SitControllerPath = "Assets/Art/Quaternius/Characters/Prefabs/CharacterSit.controller";

    private const string MaleCasual = "Assets/Prefabs/Characters/PlayerVariant_M_Casual_01.prefab";
    private const string FemaleCasual = "Assets/Prefabs/Characters/PlayerVariant_F_Casual_01.prefab";
    private const string MaleSemi = "Assets/Prefabs/Characters/PlayerVariant_M_SemiFormal_01.prefab";
    private const string FemaleSemi = "Assets/Prefabs/Characters/PlayerVariant_F_SemiFormal_01.prefab";

    private const string SofaPrefab = "Assets/Art/Interior/Home/Prefabs/Sofa.prefab";
    private const string OfficeChairPrefab = "Assets/Art/Interior/PollingStation/Prefabs/OfficeChair.prefab";
    private const string DeskGroupPrefab = "Assets/Art/Interior/PollingStation/Prefabs/DeskAndChairs.prefab";

    public static string MediaDir = "/cursor/stores/self/media/poses";
    public static string OutputDir = "/opt/cursor/artifacts/poses";

    public static void ResolveCaptureDirs()
    {
        MediaDir = EnsureCaptureDir(MediaDir, Path.Combine("PoseCaptures", "media"));
        OutputDir = EnsureCaptureDir(OutputDir, "PoseCaptures");
    }

    private static string EnsureCaptureDir(string preferred, string fallbackRelative)
    {
        try
        {
            Directory.CreateDirectory(preferred);
            return preferred;
        }
        catch (System.Exception)
        {
            string fallback = Path.GetFullPath(Path.Combine(Application.dataPath, "..", fallbackRelative));
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    [MenuItem("Voting Sim/Build Pose Test Scene")]
    public static void BuildMenu()
    {
        Debug.Log(Build());
    }

    public static void BuildAndCapture()
    {
        string build = Build();
        string capture = PoseTestCapture.CaptureAll();
        Debug.Log(build + "\n" + capture);
        if (build.StartsWith("FAIL") || capture.StartsWith("FAIL"))
            EditorApplication.Exit(1);
    }

    public static string Build()
    {
        if (!File.Exists(MaleSemi) || !File.Exists(FemaleSemi))
            return "FAIL semi-business models missing";

        FemaleHumanoidMapFix.FixAll();
        ConfigureUalImport();
        AnimationClip sitClip = FindSitClip();
        if (sitClip == null)
            return "FAIL Sitting_Idle_Loop clip missing on " + UalPath;

        RuntimeAnimatorController sitController = EnsureSitController(sitClip);
        if (sitController == null)
            return "FAIL could not create sit controller";

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        SetupLighting();
        CreateFloor();

        GameObject sofaRoot = new GameObject("SofaSetup");
        PlaceSofaPair(sofaRoot.transform, sitController);

        GameObject deskRoot = new GameObject("DeskSetup");
        string deskResult = PlaceDeskPair(deskRoot.transform, sitController);
        if (deskResult != null)
            return deskResult;

        GameObject chairRoot = new GameObject("ChairSetup");
        PlaceChairPair(chairRoot.transform, sitController);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        return "OK " + ScenePath;
    }

    private static void ConfigureUalImport()
    {
        var importer = AssetImporter.GetAtPath(UalPath) as ModelImporter;
        if (importer == null)
            return;

        bool dirty = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            dirty = true;
        }

        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            dirty = true;
        }

        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        if (clips != null && clips.Length > 0)
        {
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i].name.IndexOf("Sitting_Idle_Loop", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    clips[i].loopTime = true;
                    clips[i].lockRootRotation = true;
                    clips[i].lockRootHeightY = true;
                    clips[i].lockRootPositionXZ = true;
                }
            }

            importer.clipAnimations = clips;
            dirty = true;
        }

        if (dirty)
            importer.SaveAndReimport();
    }

    private static AnimationClip FindSitClip()
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(UalPath);
        AnimationClip fallback = null;
        for (int i = 0; i < assets.Length; i++)
        {
            AnimationClip clip = assets[i] as AnimationClip;
            if (clip == null || clip.name.StartsWith("__preview"))
                continue;
            if (clip.name.IndexOf("Sitting_Idle_Loop", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return clip;
            if (fallback == null && clip.name.IndexOf("Sitting", System.StringComparison.OrdinalIgnoreCase) >= 0)
                fallback = clip;
        }

        return fallback;
    }

    private static RuntimeAnimatorController EnsureSitController(AnimationClip sitClip)
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(SitControllerPath);
        if (existing == null)
            existing = AnimatorController.CreateAnimatorControllerAtPath(SitControllerPath);

        AnimatorStateMachine machine = existing.layers[0].stateMachine;
        AnimatorState state = machine.defaultState;
        if (state == null)
            state = machine.AddState("SitIdle");
        state.motion = sitClip;
        state.name = "SitIdle";
        EditorUtility.SetDirty(existing);
        AssetDatabase.SaveAssets();
        return existing;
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
        var renderer = floor.GetComponent<Renderer>();
        if (renderer != null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
            {
                var mat = new Material(shader);
                mat.color = new Color(0.62f, 0.64f, 0.66f);
                renderer.sharedMaterial = mat;
            }
        }
    }

    private static void PlaceSofaPair(Transform parent, RuntimeAnimatorController sitController)
    {
        GameObject sofaPrefab = LoadPrefab(SofaPrefab);
        GameObject malePrefab = LoadPrefab(MaleCasual);
        GameObject femalePrefab = LoadPrefab(FemaleCasual);

        GameObject sofaM = (GameObject)PrefabUtility.InstantiatePrefab(sofaPrefab);
        sofaM.name = "Sofa_Male";
        sofaM.transform.SetParent(parent, true);
        sofaM.transform.SetPositionAndRotation(new Vector3(-1.6f, 0f, 8f), Quaternion.Euler(0f, 180f, 0f));

        GameObject sofaF = (GameObject)PrefabUtility.InstantiatePrefab(sofaPrefab);
        sofaF.name = "Sofa_Female";
        sofaF.transform.SetParent(parent, true);
        sofaF.transform.SetPositionAndRotation(new Vector3(1.6f, 0f, 8f), Quaternion.Euler(0f, 180f, 0f));

        SeatOnFurniture(malePrefab, "MaleCasual_Sofa", sofaM.transform, sitController, CharacterPoseId.SitRelaxed, 0.08f, null, null, true);
        SeatOnFurniture(femalePrefab, "FemaleCasual_Sofa", sofaF.transform, sitController, CharacterPoseId.SitRelaxed, 0.08f, null, null, true);
    }

    private static string PlaceDeskPair(Transform parent, RuntimeAnimatorController sitController)
    {
        GameObject groupPrefab = LoadPrefab(DeskGroupPrefab);
        GameObject malePrefab = LoadPrefab(MaleSemi);
        GameObject femalePrefab = LoadPrefab(FemaleSemi);
        if (malePrefab == null || femalePrefab == null)
            return "FAIL semi-business prefabs missing";

        GameObject group = (GameObject)PrefabUtility.InstantiatePrefab(groupPrefab);
        group.name = "DeskAndTwoChairs";
        group.transform.SetParent(parent, true);
        group.transform.SetPositionAndRotation(new Vector3(0f, 0f, 0f), Quaternion.identity);

        Transform lone = FindChild(group.transform, "OfficeChair (2)");
        if (lone != null)
            Object.DestroyImmediate(lone.gameObject);

        Transform chairA = FindChild(group.transform, "OfficeChair");
        Transform chairB = FindChild(group.transform, "OfficeChair (1)");
        Transform desk = FindChild(group.transform, "Desk");
        if (chairA == null || chairB == null || desk == null)
            return "FAIL desk group is missing a desk or a paired chair";
        if (FindChild(group.transform, "OfficeChair (2)") != null)
            return "FAIL leftover third chair";

        // The authored chairs sit too close for a body: seated knees cross the desk front.
        PullChairBack(chairA, desk, 0.16f);
        PullChairBack(chairB, desk, 0.16f);

        Bounds deskBounds = ComputeBounds(desk);
        float deskTop = deskBounds.max.y;

        Transform maleHands = CreateHandPair(parent, "MaleDeskHands", chairA, desk, deskTop);
        Transform femaleHands = CreateHandPair(parent, "FemaleDeskHands", chairB, desk, deskTop);

        SeatOnChair(malePrefab, "MaleSemi_Desk", chairA, desk, sitController, CharacterPoseId.SitAtDesk, maleHands.GetChild(0), maleHands.GetChild(1));
        SeatOnChair(femalePrefab, "FemaleSemi_Desk", chairB, desk, sitController, CharacterPoseId.SitAtDesk, femaleHands.GetChild(0), femaleHands.GetChild(1));
        return null;
    }

    private static void PlaceChairPair(Transform parent, RuntimeAnimatorController sitController)
    {
        GameObject malePrefab = LoadPrefab(MaleCasual);
        GameObject femalePrefab = LoadPrefab(FemaleCasual);

        GameObject chairM = PlaceOfficeChair(parent, "Chair_Male", new Vector3(-1.15f, 0f, -8f), 180f);
        GameObject chairF = PlaceOfficeChair(parent, "Chair_Female", new Vector3(1.15f, 0f, -8f), 180f);

        SeatOnOfficeChair(malePrefab, "MaleCasual_Chair", chairM.transform, sitController, 180f);
        SeatOnOfficeChair(femalePrefab, "FemaleCasual_Chair", chairF.transform, sitController, 180f);
    }

    private static GameObject PlaceOfficeChair(Transform parent, string name, Vector3 position, float yaw)
    {
        GameObject prefab = LoadPrefab(OfficeChairPrefab);
        GameObject chair = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        chair.name = name;
        chair.transform.SetParent(parent, true);

        // Keep the prefab's upright rotation, then yaw to the seat facing.
        Quaternion upright = chair.transform.rotation;
        Bounds bounds = ComputeBounds(chair.transform);
        if (bounds.size.y < bounds.size.z || bounds.max.y < 0.5f)
            upright = Quaternion.Euler(270f, 0f, 0f);
        chair.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f) * upright);

        bounds = ComputeBounds(chair.transform);
        if (Mathf.Abs(bounds.min.y) > 0.01f)
            chair.transform.position += Vector3.up * -bounds.min.y;

        return chair;
    }

    private static void SeatOnOfficeChair(
        GameObject prefab,
        string name,
        Transform chair,
        RuntimeAnimatorController sitController,
        float yaw)
    {
        Bounds bounds = ComputeNamedBounds(chair, "Fabric_plastic_part");
        if (bounds.size.sqrMagnitude < 0.01f)
            bounds = ComputeBounds(chair);

        Vector3 face = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        Vector3 seat = bounds.center;
        float seatY = EstimateSeatY(chair, bounds, seat);
        if (seatY > 0.56f || seatY < 0.36f)
            seatY = 0.47f;
        seat.y = seatY;

        GameObject character = SpawnCharacter(prefab, name, chair.parent);
        CharacterPoseDriver driver = CharacterPose.Bind(character, sitController);
        driver.SetRestHandsOnLap(true);
        driver.Apply(CharacterPoseId.SitRelaxed);
        driver.SeatHips(seat, Quaternion.LookRotation(face, Vector3.up), seatY, 0.08f);
    }

    private static Transform CreateHandPair(Transform parent, string name, Transform chair, Transform desk, float deskTop)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, true);

        Vector3 face = chair.forward;
        face.y = 0f;
        if (face.sqrMagnitude < 0.01f)
            face = Vector3.forward;
        face.Normalize();

        Vector3 right = Vector3.Cross(Vector3.up, face).normalized;
        Bounds deskBounds = ComputeBounds(desk);
        Vector3 nearEdge = deskBounds.center - face * (deskBounds.extents.z - 0.08f);
        Vector3 center = nearEdge;
        center.x = chair.position.x;
        center.y = deskTop + 0.028f;
        center.x = Mathf.Clamp(center.x, deskBounds.min.x + 0.12f, deskBounds.max.x - 0.12f);
        center.z = Mathf.Clamp(center.z, deskBounds.min.z + 0.06f, deskBounds.max.z - 0.06f);

        var left = new GameObject("LeftHand");
        left.transform.SetParent(root.transform, true);
        left.transform.position = center + Vector3.up * 0.022f;

        var rightGo = new GameObject("RightHand");
        rightGo.transform.SetParent(root.transform, true);
        rightGo.transform.position = center;
        return root.transform;
    }

    private static void SeatOnFurniture(
        GameObject prefab,
        string name,
        Transform furniture,
        RuntimeAnimatorController sitController,
        CharacterPoseId pose,
        float hipAboveSeat,
        Transform leftHand,
        Transform rightHand,
        bool restHandsOnLap = false)
    {
        Bounds bounds = ComputeBounds(furniture);
        Vector3 seat;
        Vector3 face;
        ResolveSeat(furniture, bounds, out seat, out face);
        float seatY = EstimateSeatY(furniture, bounds, seat);
        seat.y = seatY;

        GameObject character = SpawnCharacter(prefab, name, furniture.parent);
        CharacterPoseDriver driver = CharacterPose.Bind(character, sitController);
        driver.SetRestHandsOnLap(restHandsOnLap);
        driver.Apply(pose, leftHand, rightHand);
        driver.SeatHips(seat, Quaternion.LookRotation(face, Vector3.up), seatY, hipAboveSeat);
    }

    private static void SeatOnChair(
        GameObject prefab,
        string name,
        Transform chair,
        Transform desk,
        RuntimeAnimatorController sitController,
        CharacterPoseId pose,
        Transform leftHand,
        Transform rightHand)
    {
        Bounds bounds = ComputeNamedBounds(chair, "Fabric_plastic_part");
        if (bounds.size.sqrMagnitude < 0.01f)
            bounds = ComputeBounds(chair);

        Vector3 toDesk = desk.position - chair.position;
        toDesk.y = 0f;
        if (toDesk.sqrMagnitude < 0.01f)
            toDesk = Vector3.forward;
        toDesk.Normalize();

        Vector3 seat = bounds.center - toDesk * 0.02f;
        float seatY = EstimateSeatY(chair, bounds, seat);
        if (seatY > 0.56f || seatY < 0.36f)
            seatY = 0.47f;
        seat.y = seatY;

        GameObject character = SpawnCharacter(prefab, name, chair.parent);
        CharacterPoseDriver driver = CharacterPose.Bind(character, sitController);
        driver.Apply(pose, leftHand, rightHand);
        driver.SeatHips(seat, Quaternion.LookRotation(toDesk, Vector3.up), seatY, 0.08f);
    }

    private static void PullChairBack(Transform chair, Transform desk, float distance)
    {
        Vector3 away = chair.position - desk.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
            away = -chair.forward;
        chair.position += away.normalized * distance;
    }

    private static void ResolveSeat(Transform furniture, Bounds bounds, out Vector3 seat, out Vector3 face)
    {
        SitInteractable sit = furniture.GetComponent<SitInteractable>();
        Transform anchor = sit != null ? sit.SitAnchor : FindChild(furniture, "SitAnchor");
        if (anchor != null)
        {
            seat = anchor.position;
            face = Vector3.ProjectOnPlane(anchor.forward, Vector3.up);
            if (face.sqrMagnitude < 0.01f)
                face = Vector3.ProjectOnPlane(anchor.up, Vector3.up);
        }
        else
        {
            seat = bounds.center;
            face = Vector3.ProjectOnPlane(furniture.forward, Vector3.up);
            seat += face.normalized * Mathf.Min(0.08f, bounds.extents.z * 0.12f);
        }

        face.y = 0f;
        if (face.sqrMagnitude < 0.01f)
            face = Vector3.back;
        face.Normalize();
    }

    private static GameObject SpawnCharacter(GameObject prefab, string name, Transform parent)
    {
        GameObject character = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        character.name = name;
        character.transform.SetParent(parent, true);
        character.transform.localScale = Vector3.one;
        DisableColliders(character);
        return character;
    }

    private static float EstimateSeatY(Transform furniture, Bounds bounds, Vector3 seat)
    {
        Vector3 origin = new Vector3(seat.x, bounds.max.y + 0.35f, seat.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, bounds.size.y + 1.2f);
        float best = float.NegativeInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider == null || !hits[i].collider.transform.IsChildOf(furniture))
                continue;
            // Prefer the cushion, not the backrest top.
            if (hits[i].point.y > best && hits[i].point.y > bounds.min.y + 0.18f && hits[i].point.y <= 0.56f)
                best = hits[i].point.y;
        }

        if (best > bounds.min.y + 0.15f)
            return best;

        return bounds.min.y + Mathf.Clamp(bounds.size.y * 0.42f, 0.32f, 0.50f);
    }

    private static GameObject LoadPrefab(string path)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    private static void DisableColliders(GameObject root)
    {
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
            colliders[i].enabled = false;
    }

    private static Transform FindChild(Transform root, string name)
    {
        if (root.name == name)
            return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChild(root.GetChild(i), name);
            if (found != null)
                return found;
        }

        return null;
    }

    public static Bounds ComputeBounds(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(root.position, Vector3.one);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    private static Bounds ComputeNamedBounds(Transform root, string namePart)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        bool started = false;
        Bounds bounds = new Bounds(root.position, Vector3.zero);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i].name.IndexOf(namePart, System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            if (!started)
            {
                bounds = renderers[i].bounds;
                started = true;
            }
            else
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
        }

        return started ? bounds : new Bounds(root.position, Vector3.zero);
    }
}
