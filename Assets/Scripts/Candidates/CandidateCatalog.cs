using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "CandidateCatalog", menuName = "Voting Sim/Candidate Catalog")]
public class CandidateCatalog : ScriptableObject
{
    [SerializeField] private CandidateData[] candidates;
    [SerializeField] private int candidatesPerGame = 5;

    public IReadOnlyList<CandidateData> Candidates => candidates;
    public int CandidatesPerGame => candidatesPerGame;

#if UNITY_EDITOR
    public void EditorSetStub(CandidateData[] newCandidates, int newCandidatesPerGame)
    {
        candidates = newCandidates;
        candidatesPerGame = newCandidatesPerGame;
    }
#endif
}
