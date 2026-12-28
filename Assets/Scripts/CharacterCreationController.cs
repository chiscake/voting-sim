using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class CharacterCreationController : MonoBehaviour
{
    [Header("UI Inputs")]
    [SerializeField] private TMP_InputField lastNameInputField;
    [SerializeField] private TMP_InputField firstNameInputField;
    [SerializeField] private Button maleSexButton;
    [SerializeField] private Button femaleSexButton;
    [SerializeField] private Button submitButton;
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;

    [Header("Male Options")]
    [SerializeField] private GameObject[] malePrefabs;
    [SerializeField] private Sprite[] malePortraits;

    [Header("Female Options")]
    [SerializeField] private GameObject[] femalePrefabs;
    [SerializeField] private Sprite[] femalePortraits;

    [Header("Settings")]
    [SerializeField] private Transform modelSpawnPoint;
    [SerializeField] private string gameSceneName = "GameScene";
    [SerializeField] private RuntimeAnimatorController previewIdleController;

    [Header("Election")]
    [SerializeField] private CandidateCatalog candidateCatalog;

    private int currentModelIndex = 0;
    private GameObject currentSpawnedModel;
    private bool maleSelected = true;
    private Transform[] previewFingerBones;
    private Quaternion[] previewFingerRestRotations;
    private Transform[] previewStanceBones;
    private Quaternion[] previewStanceRestRotations;
    private Vector3[] previewStanceRestPositions;
    private Transform[] previewArmBones;
    private Quaternion[] previewArmRestRotations;
    private Vector3[] previewArmRestPositions;

    private static readonly HumanBodyBones[] PreviewStanceBones =
    {
        HumanBodyBones.Hips,
        HumanBodyBones.Spine,
        HumanBodyBones.Chest,
        HumanBodyBones.UpperChest,
        HumanBodyBones.Neck,
        HumanBodyBones.Head,
        HumanBodyBones.LeftShoulder,
        HumanBodyBones.RightShoulder,
        HumanBodyBones.LeftUpperLeg,
        HumanBodyBones.RightUpperLeg,
        HumanBodyBones.LeftLowerLeg,
        HumanBodyBones.RightLowerLeg,
        HumanBodyBones.LeftFoot,
        HumanBodyBones.RightFoot,
        HumanBodyBones.LeftToes,
        HumanBodyBones.RightToes
    };

    private static readonly HumanBodyBones[] PreviewArmBones =
    {
        HumanBodyBones.LeftUpperArm,
        HumanBodyBones.RightUpperArm,
        HumanBodyBones.LeftLowerArm,
        HumanBodyBones.RightLowerArm,
        HumanBodyBones.LeftHand,
        HumanBodyBones.RightHand
    };

    // Bind pose is a T-pose. These drops hang both arms evenly so the shoulder
    // line stays square to the camera. Idle_Neutral twists one arm forward.
    private const float MalePreviewArmHangDegrees = 80f;
    private const float FemalePreviewArmHangDegrees = 75f;

    private void Start()
    {
        CacheSexButtons();
        CacheNavButtons();
        WireSexButtons();
        RefreshSexButtonVisuals();

        if (firstNameInputField != null)
        {
            firstNameInputField.onValueChanged.AddListener(delegate { ValidateInputs(); });
        }
        if (lastNameInputField != null)
        {
            lastNameInputField.onValueChanged.AddListener(delegate { ValidateInputs(); });
        }

        UpdateCharacterPreview();
        RefreshCarouselNav();
        ValidateInputs();
    }

    private void LateUpdate()
    {
        ApplyPreviewStance();
        ApplyPreviewArmHang();
        StraightenPreviewFingers();
    }

    private void OnDestroy()
    {
        ClearPreviewFingerPose();
        ClearPreviewStancePose();
        ClearPreviewArmPose();
    }

    private void CacheSexButtons()
    {
        if (maleSexButton == null)
            maleSexButton = FindNavButton("MaleSexButton");
        if (femaleSexButton == null)
            femaleSexButton = FindNavButton("FemaleSexButton");
    }

    private void WireSexButtons()
    {
        if (maleSexButton != null)
            maleSexButton.onClick.AddListener(SelectMale);
        if (femaleSexButton != null)
            femaleSexButton.onClick.AddListener(SelectFemale);
    }

    public void SelectMale()
    {
        SelectSex(true);
    }

    public void SelectFemale()
    {
        SelectSex(false);
    }

    private void SelectSex(bool male)
    {
        if (maleSelected == male)
        {
            RefreshSexButtonVisuals();
            return;
        }

        maleSelected = male;
        currentModelIndex = 0;
        RefreshSexButtonVisuals();
        UpdateCharacterPreview();
        RefreshCarouselNav();
    }

    private void RefreshSexButtonVisuals()
    {
        ApplySexButtonVisual(maleSexButton, maleSelected, "Мужской");
        ApplySexButtonVisual(femaleSexButton, !maleSelected, "Женский");
    }

    private static void ApplySexButtonVisual(Button button, bool selected, string label)
    {
        if (button == null)
            return;

        var vs = button.GetComponent<VsButton>();
        if (vs == null)
            return;

        vs.SetVariant(selected ? VsButtonVariant.Primary : VsButtonVariant.Secondary, label);
    }

    private void CacheNavButtons()
    {
        if (previousButton == null)
            previousButton = FindNavButton("PreviousButton");
        if (nextButton == null)
            nextButton = FindNavButton("NextButton");
    }

    private static Button FindNavButton(string objectName)
    {
        var buttons = FindObjectsByType<Button>(FindObjectsInactive.Include);
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] != null && buttons[i].gameObject.name == objectName)
                return buttons[i];
        }
        return null;
    }

    private void ValidateInputs()
    {
        if (submitButton == null) return;

        bool isFirstNameValid = firstNameInputField != null && !string.IsNullOrWhiteSpace(firstNameInputField.text);
        bool isLastNameValid = lastNameInputField != null && !string.IsNullOrWhiteSpace(lastNameInputField.text);

        submitButton.interactable = isFirstNameValid && isLastNameValid;
    }

    private bool IsMale()
    {
        return maleSelected;
    }

    private GameObject[] GetActivePrefabs()
    {
        return IsMale() ? malePrefabs : femalePrefabs;
    }

    private Sprite[] GetActivePortraits()
    {
        return IsMale() ? malePortraits : femalePortraits;
    }

    private int GetActivePrefabCount()
    {
        GameObject[] prefabs = GetActivePrefabs();
        return prefabs == null ? 0 : prefabs.Length;
    }

    private void RefreshCarouselNav()
    {
        bool showNav = GetActivePrefabCount() > 1;
        if (previousButton != null)
            previousButton.gameObject.SetActive(showNav);
        if (nextButton != null)
            nextButton.gameObject.SetActive(showNav);
    }

    // Next/previous are no-ops when the active sex has a single prefab.
    public void NextModel()
    {
        GameObject[] prefabs = GetActivePrefabs();
        if (prefabs == null || prefabs.Length <= 1) return;

        currentModelIndex = (currentModelIndex + 1) % prefabs.Length;
        UpdateCharacterPreview();
    }

    public void PreviousModel()
    {
        GameObject[] prefabs = GetActivePrefabs();
        if (prefabs == null || prefabs.Length <= 1) return;

        currentModelIndex = (currentModelIndex - 1 + prefabs.Length) % prefabs.Length;
        UpdateCharacterPreview();
    }

    private void UpdateCharacterPreview()
    {
        ClearPreviewFingerPose();
        ClearPreviewStancePose();
        ClearPreviewArmPose();
        if (currentSpawnedModel != null)
        {
            Destroy(currentSpawnedModel);
        }

        GameObject[] prefabs = GetActivePrefabs();
        if (prefabs == null || prefabs.Length == 0)
            return;

        if (currentModelIndex < 0 || currentModelIndex >= prefabs.Length)
            currentModelIndex = 0;

        GameObject prefabToSpawn = prefabs[currentModelIndex];
        if (prefabToSpawn == null)
            return;

        if (modelSpawnPoint != null)
        {
            currentSpawnedModel = Instantiate(prefabToSpawn, modelSpawnPoint.position, modelSpawnPoint.rotation);
            currentSpawnedModel.transform.SetParent(modelSpawnPoint);
        }
        else
        {
            currentSpawnedModel = Instantiate(prefabToSpawn, Vector3.zero, Quaternion.identity);
        }

        CachePreviewFingerRestPose(currentSpawnedModel);
        CachePreviewStanceRestPose(currentSpawnedModel);
        CachePreviewArmRestPose(currentSpawnedModel);
        ApplyPreviewIdlePose(currentSpawnedModel);
        ApplyPreviewStance();
        ApplyPreviewArmHang();
        StraightenPreviewFingers();
    }

    // Prefabs ship with Idle_Gun. Creation preview keeps that controller swapped
    // to Idle_Neutral, then restores bind-pose stance, square shoulders, hanging
    // arms, and straight fingers. Idle_Neutral itself twists the shoulders.
    private void ApplyPreviewIdlePose(GameObject model)
    {
        if (model == null || previewIdleController == null)
            return;

        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null)
            return;

        animator.runtimeAnimatorController = previewIdleController;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Play(0, 0, 0f);
        animator.Update(0f);
    }

    // Bind pose has straight, aligned fingers. Cache those local rotations before
    // the Animator evaluates, then reapply them after each idle frame.
    private void CachePreviewFingerRestPose(GameObject model)
    {
        ClearPreviewFingerPose();
        if (model == null)
            return;

        var bones = new List<Transform>();
        CollectFingerBones(model.transform, bones);
        previewFingerBones = bones.ToArray();
        previewFingerRestRotations = new Quaternion[previewFingerBones.Length];
        for (int i = 0; i < previewFingerBones.Length; i++)
            previewFingerRestRotations[i] = previewFingerBones[i].localRotation;
    }

    private void StraightenPreviewFingers()
    {
        if (previewFingerBones == null || previewFingerRestRotations == null)
            return;

        for (int i = 0; i < previewFingerBones.Length; i++)
        {
            if (previewFingerBones[i] != null)
                previewFingerBones[i].localRotation = previewFingerRestRotations[i];
        }
    }

    private static void CollectFingerBones(Transform root, List<Transform> bones)
    {
        if (root == null)
            return;

        if (IsFingerBoneName(root.name))
            bones.Add(root);

        for (int i = 0; i < root.childCount; i++)
            CollectFingerBones(root.GetChild(i), bones);
    }

    private static bool IsFingerBoneName(string boneName)
    {
        return boneName.Contains("Thumb")
            || boneName.Contains("Index")
            || boneName.Contains("Middle")
            || boneName.Contains("Ring")
            || boneName.Contains("Little")
            || boneName.Contains("Pinky");
    }

    private void ClearPreviewFingerPose()
    {
        previewFingerBones = null;
        previewFingerRestRotations = null;
    }

    // Idle_Neutral twists the hips, torso, and shoulders and crosses or lifts a
    // foot. Bind pose keeps both feet flat, level, and apart, with a straight
    // upright torso and shoulders facing forward.
    private void CachePreviewStanceRestPose(GameObject model)
    {
        ClearPreviewStancePose();
        if (model == null)
            return;

        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        var bones = new List<Transform>();
        for (int i = 0; i < PreviewStanceBones.Length; i++)
        {
            Transform bone = animator.GetBoneTransform(PreviewStanceBones[i]);
            if (bone != null)
                bones.Add(bone);
        }

        previewStanceBones = bones.ToArray();
        previewStanceRestRotations = new Quaternion[previewStanceBones.Length];
        previewStanceRestPositions = new Vector3[previewStanceBones.Length];
        for (int i = 0; i < previewStanceBones.Length; i++)
        {
            previewStanceRestRotations[i] = previewStanceBones[i].localRotation;
            previewStanceRestPositions[i] = previewStanceBones[i].localPosition;
        }
    }

    private void ApplyPreviewStance()
    {
        if (previewStanceBones == null || previewStanceRestRotations == null || previewStanceRestPositions == null)
            return;

        for (int i = 0; i < previewStanceBones.Length; i++)
        {
            if (previewStanceBones[i] == null)
                continue;

            previewStanceBones[i].localRotation = previewStanceRestRotations[i];
            previewStanceBones[i].localPosition = previewStanceRestPositions[i];
        }
    }

    private void ClearPreviewStancePose()
    {
        previewStanceBones = null;
        previewStanceRestRotations = null;
        previewStanceRestPositions = null;
    }

    // Idle_Neutral leaves one arm forward. Restore the bind-pose arm chain, then
    // drop both upper arms by the same angle so the shoulders face the camera.
    private void CachePreviewArmRestPose(GameObject model)
    {
        ClearPreviewArmPose();
        if (model == null)
            return;

        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        var bones = new List<Transform>();
        for (int i = 0; i < PreviewArmBones.Length; i++)
        {
            Transform bone = animator.GetBoneTransform(PreviewArmBones[i]);
            if (bone != null)
                bones.Add(bone);
        }

        previewArmBones = bones.ToArray();
        previewArmRestRotations = new Quaternion[previewArmBones.Length];
        previewArmRestPositions = new Vector3[previewArmBones.Length];
        for (int i = 0; i < previewArmBones.Length; i++)
        {
            previewArmRestRotations[i] = previewArmBones[i].localRotation;
            previewArmRestPositions[i] = previewArmBones[i].localPosition;
        }
    }

    private void ApplyPreviewArmHang()
    {
        if (currentSpawnedModel == null || previewArmBones == null || previewArmRestRotations == null || previewArmRestPositions == null)
            return;

        for (int i = 0; i < previewArmBones.Length; i++)
        {
            if (previewArmBones[i] == null)
                continue;

            previewArmBones[i].localRotation = previewArmRestRotations[i];
            previewArmBones[i].localPosition = previewArmRestPositions[i];
        }

        Animator animator = currentSpawnedModel.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        float hangDegrees = IsMale() ? MalePreviewArmHangDegrees : FemalePreviewArmHangDegrees;
        Transform leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Vector3 axis = currentSpawnedModel.transform.forward;
        if (leftUpper != null)
            leftUpper.Rotate(axis, hangDegrees, Space.World);
        if (rightUpper != null)
            rightUpper.Rotate(axis, -hangDegrees, Space.World);
    }

    private void ClearPreviewArmPose()
    {
        previewArmBones = null;
        previewArmRestRotations = null;
        previewArmRestPositions = null;
    }

    public void SubmitCharacter()
    {
        string fName = firstNameInputField != null ? firstNameInputField.text.Trim() : "";
        string lName = lastNameInputField != null ? lastNameInputField.text.Trim() : "";
        if (string.IsNullOrWhiteSpace(fName) || string.IsNullOrWhiteSpace(lName)) return;

        string sex = IsMale() ? "M" : "F";

        Sprite[] portraits = GetActivePortraits();
        Sprite chosenPortrait = (portraits != null && portraits.Length > currentModelIndex)
            ? portraits[currentModelIndex]
            : null;

        GameObject[] prefabs = GetActivePrefabs();
        GameObject chosenPrefab = (prefabs != null && currentModelIndex >= 0 && currentModelIndex < prefabs.Length)
            ? prefabs[currentModelIndex]
            : null;
        if (chosenPrefab != null)
            ProfilePhotoSession.Ensure().CapturePlayer(chosenPrefab);
        else
            Debug.LogError("CharacterCreationController: no prefab available for profile photo capture.");

        if (PlayerData.Instance != null)
        {
            PlayerData.Instance.SetCharacterData(fName, lName, sex, currentModelIndex, chosenPortrait);
        }

        if (ElectionSession.Instance == null)
        {
            var go = new GameObject("ElectionSession");
            go.AddComponent<ElectionSession>();
        }

        if (candidateCatalog != null)
            ElectionSession.Instance.BeginNewGame(candidateCatalog);
        else
            Debug.LogError("CharacterCreationController: candidateCatalog is not assigned.");

        // A persistent guide can survive returning to the main menu; start a fresh quest run.
        QuestGuideManager.ResetProgressForNewGame();

        SceneManager.LoadScene(gameSceneName);
    }
}
