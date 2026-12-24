using System.Collections.Generic;

public enum BallotSubmissionStatus
{
    /// <summary>No ballot has been submitted yet.</summary>
    None,
    /// <summary>Exactly one candidate is marked.</summary>
    ValidCandidate,
    /// <summary>Only "Супраць усіх" is marked.</summary>
    ValidAgainstAll,
    /// <summary>No square is marked.</summary>
    InvalidEmpty,
    /// <summary>More than one square is marked.</summary>
    InvalidMultipleMarks
}

/// <summary>
/// Snapshot of the submitted ballot. Indices refer to <see cref="ElectionSession.SelectedCandidates"/>;
/// index SelectedCandidates.Count is the "against all" square.
/// </summary>
public sealed class BallotResult
{
    private readonly int[] _checkedIndices;

    public BallotSubmissionStatus Status { get; }
    public IReadOnlyList<int> CheckedIndices => _checkedIndices;

    /// <summary>Index of the chosen candidate, or -1 unless <see cref="Status"/> is ValidCandidate.</summary>
    public int SelectedCandidateIndex { get; }

    /// <summary>Chosen candidate, or null unless <see cref="Status"/> is ValidCandidate.</summary>
    public CandidateData SelectedCandidate { get; }

    public bool IsValid => Status == BallotSubmissionStatus.ValidCandidate
                           || Status == BallotSubmissionStatus.ValidAgainstAll;

    public BallotResult(
        BallotSubmissionStatus status,
        IReadOnlyCollection<int> checkedIndices,
        int selectedCandidateIndex,
        CandidateData selectedCandidate)
    {
        Status = status;
        if (checkedIndices == null)
        {
            _checkedIndices = new int[0];
        }
        else
        {
            _checkedIndices = new int[checkedIndices.Count];
            int i = 0;
            foreach (int index in checkedIndices)
                _checkedIndices[i++] = index;
        }
        System.Array.Sort(_checkedIndices);
        SelectedCandidateIndex = selectedCandidateIndex;
        SelectedCandidate = selectedCandidate;
    }
}
