using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Character creation filled in on the passport-office form: names, sex and appearance,
/// with a live model preview in the photo corner. Confirming starts a new game.
/// </summary>
public class PassportDeskCharacterCreation : MonoBehaviour
{
    [Header("Form")]
    [SerializeField] private TMP_InputField lastNameInputField;
    [SerializeField] private TMP_InputField firstNameInputField;
    [SerializeField] private Button maleSexButton;
    [SerializeField] private Button femaleSexButton;
    [SerializeField] private Button submitButton;
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private CanvasGroup formGroup;
    [SerializeField] private GameObject maleMark;
    [SerializeField] private GameObject femaleMark;
    [SerializeField] private TMP_Text variantLabel;

    [Header("Preview")]
    [SerializeField] private PlayerCharacterCatalog characterCatalog;
    [SerializeField] private Transform modelSpawnPoint;
    [SerializeField] private RuntimeAnimatorController previewIdleController;
    [SerializeField] private bool previewOnStart = true;

    [Header("Game Start")]
    [SerializeField] private string gameSceneName = "Home";
    [SerializeField] private CandidateCatalog candidateCatalog;
    [SerializeField] private MenuAudioController menuAudio;

    private int currentModelIndex;
    private GameObject currentSpawnedModel;
    private bool maleSelected = true;
    private bool submitted;
    private bool textFocusedLastFrame;
    private Transform[] previewFingerBones;
    private Quaternion[] previewFingerRestRotations;
    private Transform[] previewStanceBones;
    private Quaternion[] previewStanceRestRotations;
    private Vector3[] previewStanceRestPositions;
    private Transform[] previewArmBones;
    private Quaternion[] previewArmRestRotations;
    private Vector3[] previewArmRestPositions;

    /// <summary>Raised once the form is accepted and the transition to the game begins.</summary>
    public event Action Confirmed;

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
        if (maleSexButton != null)
            maleSexButton.onClick.AddListener(SelectMale);
        if (femaleSexButton != null)
            femaleSexButton.onClick.AddListener(SelectFemale);
        if (firstNameInputField != null)
            firstNameInputField.onValueChanged.AddListener(delegate { ValidateInputs(); });
        if (lastNameInputField != null)
            lastNameInputField.onValueChanged.AddListener(delegate { ValidateInputs(); });

