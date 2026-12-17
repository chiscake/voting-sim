using System;
using System.Collections.Generic;
using UnityEngine;

public class ElectionSession : MonoBehaviour
{
    public static ElectionSession Instance { get; private set; }

    [SerializeField] private CandidateCatalog defaultCatalog;

    private readonly List<CandidateData> _selected = new List<CandidateData>();

    public IReadOnlyList<CandidateData> SelectedCandidates => _selected;
    public bool HasSelection => _selected.Count > 0;
    public event Action SelectionChanged;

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

        _selected.Clear();
        _selected.AddRange(picked);
        SelectionChanged?.Invoke();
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

#if UNITY_EDITOR
    public void EditorSetDefaultCatalog(CandidateCatalog catalog)
    {
        defaultCatalog = catalog;
    }
#endif
}
