using UnityEngine;

public class PlayerData : MonoBehaviour
{
    public static PlayerData Instance;

    [Header("Player Personal Data")]
    public string firstName = "JOHN";
    public string lastName = "CITIZEN";
    public string sex = "M";
    public string dateOfBirth = "12.05.1985";
    public string placeOfBirth = "MINSK";

    [Header("Character Customization")]
    public int selectedModelIndex = 0;
    public Sprite selectedPortrait;

    [Header("Passport Unique Data (Persistent)")]
    public string passportNumber;
    public string idNumber;
    public string issueDate;
    public string expiryDate;
    private bool isPassportGenerated = false;

    public const string Nationality = "REPUBLIC OF BELARUS";
    public const string Authority = "MINISTRY OF INTERNAL AFFAIRS";
    public const string DocumentType = "P";
    public const string IssuingState = "BLR";

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public static PlayerData EnsureExists()
    {
        if (Instance != null)
            return Instance;

        var existing = FindAnyObjectByType<PlayerData>();
        if (existing != null)
            return existing;

        var go = new GameObject("PlayerData");
        return go.AddComponent<PlayerData>();
    }

    public void SetCharacterData(string fName, string lName, string selectedSex, int modelIndex, Sprite portrait)
    {
        firstName = string.IsNullOrWhiteSpace(fName) ? "JOHN" : fName.Trim();
        lastName = string.IsNullOrWhiteSpace(lName) ? "CITIZEN" : lName.Trim();
        sex = string.IsNullOrWhiteSpace(selectedSex) ? "M" : selectedSex.Trim();
        selectedModelIndex = modelIndex;
        selectedPortrait = portrait;
        isPassportGenerated = false;
    }

    public void GeneratePassportDataIfNeeded()
    {
        if (isPassportGenerated)
            return;

        dateOfBirth = PassportGenerator.GenerateDateOfBirth();
        placeOfBirth = PassportGenerator.GeneratePlaceOfBirth();
        passportNumber = PassportGenerator.GeneratePassportNumber();
        idNumber = PassportGenerator.GenerateIdNumber();
        PassportGenerator.GenerateDates(dateOfBirth, out issueDate, out expiryDate);

        isPassportGenerated = true;
    }

    public Sprite ResolvePortrait()
    {
        if (ProfilePhotoSession.Instance != null && ProfilePhotoSession.Instance.PlayerSprite != null)
            return ProfilePhotoSession.Instance.PlayerSprite;
        return selectedPortrait;
    }

    public string BuildMrz()
    {
        GeneratePassportDataIfNeeded();
        return PassportMrz.Build(lastName, firstName, passportNumber, dateOfBirth, sex, expiryDate, idNumber);
    }

    [Header("Election Session Data")]
    [Tooltip("Id of the candidate the player voted for. Empty when the vote has not been cast yet.")]
    public string votedCandidateId = string.Empty;
    public bool isBallotCast = false;    // Опущен ли бюллетень в урну

    public bool HasVotedOnBallot => !string.IsNullOrEmpty(votedCandidateId);

    public void SetVotedCandidate(string candidateId)
    {
        votedCandidateId = candidateId ?? string.Empty;
    }

    public void ResetElectionState()
    {
        votedCandidateId = string.Empty;
        isBallotCast = false;
    }
}
