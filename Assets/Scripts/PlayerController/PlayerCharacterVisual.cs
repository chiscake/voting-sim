using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Spawns the character chosen on the creation screen onto the gameplay player.
/// The body stays visible in first person; head, hair, and eye meshes are
/// shadows-only so the gameplay camera never draws them, including when the
/// wall-clip handler pulls the camera out of the head.
/// </summary>
[DefaultExecutionOrder(100)]
public class PlayerCharacterVisual : MonoBehaviour
{
    [Header("Chosen Models")]
    [SerializeField] private PlayerCharacterCatalog characterCatalog;
    [Tooltip("Fallback used when the catalog is missing or has no model for the chosen sex.")]
    [SerializeField] private GameObject malePrefab;
    [SerializeField] private GameObject femalePrefab;

    [Header("Visibility")]
    [Tooltip("When on, the chosen body is shown. Head meshes stay hidden from the gameplay camera.")]
    [SerializeField] private bool showCharacterModel = true;

    [Header("Camera Alignment")]
    [Tooltip("Rest offset from the player root so the neck sits behind the eye camera.")]
    [SerializeField] private Vector3 bodyLocalOffset = new Vector3(0f, 0f, -0.08f);
    [Tooltip("Additional backward Z offset while sprinting so the forward-leaning neck stays behind the eye camera.")]
    [SerializeField] private float runExtraBackOffset = -0.10f;
    [Tooltip("Uniform local scale applied to the spawned character model so height matches ~1.72 m without scaling the Player root.")]
    [SerializeField] private float modelScale = 0.93f;

    private GameObject spawnedModel;
    private Camera gameplayCamera;
    private Vector3 restCameraLocal;
    private bool restCaptured;
    private PlayerLocomotionAnimationHandler locomotionAnimationHandler;
    private readonly List<Renderer> headRenderers = new List<Renderer>();

    /// <summary>
    /// When true, the model stays at <see cref="bodyLocalOffset"/> on the player root and ignores the
    /// camera's local offset (scripted cameras that move away from the head).
    /// </summary>
    public bool PinModelToRoot { get; set; }

    public bool ShowCharacterModel
    {
        get { return showCharacterModel; }
        set
        {
            showCharacterModel = value;
            ApplyVisibility();
        }
    }

    public GameObject SpawnedModel => spawnedModel;

    private void Start()
    {
        CacheCamera();
        SpawnChosenModel();
        InitializeLocomotionAnimations();
        ApplyVisibility();
    }

    private void Update()
    {
        locomotionAnimationHandler?.Update();
    }

    private void OnValidate()
    {
        if (Application.isPlaying)
        {
            ApplyVisibility();
            if (spawnedModel != null && spawnedModel.transform.parent == transform)
                spawnedModel.transform.localScale = Vector3.one * Mathf.Max(0.1f, modelScale);
        }
    }

    private void LateUpdate()
    {
        SyncModelToCamera();
    }

    public void SetShowCharacterModel(bool visible)
    {
        ShowCharacterModel = visible;
    }

    /// <summary>
    /// Shows or hides the head/hair/face renderers that are normally kept out of the first-person
    /// camera. Scripted third-person cameras need them visible so the character is not headless.
    /// </summary>
    public void SetHeadVisible(bool visible)
    {
        ShadowCastingMode mode = visible ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
        for (int i = 0; i < headRenderers.Count; i++)
        {
            Renderer headRenderer = headRenderers[i];
            if (headRenderer != null)
                headRenderer.shadowCastingMode = mode;
        }
    }

    private void SpawnChosenModel()
    {
        if (spawnedModel != null)
            return;

        GameObject prefab = ResolveChosenPrefab();
        if (prefab == null)
        {
            Debug.LogWarning("PlayerCharacterVisual: no character prefab assigned for the chosen sex.");
            return;
        }

        spawnedModel = Instantiate(prefab, transform);
        spawnedModel.name = prefab.name;
        spawnedModel.transform.localPosition = bodyLocalOffset;
        spawnedModel.transform.localRotation = Quaternion.identity;
        spawnedModel.transform.localScale = Vector3.one * Mathf.Max(0.1f, modelScale);
        DisableModelColliders(spawnedModel);
        HideHeadFromGameplayCamera(spawnedModel);
        // Sit IK moves the feet far from the bind pose. Stale skinned bounds then
        // cull the shoes as soon as the seated camera turns away and back.
        KeepSkinnedBoundsCurrent(spawnedModel);
    }

