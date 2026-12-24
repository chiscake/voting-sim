using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Assets/Scenes/Tests/PoseTest.unity: sofa, desk, and chair sit setups
/// driven by <see cref="CharacterPose"/>.
/// Menu: Voting Sim → Build Pose Test Scene
/// Batch: -executeMethod PoseTestSceneBuilder.BuildAndCapture
/// </summary>
public static class PoseTestSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/Tests/PoseTest.unity";
    private const string UalPath = "Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx";
    private const string SitControllerPath = "Assets/Art/Quaternius/Characters/Prefabs/CharacterSit.controller";

    private const string MaleCasual = "Assets/Prefabs/Characters/PlayerVariant_M_Casual_01.prefab";
    private const string FemaleCasual = "Assets/Prefabs/Characters/PlayerVariant_F_Casual_01.prefab";
    private const string MaleSemi = "Assets/Prefabs/Characters/PlayerVariant_M_SemiFormal_01.prefab";
    private const string FemaleSemi = "Assets/Prefabs/Characters/PlayerVariant_F_SemiFormal_01.prefab";

    private const string SofaPrefab = "Assets/Art/Interior/Home/Prefabs/Sofa.prefab";
    private const string OfficeChairPrefab = "Assets/Art/Interior/PollingStation/Prefabs/OfficeChair.prefab";
    private const string DeskPrefab = "Assets/Art/Interior/PollingStation/Prefabs/Desk.prefab";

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

        GameObject sofaM = PlaceSofaOnAxis(sofaPrefab, parent, "Sofa_Male", 8f);
        GameObject sofaF = PlaceSofaOnAxis(sofaPrefab, parent, "Sofa_Female", 4.6f);

        GameObject maleSofa = SeatOnFurniture(malePrefab, "MaleCasual_Sofa", sofaM.transform, sitController, CharacterPoseId.SitRelaxed, 0.08f, null, null, true);
        GameObject femaleSofa = SeatOnFurniture(femalePrefab, "FemaleCasual_Sofa", sofaF.transform, sitController, CharacterPoseId.SitRelaxed, 0.08f, null, null, true);
        SnapCharacterToAxis(maleSofa);
        SnapCharacterToAxis(femaleSofa);
        AttachLapHandHandles(maleSofa, parent, "MaleCasual_Sofa_Pose");
        AttachLapHandHandles(femaleSofa, parent, "FemaleCasual_Sofa_Pose");
        AttachLowerArmHandles(maleSofa, "MaleCasual_Sofa_Pose");
        AttachLowerArmHandles(femaleSofa, "FemaleCasual_Sofa_Pose");
        AttachBodyHandles(maleSofa, parent, "MaleCasual_Sofa_Pose");
        AttachBodyHandles(femaleSofa, parent, "FemaleCasual_Sofa_Pose");
        OrganizePoseGroup(maleSofa, "MaleCasual_Sofa_Pose");
        OrganizePoseGroup(femaleSofa, "FemaleCasual_Sofa_Pose");
        OrderSetup(
            parent,
            "Sofa_Male",
            "MaleCasual_Sofa",
            "MaleCasual_Sofa_Pose",
            "Sofa_Female",
            "FemaleCasual_Sofa",
            "FemaleCasual_Sofa_Pose");
    }

    private static string PlaceDeskPair(Transform parent, RuntimeAnimatorController sitController)
    {
        GameObject malePrefab = LoadPrefab(MaleSemi);
        GameObject femalePrefab = LoadPrefab(FemaleSemi);
        if (malePrefab == null || femalePrefab == null)
            return "FAIL semi-business prefabs missing";
        if (LoadPrefab(DeskPrefab) == null)
            return "FAIL desk prefab missing";

        string maleResult = PlaceDeskStation(parent, malePrefab, sitController, "Male", 0.8f);
        if (maleResult != null)
            return maleResult;
        string femaleResult = PlaceDeskStation(parent, femalePrefab, sitController, "Female", -2.4f);
        if (femaleResult != null)
            return femaleResult;

        OrderSetup(
            parent,
            "Chair_Male_Desk",
            "Desk_Male",
            "MaleSemi_Desk",
            "MaleSemi_Desk_Pose",
            "Chair_Female_Desk",
            "Desk_Female",
            "FemaleSemi_Desk",
            "FemaleSemi_Desk_Pose");
        return null;
    }

    private static string PlaceDeskStation(
        Transform parent,
        GameObject prefab,
        RuntimeAnimatorController sitController,
        string who,
        float seatZ)
    {
        GameObject chair = PlaceOfficeChair(parent, "Chair_" + who + "_Desk", new Vector3(0f, 0f, seatZ), 0f);
        GameObject desk = PlaceDeskOnAxis(parent, "Desk_" + who, seatZ + 0.78f);
        if (desk == null)
            return "FAIL could not place desk for " + who;

        // Sit close enough for the knees to meet the desk front and the hands to reach the top.
        PullChairBack(chair.transform, desk.transform, -0.06f);

        Bounds deskBounds = ComputeBounds(desk.transform);
        string poseName = who + "Semi_Desk_Pose";
        Transform hands = CreateHandPair(parent, poseName, chair.transform, desk.transform, deskBounds.max.y);
        GameObject character = SeatOnChair(
            prefab,
            who + "Semi_Desk",
            chair.transform,
            desk.transform,
            sitController,
            CharacterPoseId.SitAtDesk,
            hands.GetChild(0),
            hands.GetChild(1));
        SnapCharacterToAxis(character);
        AttachLowerArmHandles(character, poseName);
        AttachBodyHandles(character, parent, poseName);
        OrganizePoseGroup(character, poseName);
        return null;
    }

    private static void PlaceChairPair(Transform parent, RuntimeAnimatorController sitController)
    {
        GameObject malePrefab = LoadPrefab(MaleCasual);
        GameObject femalePrefab = LoadPrefab(FemaleCasual);

        GameObject chairM = PlaceOfficeChair(parent, "Chair_Male", new Vector3(0f, 0f, -8f), 0f);
        GameObject chairF = PlaceOfficeChair(parent, "Chair_Female", new Vector3(0f, 0f, -11.2f), 0f);

        GameObject maleChair = SeatOnOfficeChair(malePrefab, "MaleCasual_Chair", chairM.transform, sitController, 0f);
        GameObject femaleChair = SeatOnOfficeChair(femalePrefab, "FemaleCasual_Chair", chairF.transform, sitController, 0f);
        SnapCharacterToAxis(maleChair);
        SnapCharacterToAxis(femaleChair);
        AttachLapHandHandles(maleChair, parent, "MaleCasual_Chair_Pose");
        AttachLapHandHandles(femaleChair, parent, "FemaleCasual_Chair_Pose");
        AttachLowerArmHandles(maleChair, "MaleCasual_Chair_Pose");
        AttachLowerArmHandles(femaleChair, "FemaleCasual_Chair_Pose");
        AttachBodyHandles(maleChair, parent, "MaleCasual_Chair_Pose");
        AttachBodyHandles(femaleChair, parent, "FemaleCasual_Chair_Pose");
        OrganizePoseGroup(maleChair, "MaleCasual_Chair_Pose");
        OrganizePoseGroup(femaleChair, "FemaleCasual_Chair_Pose");
        OrderSetup(
            parent,
            "Chair_Male",
            "MaleCasual_Chair",
            "MaleCasual_Chair_Pose",
            "Chair_Female",
            "FemaleCasual_Chair",
            "FemaleCasual_Chair_Pose");
    }

    private static GameObject PlaceSofaOnAxis(GameObject prefab, Transform parent, string name, float seatZ)
    {
        GameObject sofa = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        sofa.name = name;
        sofa.transform.SetParent(parent, true);
        FaceSeatAlongPositiveZ(sofa.transform);
        AlignSeatToAxis(sofa.transform, seatZ);
        return sofa;
    }

    private static GameObject PlaceDeskOnAxis(Transform parent, string name, float centerZ)
    {
        GameObject prefab = LoadPrefab(DeskPrefab);
        if (prefab == null)
            return null;

        GameObject desk = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        desk.name = name;
        desk.transform.SetParent(parent, true);
        desk.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        Bounds bounds = ComputeBounds(desk.transform);
        if (bounds.size.y < 0.4f || bounds.size.y > 1.4f)
            desk.transform.rotation = Quaternion.Euler(270f, 0f, 0f);

        // DeskAndChairs faces the sitters after a 180 yaw; keep that authored facing.
        desk.transform.rotation = Quaternion.Euler(0f, 180f, 0f) * desk.transform.rotation;
        bounds = ComputeBounds(desk.transform);
        desk.transform.position += new Vector3(-bounds.center.x, -bounds.min.y, centerZ - bounds.center.z);
        return desk;
    }

    private static void FaceSeatAlongPositiveZ(Transform furniture)
    {
        SitInteractable sit = furniture.GetComponent<SitInteractable>();
        Transform anchor = sit != null ? sit.SitAnchor : FindChild(furniture, "SitAnchor");
        Vector3 face = anchor != null ? anchor.forward : furniture.forward;
        face.y = 0f;
        if (face.sqrMagnitude < 0.01f)
            face = Vector3.forward;
        float yaw = Vector3.SignedAngle(face.normalized, Vector3.forward, Vector3.up);
        furniture.Rotate(0f, yaw, 0f, Space.World);
    }

    private static void AlignSeatToAxis(Transform furniture, float seatZ)
    {
        SitInteractable sit = furniture.GetComponent<SitInteractable>();
        Transform anchor = sit != null ? sit.SitAnchor : FindChild(furniture, "SitAnchor");
        Vector3 seat = anchor != null ? anchor.position : ComputeBounds(furniture).center;
        furniture.position += new Vector3(-seat.x, 0f, seatZ - seat.z);

        Bounds bounds = ComputeBounds(furniture);
        if (Mathf.Abs(bounds.min.y) > 0.01f)
            furniture.position += Vector3.up * -bounds.min.y;
    }

    private static void SnapCharacterToAxis(GameObject character)
    {
        if (character == null)
            return;

        Vector3 position = character.transform.position;
        position.x = 0f;
        character.transform.SetPositionAndRotation(position, Quaternion.LookRotation(Vector3.forward, Vector3.up));

        CharacterPoseDriver driver = character.GetComponent<CharacterPoseDriver>();
        if (driver == null)
            driver = character.GetComponentInChildren<CharacterPoseDriver>();
        if (driver != null)
            driver.Evaluate();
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

    private static GameObject SeatOnOfficeChair(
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
        return character;
    }

    private static void AttachLapHandHandles(GameObject character, Transform parent, string name)
    {
        if (character == null)
            return;

        CharacterPoseDriver driver = character.GetComponent<CharacterPoseDriver>();
        if (driver == null)
            driver = character.GetComponentInChildren<CharacterPoseDriver>();
        if (driver == null)
            return;

        driver.Evaluate();
        Animator animator = character.GetComponent<Animator>();
        if (animator == null)
            animator = character.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        Transform leftBone = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rightBone = animator.GetBoneTransform(HumanBodyBones.RightHand);
        if (leftBone == null || rightBone == null)
            return;

        var root = new GameObject(name);
        root.transform.SetParent(parent, true);

        var left = new GameObject("LeftHand");
        left.transform.SetParent(root.transform, true);
        left.transform.position = leftBone.position;

        var right = new GameObject("RightHand");
        right.transform.SetParent(root.transform, true);
        right.transform.position = rightBone.position;

        driver.Apply(CharacterPoseId.SitRelaxed, left.transform, right.transform);
    }

    private static void AttachLowerArmHandles(GameObject character, string handleGroupName)
    {
        if (character == null)
            return;

        CharacterPoseDriver driver = character.GetComponent<CharacterPoseDriver>();
        if (driver == null)
            driver = character.GetComponentInChildren<CharacterPoseDriver>();
        if (driver == null)
            return;

        driver.Evaluate();
        Animator animator = character.GetComponent<Animator>();
        if (animator == null)
            animator = character.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        Transform leftBone = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform rightBone = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        GameObject group = GameObject.Find(handleGroupName);
        if (leftBone == null || rightBone == null || group == null)
            return;

        Transform left = group.transform.Find("LeftLowerArm");
        if (left == null)
        {
            var leftGo = new GameObject("LeftLowerArm");
            leftGo.transform.SetParent(group.transform, true);
            left = leftGo.transform;
        }

        Transform right = group.transform.Find("RightLowerArm");
        if (right == null)
        {
            var rightGo = new GameObject("RightLowerArm");
            rightGo.transform.SetParent(group.transform, true);
            right = rightGo.transform;
        }

        left.SetPositionAndRotation(leftBone.position, leftBone.rotation);
        right.SetPositionAndRotation(rightBone.position, rightBone.rotation);
        driver.SetLowerArmTargets(left, right);
    }

    private static void AttachBodyHandles(GameObject character, Transform parent, string groupName)
    {
        if (character == null)
            return;

        CharacterPoseDriver driver = character.GetComponent<CharacterPoseDriver>();
        if (driver == null)
            driver = character.GetComponentInChildren<CharacterPoseDriver>();
        if (driver == null)
            return;

        driver.Evaluate();
        Animator animator = character.GetComponent<Animator>();
        if (animator == null)
            animator = character.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        Transform hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        if (chestBone == null)
            chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
        if (hipsBone == null || chestBone == null)
            return;

        GameObject group = GameObject.Find(groupName);
        if (group == null)
        {
            group = new GameObject(groupName);
            group.transform.SetParent(parent, true);
        }

        Transform hips = EnsureHandle(group.transform, "Hips");
        Transform chest = EnsureHandle(group.transform, "Chest");
        hips.SetPositionAndRotation(hipsBone.position, hipsBone.rotation);
        chest.SetPositionAndRotation(chestBone.position, chestBone.rotation);
        driver.SetBodyTargets(hips, chest);
    }

    private static void OrganizePoseGroup(GameObject character, string groupName)
    {
        GameObject group = GameObject.Find(groupName);
        if (group == null)
            return;

        if (character != null)
            group.transform.SetPositionAndRotation(character.transform.position, Quaternion.identity);

        string[] order =
        {
            "LeftHand",
            "LeftLowerArm",
            "RightHand",
            "RightLowerArm",
            "Hips",
            "Chest"
        };
        for (int i = 0; i < order.Length; i++)
        {
            Transform handle = group.transform.Find(order[i]);
            if (handle != null)
                handle.SetSiblingIndex(i);
        }
    }

    private static void OrderSetup(Transform parent, params string[] names)
    {
        if (parent == null || names == null)
            return;

        for (int i = 0; i < names.Length; i++)
        {
            Transform child = parent.Find(names[i]);
            if (child != null)
                child.SetSiblingIndex(i);
        }
    }

    private static Transform EnsureHandle(Transform group, string name)
    {
        Transform existing = group.Find(name);
        if (existing != null)
            return existing;

        var handle = new GameObject(name);
        handle.transform.SetParent(group, true);
        return handle.transform;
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

    private static GameObject SeatOnFurniture(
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
        return character;
    }

    private static GameObject SeatOnChair(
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
        return character;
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
