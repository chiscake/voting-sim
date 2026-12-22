using UnityEngine;

/// <summary>
/// Shows the chosen character on a sofa or office chair and holds the sit pose baked from PoseTest.
/// The body stays aligned with the seat while the first-person camera can still look around.
/// </summary>
public class PlayerSofaSitPose : MonoBehaviour
{
    private PlayerCharacterVisual visual;
    private GameObject model;
    private Transform modelParent;
    private Vector3 modelLocalPosition;
    private Quaternion modelLocalRotation;
    private Vector3 modelLocalScale;
    private bool modelWasVisible;
    private bool capturedModel;
    private GameObject poseRoot;
    private Renderer[] hiddenHeadRenderers;
    private bool[] hiddenHeadWasEnabled;

    /// <summary>Eye line sits a little above the Head bone on these casual models.</summary>
    private const float EyeAboveHeadBone = 0.08f;

    public void Begin(SitInteractable seat)
    {
        End();
        if (seat == null || seat.BakedSitPose == BakedSitPoseId.None)
            return;

        SitPoseLibrary library = SitPoseLibrary.Load();
        if (library == null || library.sitController == null)
        {
            Debug.LogWarning("PlayerSofaSitPose: baked sit pose library is missing.");
            return;
        }

        bool female = IsFemale();
        SitPoseBake bake = library.Get(seat.BakedSitPose, female);
        if (bake == null || !bake.IsValid)
        {
            Debug.LogWarning("PlayerSofaSitPose: sit pose bake is missing for " + seat.BakedSitPose + " " + (female ? "female." : "male."));
            return;
        }

        visual = GetComponent<PlayerCharacterVisual>();
        if (visual == null)
            visual = GetComponentInChildren<PlayerCharacterVisual>();
        if (visual == null || visual.SpawnedModel == null)
        {
            Debug.LogWarning("PlayerSofaSitPose: player character model is not spawned.");
            return;
        }

        model = visual.SpawnedModel;
        modelParent = model.transform.parent;
        modelLocalPosition = model.transform.localPosition;
        modelLocalRotation = model.transform.localRotation;
        modelLocalScale = model.transform.localScale;
        modelWasVisible = visual.ShowCharacterModel;
        capturedModel = true;

        visual.SetShowCharacterModel(true);
        Transform furniture = seat.transform;
        Vector3 worldScale = model.transform.lossyScale;
        model.transform.SetParent(furniture, true);
        model.transform.SetPositionAndRotation(
            furniture.TransformPoint(bake.characterLocalPosition),
            furniture.rotation * bake.characterLocalRotation);
        // Office chairs are scaled; keep the character at its gameplay size.
        model.transform.localScale = DivideScale(worldScale, furniture.lossyScale);

        poseRoot = new GameObject("BakedSitPose");
        poseRoot.transform.SetParent(furniture, true);
        // PoseTest characters face +Z under an identity pose root, and wrist rotation
        // is relative to that parent. Match the seated character so the same delta
        // is applied after the seat turns the body.
        poseRoot.transform.SetPositionAndRotation(furniture.position, model.transform.rotation);

        Transform leftHand = CreateHandle("LeftHand", furniture, bake.leftHand);
        Transform rightHand = CreateHandle("RightHand", furniture, bake.rightHand);
        Transform leftLowerArm = CreateHandle("LeftLowerArm", furniture, bake.leftLowerArm);
        Transform rightLowerArm = CreateHandle("RightLowerArm", furniture, bake.rightLowerArm);
        Transform hips = CreateHandle("Hips", furniture, bake.hips);
        Transform chest = CreateHandle("Chest", furniture, bake.chest);

        CharacterPoseDriver driver = CharacterPose.Bind(model, library.sitController);
        if (driver == null)
            return;

        driver.SetRestHandsOnLap(true);
        driver.ApplyBakedSit(
            bake.pose,
            leftHand,
            rightHand,
            leftLowerArm,
            rightLowerArm,
            hips,
            chest);
        HideHeadForFirstPerson();
    }

