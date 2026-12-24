using System.Globalization;
using System.Text;
using UnityEngine;

[CreateAssetMenu(fileName = "Candidate", menuName = "Voting Sim/Candidate Data")]
public class CandidateData : ScriptableObject
{
    /// <summary>Hard limit for <see cref="BallotBio"/> so the text fits into 2-3 lines on the ballot sheet.</summary>
    public const int MaxBallotBioLength = 180;

    private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");

    [Header("Identity")]
    [SerializeField] private string id;

    [Header("Full Name")]
    [SerializeField] private string lastName;
    [SerializeField] private string firstName;
    [SerializeField] private string patronymic;
    [HideInInspector]
    [SerializeField] private string displayName;

    [Header("Ballot (dry biography)")]
    [TextArea(2, 4)]
    [SerializeField] private string ballotBio;

    [Header("Phone Feed (campaign)")]
    [SerializeField] private string feedHeadline;
    [TextArea(3, 10)]
    [SerializeField] private string feedDescription;

    [Header("Visuals")]
    [Tooltip("3D character prefab used to capture the runtime candidate photo.")]
    [SerializeField] private GameObject modelPrefab;
    [Tooltip("Fallback portrait used when no runtime photo is available.")]
    [SerializeField] private Sprite portrait;

    [HideInInspector]
    [TextArea(3, 12)]
    [SerializeField] private string biography;

    public string Id => id;

    public string LastName => Clean(lastName);
    public string FirstName => Clean(firstName);
    public string Patronymic => Clean(patronymic);

    private bool HasSplitName => LastName.Length > 0 || FirstName.Length > 0;

    /// <summary>"Имя Фамилия"; falls back to the legacy displayName when the split name is empty.</summary>
    public string DisplayName => HasSplitName ? JoinName(FirstName, LastName) : Clean(displayName);

    /// <summary>"Фамилия Имя Отчество" (parts that are empty are skipped).</summary>
    public string FullName => HasSplitName
        ? JoinName(LastName, FirstName, Patronymic)
        : Clean(displayName);

    /// <summary>"ФАМИЛИЯ Имя Отчество", as printed on a Belarusian ballot.</summary>
    public string BallotDisplayName
    {
        get
        {
            if (!HasSplitName)
                return Clean(displayName).ToUpper(RussianCulture);
            return JoinName(LastName.ToUpper(RussianCulture), FirstName, Patronymic);
        }
    }

    /// <summary>Dry, neutral biography for the ballot. Falls back to the legacy biography.</summary>
    public string BallotBio => !string.IsNullOrWhiteSpace(ballotBio) ? ballotBio : Clean(biography);

    /// <summary>Campaign headline for the phone feed (may be empty).</summary>
    public string FeedHeadline => Clean(feedHeadline);

    /// <summary>Detailed campaign text for the phone feed. Falls back to the legacy biography.</summary>
    public string FeedDescription => !string.IsNullOrWhiteSpace(feedDescription) ? feedDescription : Clean(biography);

    /// <summary>Legacy accessor kept for existing scripts.</summary>
    public string Biography => !string.IsNullOrWhiteSpace(feedDescription)
        ? feedDescription
        : (!string.IsNullOrWhiteSpace(ballotBio) ? ballotBio : biography);

    public GameObject ModelPrefab => modelPrefab;
    public Sprite Portrait => portrait;

    /// <summary>Collapses line breaks / repeated spaces and trims the text to <see cref="MaxBallotBioLength"/>.</summary>
    public static string NormalizeBallotBio(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length);
        bool pendingSpace = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = sb.Length > 0;
                continue;
            }

            if (pendingSpace)
                sb.Append(' ');
            pendingSpace = false;
            sb.Append(c);
        }

        if (sb.Length > MaxBallotBioLength)
            sb.Length = MaxBallotBioLength;

        return sb.ToString().TrimEnd();
    }

    private void OnValidate()
    {
        if (!string.IsNullOrEmpty(ballotBio))
            ballotBio = NormalizeBallotBio(ballotBio);
    }

    private static string Clean(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
    }

    private static string JoinName(params string[] parts)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < parts.Length; i++)
        {
            if (string.IsNullOrEmpty(parts[i]))
                continue;
            if (sb.Length > 0)
                sb.Append(' ');
            sb.Append(parts[i]);
        }
        return sb.ToString();
    }

#if UNITY_EDITOR
    public void EditorSetStub(string newId, string newDisplayName, Sprite newPortrait, string newBiography)
    {
        id = newId;
        displayName = newDisplayName;
        portrait = newPortrait;
        biography = newBiography;
    }

    public void EditorSetDetails(
        string newLastName,
        string newFirstName,
        string newPatronymic,
        string newBallotBio,
        string newFeedHeadline,
        string newFeedDescription,
        GameObject newModelPrefab)
    {
        lastName = newLastName;
        firstName = newFirstName;
        patronymic = newPatronymic;
        ballotBio = NormalizeBallotBio(newBallotBio);
        feedHeadline = newFeedHeadline;
        feedDescription = newFeedDescription;
        modelPrefab = newModelPrefab;
    }
#endif
}
