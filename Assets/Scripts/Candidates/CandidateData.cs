using UnityEngine;

[CreateAssetMenu(fileName = "Candidate", menuName = "Voting Sim/Candidate Data")]
public class CandidateData : ScriptableObject
{
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [SerializeField] private Sprite portrait;
    [TextArea(3, 12)]
    [SerializeField] private string biography;

    public string Id => id;
    public string DisplayName => displayName;
    public Sprite Portrait => portrait;
    public string Biography => biography;

#if UNITY_EDITOR
    public void EditorSetStub(string newId, string newDisplayName, Sprite newPortrait, string newBiography)
    {
        id = newId;
        displayName = newDisplayName;
        portrait = newPortrait;
        biography = newBiography;
    }
#endif
}
