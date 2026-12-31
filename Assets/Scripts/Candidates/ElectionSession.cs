using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public class ElectionSession : MonoBehaviour
{
    public static ElectionSession Instance { get; private set; }

    private static readonly StringComparer RussianNameComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("ru-RU"), true);

    [SerializeField] private CandidateCatalog defaultCatalog;

    private readonly List<CandidateData> _selected = new List<CandidateData>();

    public IReadOnlyList<CandidateData> SelectedCandidates => _selected;
    public bool HasSelection => _selected.Count > 0;
    public event Action SelectionChanged;

    /// <summary>Raised by <see cref="BeginNewGame"/>; static so listeners outside this assembly can reset run state.</summary>
    public static event Action NewGameStarted;

    /// <summary>Result of the submitted ballot, or null if the player has not voted yet.</summary>
    public BallotResult BallotResult { get; private set; }
    public bool HasBallotResult => BallotResult != null;
    public event Action BallotResultChanged;

    /// <summary>True after the player has dropped the ballot into the ballot box (urn).</summary>
    public bool IsBallotCastInUrn { get; private set; }

    /// <summary>True after the guard at the prize table has handed out the player's pryanik.</summary>
    public bool IsPryanikRewardClaimed { get; private set; }

    /// <summary>Number of squares on the ballot: every selected candidate plus "against all".</summary>
    public int BallotSquareCount => _selected.Count + 1;

    /// <summary>Index of the "against all" square on the ballot.</summary>
    public int AgainstAllIndex => _selected.Count;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void BeginNewGame(CandidateCatalog catalog, int? seed = null)
    {
        if (catalog == null)
            throw new ArgumentNullException(nameof(catalog));
        if (catalog.Candidates == null || catalog.Candidates.Count == 0)
            throw new ArgumentException("Catalog has no candidates.", nameof(catalog));

        int count = catalog.CandidatesPerGame;
        var rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
        var picked = CandidateSelector.Select(catalog.Candidates, count, rng);

        // Same alphabetical order (by surname) in the phone feed, on the stands and on the ballot.
        picked.Sort(CompareByName);

        ClearBallotResult();
        IsBallotCastInUrn = false;
        IsPryanikRewardClaimed = false;

        _selected.Clear();
        _selected.AddRange(picked);

        // Runtime photos are captured synchronously by ProfilePhotoSession before the UI refreshes.
        CandidatePortraitProvider.RequestCapture(_selected);
        SelectionChanged?.Invoke();
        NewGameStarted?.Invoke();
    }

    /// <summary>
    /// Ensures a session exists (e.g. SampleScene sandbox without character creation).
    /// Uses defaultCatalog if BeginNewGame was never called.
    /// </summary>
    public void EnsureSelection()
    {
        if (HasSelection)
            return;
        if (defaultCatalog == null)
        {
            Debug.LogWarning("ElectionSession: no selection and no defaultCatalog assigned.");
            return;
        }

        BeginNewGame(defaultCatalog);
    }

    private static int CompareByName(CandidateData a, CandidateData b)
    {
        if (ReferenceEquals(a, b))
            return 0;
        if (a == null)
            return 1;
        if (b == null)
            return -1;

        string aLast = SortLastName(a);
        string bLast = SortLastName(b);
        int cmp = RussianNameComparer.Compare(aLast, bLast);
        if (cmp != 0)
            return cmp;

        cmp = RussianNameComparer.Compare(a.FirstName, b.FirstName);
        if (cmp != 0)
            return cmp;

        cmp = RussianNameComparer.Compare(a.Patronymic, b.Patronymic);
        if (cmp != 0)
            return cmp;

        return string.CompareOrdinal(a.Id, b.Id);
    }

    private static string SortLastName(CandidateData c)
    {
        return !string.IsNullOrEmpty(c.LastName) ? c.LastName : c.DisplayName;
    }

    /// <summary>
    /// Stores the ballot result. <paramref name="checkedIndices"/> holds the marked squares:
    /// 0..SelectedCandidates.Count-1 are candidates, SelectedCandidates.Count is "against all".
    /// Duplicate and out-of-range indices are ignored.
    /// </summary>
    public BallotResult SubmitBallot(IReadOnlyCollection<int> checkedIndices)
    {
        if (!HasSelection)
            EnsureSelection();

        var marks = new List<int>();
        if (checkedIndices != null)
        {
            foreach (int index in checkedIndices)
            {
                if (index < 0 || index > AgainstAllIndex)
                    continue;
                if (!marks.Contains(index))
                    marks.Add(index);
            }
        }

        BallotSubmissionStatus status;
        int selectedIndex = -1;
        CandidateData selectedCandidate = null;

        if (marks.Count == 0)
        {
            status = BallotSubmissionStatus.InvalidEmpty;
        }
        else if (marks.Count > 1)
        {
            status = BallotSubmissionStatus.InvalidMultipleMarks;
        }
        else if (marks[0] == AgainstAllIndex)
        {
            status = BallotSubmissionStatus.ValidAgainstAll;
        }
        else
        {
            status = BallotSubmissionStatus.ValidCandidate;
            selectedIndex = marks[0];
            selectedCandidate = _selected[selectedIndex];
        }

        BallotResult = new BallotResult(status, marks, selectedIndex, selectedCandidate);
        BallotResultChanged?.Invoke();
        return BallotResult;
    }

    /// <summary>
    /// Records that the ballot was dropped into the ballot box. A ballot dropped without being
    /// filled in the booth (no submitted result yet) is recorded as an empty ballot (InvalidEmpty).
    /// </summary>
    public void MarkBallotCastInUrn()
    {
        if (!HasBallotResult)
            SubmitBallot(Array.Empty<int>());

        IsBallotCastInUrn = true;
        BallotResultChanged?.Invoke();

        Debug.Log($"ElectionSession: ballot cast into the ballot box. Result status: {BallotResult.Status}.");
    }

    /// <summary>Records that the guard has handed out the player's pryanik for voting.</summary>
    public void MarkPryanikRewardClaimed()
    {
        if (IsPryanikRewardClaimed)
            return;

        IsPryanikRewardClaimed = true;
        BallotResultChanged?.Invoke();

    }

    public void ClearBallotResult()
    {
        if (BallotResult == null && !IsBallotCastInUrn && !IsPryanikRewardClaimed)
            return;
        BallotResult = null;
        IsBallotCastInUrn = false;
        IsPryanikRewardClaimed = false;
        BallotResultChanged?.Invoke();
    }

#if UNITY_EDITOR
    public void EditorSetDefaultCatalog(CandidateCatalog catalog)
    {
        defaultCatalog = catalog;
    }
#endif
}
