using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Fills the world-space ballot with the candidates of the current election.
/// Takes the random selection made by <see cref="ElectionSession"/> (same candidates as the
/// phone feed and stands) and falls back to a local random draw from <see cref="fallbackCatalog"/>
/// when the session is not available.
/// </summary>
[DisallowMultipleComponent]
public class BallotFiller : MonoBehaviour
{
    [Header("Ballot Layout")]
    [Tooltip("Container with VerticalLayoutGroup (the Panel under the world-space Canvas). " +
             "When empty, the first VerticalLayoutGroup on this object or its children is used.")]
    [SerializeField] private Transform slotsRoot;

    [Tooltip("BallotSlot prefab with a BallotSlotView component.")]
    [SerializeField] private BallotSlotView slotPrefab;

    [Header("Data")]
    [Tooltip("Optional catalog used only when no ElectionSession selection exists.")]
    [SerializeField] private CandidateCatalog fallbackCatalog;

    [Header("Behaviour")]
    [SerializeField] private bool fillOnStart = true;

    private readonly List<BallotSlotView> _spawnedSlots = new List<BallotSlotView>();
    private bool _hasFilled;

    /// <summary>Rows currently spawned on this ballot (newest selection after <see cref="Fill"/>).</summary>
    public IReadOnlyList<BallotSlotView> SpawnedSlots => _spawnedSlots;

    private void Awake()
    {
        if (slotsRoot != null)
            return;

        VerticalLayoutGroup layout = GetComponent<VerticalLayoutGroup>();
        if (layout == null)
            layout = GetComponentInChildren<VerticalLayoutGroup>(true);
        if (layout != null)
            slotsRoot = layout.transform;
    }

    private void Start()
    {
        // A caller (e.g. BallotBoothInteractable) may have filled the ballot right after Instantiate.
        if (fillOnStart && !_hasFilled)
            Fill();
    }

    /// <summary>
    /// Rebuilds the ballot rows from the current candidate selection.
    /// </summary>
    public void Fill()
    {
        _hasFilled = true;

        if (slotsRoot == null)
        {
            Debug.LogError("[BallotFiller] Slots root (VerticalLayoutGroup) is not assigned.", this);
            return;
        }

        if (slotPrefab == null)
        {
            Debug.LogError("[BallotFiller] Slot prefab (BallotSlot with BallotSlotView) is not assigned.", this);
            return;
        }

        IReadOnlyList<CandidateData> candidates = ResolveCandidates();
        ClearSlots();

        if (candidates == null || candidates.Count == 0)
        {
            Debug.LogWarning("[BallotFiller] No candidates available to fill the ballot.", this);
            return;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            CandidateData candidate = candidates[i];
            if (candidate == null)
                continue;

            BallotSlotView slot = Instantiate(slotPrefab, slotsRoot);
            slot.gameObject.name = $"BallotSlot_{i + 1}_{candidate.Id}";
            slot.Bind(candidate);
            _spawnedSlots.Add(slot);
        }
    }

    /// <summary>
    /// Removes previously spawned rows and any authoring BallotSlot template left under the layout group.
    /// </summary>
    public void ClearSlots()
    {
        for (int i = 0; i < _spawnedSlots.Count; i++)
        {
            if (_spawnedSlots[i] != null)
                DestroyObject(_spawnedSlots[i].gameObject);
        }
        _spawnedSlots.Clear();

        if (slotsRoot == null)
            return;

        for (int i = slotsRoot.childCount - 1; i >= 0; i--)
        {
            Transform child = slotsRoot.GetChild(i);
            if (child.GetComponent<BallotSlotView>() != null || child.name.StartsWith("BallotSlot"))
                DestroyObject(child.gameObject);
        }
    }

    /// <summary>
    /// Marks the spawned row of the given candidate as checked and unchecks every other row.
    /// Safe to call after <see cref="Fill"/> (also from the overlay UI for the placed world ballot).
    /// </summary>
    public void ApplyVotedCandidate(string candidateId)
    {
        bool hasWinner = !string.IsNullOrEmpty(candidateId);

        for (int i = 0; i < _spawnedSlots.Count; i++)
        {
            BallotSlotView slot = _spawnedSlots[i];
            if (slot != null)
                slot.SetChecked(hasWinner && slot.CandidateId == candidateId);
        }
    }

    private IReadOnlyList<CandidateData> ResolveCandidates()
    {
        if (ElectionSession.Instance != null)
        {
            ElectionSession.Instance.EnsureSelection();
            if (ElectionSession.Instance.HasSelection)
                return ElectionSession.Instance.SelectedCandidates;
        }

        if (fallbackCatalog != null)
            return DrawFromCatalog(fallbackCatalog);

        return null;
    }

    private static IReadOnlyList<CandidateData> DrawFromCatalog(CandidateCatalog catalog)
    {
        IReadOnlyList<CandidateData> pool = catalog.Candidates;
        if (pool == null || pool.Count == 0)
            return null;

        int count = Mathf.Clamp(catalog.CandidatesPerGame, 0, pool.Count);
        return CandidateSelector.Select(pool, count, new System.Random());
    }

    private static void DestroyObject(GameObject go)
    {
        if (go == null)
            return;

        // Deactivate immediately so the layout group ignores the row until Destroy runs at end of frame.
        go.SetActive(false);
        Destroy(go);
    }
}
