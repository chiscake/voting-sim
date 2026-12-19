using UnityEngine;

/// <summary>
/// Spawns the character chosen on the creation screen onto the gameplay player.
/// Visibility defaults to off so the first-person camera stays unchanged.
/// </summary>
public class PlayerCharacterVisual : MonoBehaviour
{
    [Header("Chosen Models")]
    [SerializeField] private GameObject malePrefab;
    [SerializeField] private GameObject femalePrefab;

    [Header("Visibility")]
    [Tooltip("When off, the chosen model stays hidden and the first-person camera is unchanged.")]
    [SerializeField] private bool showCharacterModel = false;

    private GameObject spawnedModel;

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
        SpawnChosenModel();
        ApplyVisibility();
    }

    private void OnValidate()
    {
        if (Application.isPlaying)
            ApplyVisibility();
    }

    public void SetShowCharacterModel(bool visible)
    {
        ShowCharacterModel = visible;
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
        spawnedModel.transform.localPosition = Vector3.zero;
        spawnedModel.transform.localRotation = Quaternion.identity;
        spawnedModel.transform.localScale = Vector3.one;
        DisableModelColliders(spawnedModel);
    }

    private GameObject ResolveChosenPrefab()
    {
        string sex = PlayerData.Instance != null ? PlayerData.Instance.sex : "M";
        bool female = !string.IsNullOrEmpty(sex) && sex.Trim().ToUpperInvariant().StartsWith("F");
        return female ? femalePrefab : malePrefab;
    }

    private void ApplyVisibility()
    {
        if (spawnedModel != null)
            spawnedModel.SetActive(showCharacterModel);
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
}