        RefreshSexVisuals();
        ValidateInputs();
        if (previewOnStart)
            UpdateCharacterPreview();
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.tabKey.wasPressedThisFrame || firstNameInputField == null || lastNameInputField == null)
            return;

        if (lastNameInputField.isFocused)
            firstNameInputField.ActivateInputField();
        else if (firstNameInputField.isFocused)
            lastNameInputField.ActivateInputField();
    }

    private void LateUpdate()
    {
        textFocusedLastFrame = IsTextFocused();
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

    /// <summary>Resets the form to a blank application and shows the first model.</summary>
    public void Enter()
    {
        submitted = false;
        maleSelected = true;
        currentModelIndex = 0;
        if (lastNameInputField != null)
            lastNameInputField.text = string.Empty;
        if (firstNameInputField != null)
            firstNameInputField.text = string.Empty;

        SetFormActive(true);
        RefreshSexVisuals();
        ValidateInputs();
        UpdateCharacterPreview();
    }

    public void SetFormActive(bool active)
    {
        if (formGroup == null)
            return;

        formGroup.interactable = active;
        formGroup.blocksRaycasts = active;
    }

    /// <summary>Puts keyboard/gamepad navigation on the form without opening a text field.</summary>
    public void SelectFirst()
    {
        if (maleSexButton != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(maleSexButton.gameObject);
    }

    /// <summary>Leaves the active text field. Returns false when no field had focus.</summary>
    public bool TryBlurTextInput()
    {
        if (!IsTextFocused() && !textFocusedLastFrame)
            return false;

        if (lastNameInputField != null)
            lastNameInputField.DeactivateInputField();
        if (firstNameInputField != null)
            firstNameInputField.DeactivateInputField();
        if (EventSystem.current != null && !EventSystem.current.alreadySelecting)
            EventSystem.current.SetSelectedGameObject(null);

        textFocusedLastFrame = false;
        return true;
    }

    public void ClearPreview()
    {
        ClearPreviewFingerPose();
        ClearPreviewStancePose();
        ClearPreviewArmPose();
        if (currentSpawnedModel != null)
            Destroy(currentSpawnedModel);
        currentSpawnedModel = null;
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
            return;

        maleSelected = male;
        currentModelIndex = 0;
        RefreshSexVisuals();
        UpdateCharacterPreview();
    }

    private void RefreshSexVisuals()
    {
        ApplySexVisual(maleSexButton, maleMark, maleSelected, "Мужской");
        ApplySexVisual(femaleSexButton, femaleMark, !maleSelected, "Женский");
    }

    private static void ApplySexVisual(Button button, GameObject mark, bool selected, string label)
    {
        if (mark != null)
            mark.SetActive(selected);

        // Kit-styled buttons (legacy creation scene) show the choice by variant instead of a mark.
        var vs = button != null ? button.GetComponent<VsButton>() : null;
        if (vs != null)
            vs.SetVariant(selected ? VsButtonVariant.Primary : VsButtonVariant.Secondary, label);
    }

    private void ValidateInputs()
    {
        if (submitButton != null)
            submitButton.interactable = HasText(firstNameInputField) && HasText(lastNameInputField);
    }

    private static bool HasText(TMP_InputField field)
    {
        return field != null && !string.IsNullOrWhiteSpace(field.text);
    }

    private bool IsTextFocused()
    {
        return (lastNameInputField != null && lastNameInputField.isFocused)
            || (firstNameInputField != null && firstNameInputField.isFocused);
    }

    private bool IsMale()
    {
        return maleSelected;
    }

    private GameObject[] GetActivePrefabs()
    {
        return characterCatalog != null ? characterCatalog.GetPrefabs(maleSelected) : null;
    }

    public void NextModel()
    {
        StepModel(1);
    }

    public void PreviousModel()
    {
        StepModel(-1);
    }

    private void StepModel(int direction)
    {
        GameObject[] prefabs = GetActivePrefabs();
        if (prefabs == null || prefabs.Length <= 1)
            return;

        currentModelIndex = (currentModelIndex + direction + prefabs.Length) % prefabs.Length;
        UpdateCharacterPreview();
    }

    private void UpdateCharacterPreview()
    {
        ClearPreview();

        GameObject[] prefabs = GetActivePrefabs();
        int count = prefabs != null ? prefabs.Length : 0;
        if (currentModelIndex < 0 || currentModelIndex >= count)
            currentModelIndex = 0;
        if (variantLabel != null)
            variantLabel.text = count > 0 ? (currentModelIndex + 1) + " / " + count : "—";
        if (count == 0 || prefabs[currentModelIndex] == null || modelSpawnPoint == null)
            return;

        currentSpawnedModel = Instantiate(prefabs[currentModelIndex], modelSpawnPoint.position, modelSpawnPoint.rotation);
        currentSpawnedModel.transform.SetParent(modelSpawnPoint);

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
        if (submitted || !HasText(firstNameInputField) || !HasText(lastNameInputField))
            return;

        GameObject[] prefabs = GetActivePrefabs();
        GameObject chosenPrefab = prefabs != null && currentModelIndex < prefabs.Length
            ? prefabs[currentModelIndex]
            : null;
        if (chosenPrefab == null)
        {
            Debug.LogError("PassportDeskCharacterCreation: no prefab available for the selected model.", this);
            return;
        }

        submitted = true;
        TryBlurTextInput();
        Confirmed?.Invoke();

        if (menuAudio != null)
        {
            menuAudio.Play(MenuSound.Shutter);
            menuAudio.Play(MenuSound.Flash);
        }

        string firstName = firstNameInputField.text.Trim();
        string lastName = lastNameInputField.text.Trim();
        string sex = maleSelected ? "M" : "F";
        int modelIndex = currentModelIndex;
        SceneFlashOverlay.Run(() => StartNewGame(firstName, lastName, sex, modelIndex, chosenPrefab), gameSceneName);
    }

    // Runs under the white flash, right before the game scene loads.
    private void StartNewGame(string firstName, string lastName, string sex, int modelIndex, GameObject prefab)
    {
        CapturePassportPhoto(prefab);

        PlayerData player = PlayerData.EnsureExists();
        player.SetCharacterData(firstName, lastName, sex, modelIndex, null);
        player.ResetElectionState();

        if (ElectionSession.Instance == null)
            new GameObject("ElectionSession").AddComponent<ElectionSession>();

        if (candidateCatalog != null)
            ElectionSession.Instance.BeginNewGame(candidateCatalog);
        else
            Debug.LogError("PassportDeskCharacterCreation: candidateCatalog is not assigned.", this);

        // A persistent guide can survive returning to the main menu; start a fresh quest run.
        QuestGuideManager.ResetProgressForNewGame();
    }

    // Single place to swap the studio capture for a shot from the photo corner camera.
    private void CapturePassportPhoto(GameObject prefab)
    {
        ProfilePhotoSession session = ProfilePhotoSession.Ensure();
        session.SetIdleController(previewIdleController);
        session.CapturePlayer(prefab);
    }
}