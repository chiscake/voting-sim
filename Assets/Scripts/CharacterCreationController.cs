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

    private static readonly HumanBodyBones[] PreviewStanceBones =
    {
        HumanBodyBones.Hips,
        HumanBodyBones.Spine,
        HumanBodyBones.Chest,
        HumanBodyBones.UpperChest,
        HumanBodyBones.Neck,
        HumanBodyBones.Head,
        HumanBodyBones.LeftUpperLeg,
        HumanBodyBones.RightUpperLeg,
        HumanBodyBones.LeftLowerLeg,
        HumanBodyBones.RightLowerLeg,
        HumanBodyBones.LeftFoot,
        HumanBodyBones.RightFoot,
        HumanBodyBones.LeftToes,
        HumanBodyBones.RightToes
    };

    // Female Idle_Neutral arms sit inside the hips after the stance reset.
    private const float FemalePreviewArmAbductionDegrees = 12f;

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
        ClearFemalePreviewArms();
        StraightenPreviewFingers();
    }

    private void OnDestroy()
    {
        ClearPreviewFingerPose();
        ClearPreviewStancePose();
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
        ApplyPreviewIdlePose(currentSpawnedModel);
        ApplyPreviewStance();
        ClearFemalePreviewArms();
        StraightenPreviewFingers();
    }

    // Prefabs ship with Idle_Gun. Creation preview uses Idle_Neutral for the arms,
    // then restores bind-pose stance, torso, and finger rotations.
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

    // Idle_Neutral twists the hips and torso and crosses or lifts a foot. Bind
    // pose keeps both feet flat, level, and apart, with a straight upright torso.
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

    // Swing both upper arms outward so the straight hands clear the pelvis.
    private void ClearFemalePreviewArms()
    {
        if (currentSpawnedModel == null || IsMale())
            return;

        Animator animator = currentSpawnedModel.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        Transform leftUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform rightUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Vector3 axis = currentSpawnedModel.transform.forward;
        if (leftUpper != null)
            leftUpper.Rotate(axis, -FemalePreviewArmAbductionDegrees, Space.World);
        if (rightUpper != null)
            rightUpper.Rotate(axis, FemalePreviewArmAbductionDegrees, Space.World);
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

        SceneManager.LoadScene(gameSceneName);
    }
}