    /// <summary>
    /// Flat world direction the seated body faces. The sit anchor can yaw away from
    /// that facing, so look limits use the body instead of the anchor.
    /// </summary>
    public bool TryGetSeatedFacing(out Vector3 flatForward)
    {
        flatForward = Vector3.forward;
        if (model == null || !model.activeInHierarchy)
            return false;

        Vector3 flat = Vector3.ProjectOnPlane(model.transform.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f)
            return false;

        flatForward = flat.normalized;
        return true;
    }

    /// <summary>
    /// World Y of the seated eye line after the baked pose is applied.
    /// Male and female heads sit at different heights, so the camera follows this value.
    /// </summary>
    public bool TryGetSeatedEyeWorldY(out float worldY)
    {
        worldY = 0f;
        if (model == null || !model.activeInHierarchy)
            return false;

        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return false;

        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head == null)
            return false;

        worldY = head.position.y + EyeAboveHeadBone;
        return true;
    }

    public void End()
    {
        if (model != null)
        {
            CharacterPose.Clear(model);
            RestoreHead();
        }

        if (poseRoot != null)
        {
            Destroy(poseRoot);
            poseRoot = null;
        }

        if (capturedModel && model != null)
        {
            model.transform.SetParent(modelParent, false);
            model.transform.localPosition = modelLocalPosition;
            model.transform.localRotation = modelLocalRotation;
            model.transform.localScale = modelLocalScale;
            if (visual != null)
                visual.SetShowCharacterModel(modelWasVisible);
        }

        model = null;
        visual = null;
        modelParent = null;
        capturedModel = false;
    }

    private Transform CreateHandle(string name, Transform furniture, SitPoseHandleBake bake)
    {
        var handle = new GameObject(name);
        handle.transform.SetParent(poseRoot.transform, true);
        handle.transform.SetPositionAndRotation(
            furniture.TransformPoint(bake.localPosition),
            furniture.rotation * bake.localRotation);
        return handle.transform;
    }

    private void HideHeadForFirstPerson()
    {
        hiddenHeadRenderers = null;
        hiddenHeadWasEnabled = null;
        if (model == null)
            return;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        int count = 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (IsHeadRenderer(renderers[i]))
                count++;
        }

        if (count == 0)
            return;

        hiddenHeadRenderers = new Renderer[count];
        hiddenHeadWasEnabled = new bool[count];
        int write = 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (!IsHeadRenderer(renderers[i]))
                continue;

            hiddenHeadRenderers[write] = renderers[i];
            hiddenHeadWasEnabled[write] = renderers[i].enabled;
            renderers[i].enabled = false;
            write++;
        }
    }

    private void RestoreHead()
    {
        if (hiddenHeadRenderers == null)
            return;

        for (int i = 0; i < hiddenHeadRenderers.Length; i++)
        {
            if (hiddenHeadRenderers[i] != null)
                hiddenHeadRenderers[i].enabled = hiddenHeadWasEnabled[i];
        }

        hiddenHeadRenderers = null;
        hiddenHeadWasEnabled = null;
    }

    private static bool IsHeadRenderer(Renderer renderer)
    {
        if (renderer == null)
            return false;

        Transform current = renderer.transform;
        while (current != null)
        {
            if (current.name == "Head" || current.name.EndsWith("_Head"))
                return true;
            current = current.parent;
        }

        return false;
    }

    private static Vector3 DivideScale(Vector3 worldScale, Vector3 parentScale)
    {
        return new Vector3(
            DivideAxis(worldScale.x, parentScale.x),
            DivideAxis(worldScale.y, parentScale.y),
            DivideAxis(worldScale.z, parentScale.z));
    }

    private static float DivideAxis(float world, float parent)
    {
        return Mathf.Abs(parent) > 0.0001f ? world / parent : world;
    }

    private static bool IsFemale()
    {
        string sex = PlayerData.Instance != null ? PlayerData.Instance.sex : "M";
        return !string.IsNullOrEmpty(sex) && sex.Trim().ToUpperInvariant().StartsWith("F");
    }
}