    private void InitializeLocomotionAnimations()
    {
        if (spawnedModel == null)
            return;

        PlayerController player = GetComponent<PlayerController>();
        if (player == null)
        {
            Debug.LogWarning("PlayerCharacterVisual: PlayerController is required for locomotion animations.");
            return;
        }

        Animator animator = spawnedModel.GetComponentInChildren<Animator>(true);
        if (animator == null)
        {
            Debug.LogWarning("PlayerCharacterVisual: no Animator found on the spawned character model.");
            return;
        }

        locomotionAnimationHandler = new PlayerLocomotionAnimationHandler(player, animator);
    }

    private GameObject ResolveChosenPrefab()
    {
        string sex = PlayerData.Instance != null ? PlayerData.Instance.sex : "M";
        bool female = !string.IsNullOrEmpty(sex) && sex.Trim().ToUpperInvariant().StartsWith("F");
        int modelIndex = PlayerData.Instance != null ? PlayerData.Instance.selectedModelIndex : 0;

        if (characterCatalog != null)
        {
            GameObject catalogPrefab = characterCatalog.GetPrefab(!female, modelIndex);
            if (catalogPrefab != null)
                return catalogPrefab;
        }

        return female ? femalePrefab : malePrefab;
    }

    private void ApplyVisibility()
    {
        if (spawnedModel != null)
            spawnedModel.SetActive(showCharacterModel);
    }

    private void CacheCamera()
    {
        if (gameplayCamera != null)
            return;

        gameplayCamera = GetComponentInChildren<Camera>();
        if (gameplayCamera != null && !restCaptured)
        {
            restCameraLocal = gameplayCamera.transform.localPosition;
            restCaptured = true;
        }
    }

    /// <summary>
    /// Keep the body under the eye after look, head-bob, and the wall-clip camera shift.
    /// Yaw already follows the player root; pitch stays on the camera.
    /// </summary>
    private void SyncModelToCamera()
    {
        if (!showCharacterModel || spawnedModel == null)
            return;

        // Sitting reparents the body onto the seat. Leave that pose alone.
        if (spawnedModel.transform.parent != transform)
            return;

        CacheCamera();
        if (gameplayCamera == null || !restCaptured)
            return;

        if (PinModelToRoot)
        {
            spawnedModel.transform.localPosition = bodyLocalOffset;
            spawnedModel.transform.localRotation = Quaternion.identity;
            return;
        }

        Vector3 camLocal = gameplayCamera.transform.localPosition;
        float runWeight = locomotionAnimationHandler != null ? locomotionAnimationHandler.RunBlendWeight : 0f;
        spawnedModel.transform.localPosition = new Vector3(
            bodyLocalOffset.x + camLocal.x - restCameraLocal.x,
            bodyLocalOffset.y,
            bodyLocalOffset.z + runExtraBackOffset * runWeight + camLocal.z - restCameraLocal.z);
        spawnedModel.transform.localRotation = Quaternion.identity;
    }

    private void HideHeadFromGameplayCamera(GameObject model)
    {
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        headRenderers.Clear();
        int hidden = 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !IsHeadVisual(renderer.gameObject.name))
                continue;

            renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            headRenderers.Add(renderer);
            hidden++;
        }

        if (hidden == 0)
            Debug.LogWarning("PlayerCharacterVisual: no head renderers found to hide on " + model.name);
    }

    private static bool IsHeadVisual(string objectName)
    {
        if (string.IsNullOrEmpty(objectName))
            return false;

        if (objectName.IndexOf("Head", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        if (objectName.StartsWith("Hair", System.StringComparison.OrdinalIgnoreCase))
            return true;
        if (objectName.StartsWith("Eye", System.StringComparison.OrdinalIgnoreCase))
            return true;
        if (objectName.StartsWith("Eyebrow", System.StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static void DisableModelColliders(GameObject model)
    {
        Collider[] colliders = model.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
                colliders[i].enabled = false;
        }
    }

    private static void KeepSkinnedBoundsCurrent(GameObject model)
    {
        SkinnedMeshRenderer[] skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skins.Length; i++)
        {
            if (skins[i] != null)
                skins[i].updateWhenOffscreen = true;
        }
    }
}
