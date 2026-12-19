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

    [Header("Election")]
    [SerializeField] private CandidateCatalog candidateCatalog;

    private int currentModelIndex = 0;
    private GameObject currentSpawnedModel;
    private bool maleSelected = true;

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

        SceneManager.LoadScene(gameSceneName);
    }
}
