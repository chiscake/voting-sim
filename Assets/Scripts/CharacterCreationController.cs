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
    [SerializeField] private TMP_Dropdown sexDropdown;           // 0 - Male (M), 1 - Female (F)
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

    private void Start()
    {
        ConfigureSexDropdown();
        CacheNavButtons();

        if (sexDropdown != null)
        {
            sexDropdown.onValueChanged.AddListener(delegate { OnSexChanged(); });
        }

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

    private void ConfigureSexDropdown()
    {
        if (sexDropdown == null)
            return;

        sexDropdown.ClearOptions();
        sexDropdown.AddOptions(new List<string> { "Мужской", "Женский" });
        sexDropdown.value = Mathf.Clamp(sexDropdown.value, 0, 1);
        sexDropdown.RefreshShownValue();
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

    private void OnSexChanged()
    {
        currentModelIndex = 0;
        UpdateCharacterPreview();
        RefreshCarouselNav();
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
        if (sexDropdown == null) return true;
        return sexDropdown.value == 0;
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
