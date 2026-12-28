using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Fills the five candidate columns of the street info stand.
/// Runtime: mirrors <see cref="ElectionSession.SelectedCandidates"/> (already sorted by surname)
/// and refreshes portraits when <see cref="CandidatePortraitProvider"/> reports new photos.
/// Edit Mode: previews candidates from <see cref="previewCatalog"/> without touching Prefab Assets.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class CandidateStandView : MonoBehaviour
{
    public const int SlotCount = 5;

    [SerializeField] private CandidateStandCardView[] cards = new CandidateStandCardView[SlotCount];
    [SerializeField, Tooltip("Catalog used for the Edit Mode preview (and as a fallback when no session exists).")]
    private CandidateCatalog previewCatalog;
    [SerializeField, Tooltip("How many candidates the Edit Mode preview shows.")]
    private int previewCount = SlotCount;

    private ElectionSession _subscribedSession;
    private bool _portraitSubscribed;
    private readonly List<CandidateData> _buffer = new List<CandidateData>(SlotCount);

    private void OnEnable()
    {
        if (IsPrefabAsset())
            return;

        CandidatePortraitProvider.PortraitsChanged += OnPortraitsChanged;
        _portraitSubscribed = true;
        Refresh();
    }

    private void Start()
    {
        if (IsPrefabAsset())
            return;

        // ElectionSession lives on the player and may run its Awake after this component's OnEnable.
        Refresh();
    }

    private void OnDisable()
    {
        if (_portraitSubscribed)
        {
            CandidatePortraitProvider.PortraitsChanged -= OnPortraitsChanged;
            _portraitSubscribed = false;
        }
        UnsubscribeSession();
    }

    private void OnPortraitsChanged()
    {
        if (cards == null)
            return;
        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i] != null)
                cards[i].RefreshPortrait();
        }
    }

    private void OnSelectionChanged()
    {
        Refresh();
    }

    public void Refresh()
    {
        if (IsPrefabAsset() || cards == null)
            return;

        _buffer.Clear();

        if (Application.isPlaying)
        {
            ElectionSession session = ElectionSession.Instance;
            if (session != null)
            {
                SubscribeSession(session);
                session.EnsureSelection();
                IReadOnlyList<CandidateData> selected = session.SelectedCandidates;
                for (int i = 0; i < selected.Count; i++)
                    _buffer.Add(selected[i]);
            }
        }

        if (_buffer.Count == 0)
            FillPreviewFromCatalog();

        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i] == null)
                continue;
            cards[i].Bind(i < _buffer.Count ? _buffer[i] : null);
        }
    }

    private void FillPreviewFromCatalog()
    {
        if (previewCatalog == null || previewCatalog.Candidates == null)
            return;

        IReadOnlyList<CandidateData> all = previewCatalog.Candidates;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null)
                _buffer.Add(all[i]);
        }

        _buffer.Sort(CompareByName);

        int count = Mathf.Clamp(previewCount, 0, SlotCount);
        if (_buffer.Count > count)
            _buffer.RemoveRange(count, _buffer.Count - count);
    }

    private static readonly CompareInfo RussianCompare = CultureInfo.GetCultureInfo("ru-RU").CompareInfo;

    private static int CompareByName(CandidateData a, CandidateData b)
    {
        string aLast = !string.IsNullOrEmpty(a.LastName) ? a.LastName : a.DisplayName;
        string bLast = !string.IsNullOrEmpty(b.LastName) ? b.LastName : b.DisplayName;
        int cmp = RussianCompare.Compare(aLast, bLast, CompareOptions.IgnoreCase);
        if (cmp != 0)
            return cmp;
        cmp = RussianCompare.Compare(a.FirstName, b.FirstName, CompareOptions.IgnoreCase);
        if (cmp != 0)
            return cmp;
        cmp = RussianCompare.Compare(a.Patronymic, b.Patronymic, CompareOptions.IgnoreCase);
        if (cmp != 0)
            return cmp;
        return string.CompareOrdinal(a.Id, b.Id);
    }

    private void SubscribeSession(ElectionSession session)
    {
        if (_subscribedSession == session)
            return;
        UnsubscribeSession();
        _subscribedSession = session;
        _subscribedSession.SelectionChanged += OnSelectionChanged;
    }

    private void UnsubscribeSession()
    {
        if (_subscribedSession != null)
            _subscribedSession.SelectionChanged -= OnSelectionChanged;
        _subscribedSession = null;
    }

    private bool IsPrefabAsset()
    {
#if UNITY_EDITOR
        return UnityEditor.EditorUtility.IsPersistent(this)
            || UnityEditor.EditorUtility.IsPersistent(gameObject)
            || !gameObject.scene.IsValid();
#else
        return !gameObject.scene.IsValid();
#endif
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (IsPrefabAsset())
            return;
        UnityEditor.EditorApplication.delayCall += DelayedRefresh;
    }

    private void DelayedRefresh()
    {
        UnityEditor.EditorApplication.delayCall -= DelayedRefresh;
        if (this == null || IsPrefabAsset() || !isActiveAndEnabled)
            return;
        Refresh();
    }

    public void EditorAssign(CandidateStandCardView[] newCards, CandidateCatalog catalog)
    {
        cards = newCards;
        previewCatalog = catalog;
    }
#endif
}
