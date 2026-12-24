using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// World-space A4 ballot sheet renderer modeled after <see cref="PassportDataPage"/>.
/// Always visible, uses standard depth testing (ZTest LEqual) on an opaque paper mesh so stacked
/// ballot sheets never bleed text through the sheet above, and exposes <see cref="surfaceOffset"/>
/// for fine-tuning clearance against z-fighting.
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(50)]
public class BallotSheetView : MonoBehaviour
{
    public const float A4Aspect = 210f / 297f;
    private const float CanvasWidth = 1000f;
    private const float CanvasHeight = 1414f;
    private const string CanvasName = "BallotSheetCanvas";

    /// <summary>Checkbox frame thickness in canvas units (≈0.42 mm on A4), drawn analytically by the AA shader.</summary>
    private const float CheckboxFrameThickness = 2.0f;

    [Header("Fonts")]
    [SerializeField] private Font regularFont;
    [SerializeField] private Font boldFont;

    [Header("Surface Placement")]
    [Tooltip("World-space vertical offset (in metres) of the printed Canvas above the paper top face.")]
    [SerializeField] private float surfaceOffset = 0.0005f;

    [Header("Header Texts")]
    [SerializeField] private string titleText = "БЮЛЛЕТЕНЬ";
    [SerializeField] private string subtitleLine1 = "по выборам Главы города";
    [SerializeField] private string subtitleLine2 = "24 декабря 2026 года";
    [SerializeField] private string rulesHeading = "Порядок заполнения бюллетеня";
    [SerializeField] private string rulesParagraph1 =
        "\u00A0\u00A0\u00A0\u00A0Поставьте любой знак в пустом квадрате справа от фамилии только одного кандидата, за которого Вы голосуете, либо в квадрате справа от строки «Против всех кандидатов».";
    [SerializeField] private string rulesParagraph2 =
        "\u00A0\u00A0\u00A0\u00A0Бюллетень, в котором знак поставлен более чем в одном квадрате либо не поставлен ни в одном из них, признаётся недействительным.";
    [SerializeField] private string againstAllLabel = "Против всех кандидатов";
    [SerializeField] private string footerText = "Избирательная комиссия · Бюллетень для тайного голосования";

    private static TMP_FontAsset _cachedRegular;
    private static TMP_FontAsset _cachedBold;
    private static Font _cachedRegularSource;
    private static Font _cachedBoldSource;

    private static readonly Color Ink = new Color(0.04f, 0.04f, 0.06f, 1f);
    private static readonly Color BioInk = new Color(0.06f, 0.06f, 0.08f, 1f);
    private static readonly Color RuleColor = new Color(0.24f, 0.24f, 0.27f, 1f);
    private static readonly Color FooterInk = new Color(0.32f, 0.32f, 0.35f, 1f);
    private static readonly Color BoxFillNormal = new Color(0.985f, 0.985f, 0.98f, 1f);
    private static readonly Color BoxFillHover = new Color(0.86f, 0.92f, 1.0f, 1f);
    private static readonly Color PenBlue = new Color(0.11f, 0.23f, 0.68f, 0.96f);

    private sealed class RowWidgets
    {
        public GameObject RowObject;
        public TextMeshProUGUI NameText;
        public TextMeshProUGUI BioText;
        public Image BoxFill;
        public GameObject MarkRoot;
        public BoxCollider HitCollider;
        public int RowIndex;
    }

    private Canvas _canvas;
    private Transform _plate;
    private Bounds _plateMeshBounds;
    private TMP_FontAsset _regular;
    private TMP_FontAsset _bold;
    private bool _built;
    private bool _interactive;
    private int _hoveredRow = -1;
    private ElectionSession _subscribedSession;

    private readonly List<CandidateData> _candidates = new List<CandidateData>();
    private readonly List<RowWidgets> _rows = new List<RowWidgets>();
    private readonly HashSet<int> _checkedIndices = new HashSet<int>();

    public IReadOnlyList<CandidateData> Candidates => _candidates;
    public int AgainstAllRowIndex => _candidates.Count;
    public int TotalRowCount => _rows.Count;

    public void ConfigureFonts(Font regular, Font bold)
    {
        regularFont = regular;
        boldFont = bold;
    }

    private void Awake()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        BindAndRefresh();
    }

    /// <summary>
    /// True when this component lives inside a Prefab Asset on disk (Project window selection, reimport,
    /// domain reload) rather than in a scene. Edit Mode preview must never create, move or destroy objects
    /// there: Unity refuses it ("Destroying assets is not permitted", "Setting the parent of a transform
    /// which resides in a Prefab Asset is disabled"). Scene instances and Prefab Mode contents (staging
    /// scene, not persistent) return false, so their preview keeps working.
    /// </summary>
    private bool IsPrefabAsset()
    {
#if UNITY_EDITOR
        if (UnityEditor.EditorUtility.IsPersistent(this) || UnityEditor.EditorUtility.IsPersistent(gameObject))
            return true;
#endif
        return !gameObject.scene.IsValid();
    }

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && !IsPrefabAsset())
        {
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaving -= OnSceneSaving;
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaving += OnSceneSaving;
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaved -= OnSceneSaved;
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaved += OnSceneSaved;
        }
#endif
        if (Application.isPlaying && ElectionSession.Instance != null)
        {
            _subscribedSession = ElectionSession.Instance;
            _subscribedSession.SelectionChanged += HandleSessionSelectionChanged;
            _subscribedSession.BallotResultChanged += HandleBallotResultChanged;
        }

        if (!Application.isPlaying && IsPrefabAsset())
            return;

        BindAndRefresh();
    }

    private void OnDisable()
    {
        if (_subscribedSession != null)
        {
            _subscribedSession.SelectionChanged -= HandleSessionSelectionChanged;
            _subscribedSession.BallotResultChanged -= HandleBallotResultChanged;
            _subscribedSession = null;
        }

#if UNITY_EDITOR
        if (!Application.isPlaying && !IsPrefabAsset())
        {
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaving -= OnSceneSaving;
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaved -= OnSceneSaved;
            TearDownCanvas();
        }
#endif
    }

    private void OnValidate()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        if (surfaceOffset < 0f)
            surfaceOffset = 0f;
        if (_built && _canvas != null)
            LockCanvasTransform();
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        if (_built && _canvas != null)
            LockCanvasTransform();
    }

#if UNITY_EDITOR
    private void OnSceneSaving(UnityEngine.SceneManagement.Scene scene, string path)
    {
        if (!Application.isPlaying && !IsPrefabAsset())
            TearDownCanvas();
    }

    private void OnSceneSaved(UnityEngine.SceneManagement.Scene scene)
    {
        if (!Application.isPlaying && !IsPrefabAsset())
            BindAndRefresh();
    }
#endif

    private void HandleSessionSelectionChanged()
    {
        RefreshCandidates();
        SyncFromSession();
    }

    private void HandleBallotResultChanged()
    {
        SyncFromSession();
    }

    public void BindAndRefresh()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        EnsureBuilt();
        RefreshCandidates();
        SyncFromSession();
        LockCanvasTransform();
    }

    public void RefreshCandidates(IReadOnlyList<CandidateData> overrideCandidates = null)
    {
        EnsureBuilt();

        _candidates.Clear();
        if (overrideCandidates != null && overrideCandidates.Count > 0)
        {
            for (int i = 0; i < overrideCandidates.Count; i++)
            {
                if (overrideCandidates[i] != null)
                    _candidates.Add(overrideCandidates[i]);
            }
        }
        else if (ElectionSession.Instance != null)
        {
            if (Application.isPlaying && !ElectionSession.Instance.HasSelection)
                ElectionSession.Instance.EnsureSelection();

            IReadOnlyList<CandidateData> selected = ElectionSession.Instance.SelectedCandidates;
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] != null)
                    _candidates.Add(selected[i]);
            }
            if (_candidates.Count == 0)
                PopulateFallbackPreviewCandidates();
        }
        else
        {
            PopulateFallbackPreviewCandidates();
        }

        RebuildRowsLayout();
        ApplyAllCheckboxVisuals();
    }

    public void SyncFromSession()
    {
        if (ElectionSession.Instance == null || ElectionSession.Instance.BallotResult == null)
            return;

        _checkedIndices.Clear();
        IReadOnlyList<int> saved = ElectionSession.Instance.BallotResult.CheckedIndices;
        for (int i = 0; i < saved.Count; i++)
            _checkedIndices.Add(saved[i]);

        ApplyAllCheckboxVisuals();
    }

    public void SetInteractive(bool interactive)
    {
        _interactive = interactive;
        if (!interactive)
            _hoveredRow = -1;

        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].HitCollider != null)
                _rows[i].HitCollider.enabled = interactive;
        }

        ApplyAllCheckboxVisuals();
    }

    public void SetHoveredRow(int rowIndex)
    {
        if (_hoveredRow == rowIndex)
            return;
        _hoveredRow = rowIndex;
        ApplyAllCheckboxVisuals();
    }

    public bool IsRowChecked(int rowIndex) => _checkedIndices.Contains(rowIndex);

    /// <summary>Permanently marks a checkbox with pen ink; already-marked squares cannot be unchecked.</summary>
    public bool MarkRow(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _rows.Count)
            return false;

        if (!_checkedIndices.Add(rowIndex))
            return false;

        ApplyRowVisual(_rows[rowIndex]);
        return true;
    }

    public void SetCheckedIndices(IEnumerable<int> indices)
    {
        _checkedIndices.Clear();
        if (indices != null)
        {
            foreach (int idx in indices)
            {
                if (idx >= 0 && idx < _rows.Count)
                    _checkedIndices.Add(idx);
            }
        }

        ApplyAllCheckboxVisuals();
    }

    public List<int> GetCheckedIndices()
    {
        var list = new List<int>(_checkedIndices);
        list.Sort();
        return list;
    }

    public string DescribeRow(int rowIndex)
    {
        if (rowIndex >= 0 && rowIndex < _candidates.Count)
            return _candidates[rowIndex].BallotDisplayName;
        if (rowIndex == _candidates.Count)
            return againstAllLabel;
        return $"Строка #{rowIndex}";
    }

    private void PopulateFallbackPreviewCandidates()
    {
        CandidateCatalog catalog = null;
#if UNITY_EDITOR
        catalog = AssetDatabase.LoadAssetAtPath<CandidateCatalog>("Assets/Candidates/Catalog/DefaultCandidateCatalog.asset");
        if (catalog == null)
        {
            string[] guids = AssetDatabase.FindAssets("t:CandidateCatalog");
            if (guids.Length > 0)
                catalog = AssetDatabase.LoadAssetAtPath<CandidateCatalog>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
#endif
        if (catalog == null || catalog.Candidates == null)
            return;

        var sorted = new List<CandidateData>();
        for (int i = 0; i < catalog.Candidates.Count; i++)
        {
            if (catalog.Candidates[i] != null)
                sorted.Add(catalog.Candidates[i]);
        }

        var ru = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
        sorted.Sort((a, b) => string.Compare(
            !string.IsNullOrEmpty(a.LastName) ? a.LastName : a.DisplayName,
            !string.IsNullOrEmpty(b.LastName) ? b.LastName : b.DisplayName,
            ru,
            System.Globalization.CompareOptions.IgnoreCase));

        int count = Mathf.Min(5, sorted.Count);
        for (int i = 0; i < count; i++)
            _candidates.Add(sorted[i]);
    }

    private void EnsureBuilt()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        if (_built && _canvas != null)
            return;

        _built = false;
        _canvas = null;
        _rows.Clear();
        DestroyChildCanvas();
        ResolveFonts();

        _plate = transform.Find("Plate");
        if (_plate != null)
        {
            var mf = _plate.GetComponent<MeshFilter>();
            _plateMeshBounds = mf != null && mf.sharedMesh != null
                ? mf.sharedMesh.bounds
                : new Bounds(Vector3.zero, Vector3.one);
        }
        else
        {
            _plateMeshBounds = new Bounds(Vector3.zero, new Vector3(A4Aspect, 0.001f, 1f));
        }

        _canvas = BuildCanvas();
        BuildStaticHeaderAndFooter(_canvas.GetComponent<RectTransform>());
        _built = true;
        LockCanvasTransform();
    }

    private void ResolveFonts()
    {
        if (regularFont == null)
            regularFont = FindFont("Nunito-Regular") ?? FindFont("Nunito");
        if (boldFont == null)
            boldFont = FindFont("Nunito-Bold") ?? regularFont;

        if (_cachedRegular == null || _cachedRegularSource != regularFont)
        {
            _cachedRegularSource = regularFont;
            _cachedRegular = CreateBallotFont(regularFont);
        }

        if (_cachedBold == null || _cachedBoldSource != boldFont)
        {
            _cachedBoldSource = boldFont;
            _cachedBold = CreateBallotFont(boldFont);
        }

        _regular = _cachedRegular;
        _bold = _cachedBold;
    }

    private static TMP_FontAsset CreateBallotFont(Font source)
    {
        if (source == null)
            return TMP_Settings.defaultFontAsset;

        var asset = TMP_FontAsset.CreateFontAsset(
            source,
            90,
            9,
            GlyphRenderMode.SDFAA,
            2048,
            2048,
            AtlasPopulationMode.Dynamic,
            true);

        if (asset != null)
        {
            asset.name = source.name + " Ballot SDF";
            const string chars =
                "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789" +
                "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ" +
                "абвгдеёжзийклмнопрстуфхцчшщъыьэюя" +
                "ІіЎў .,;:-—–·«»\"'()!?/№\u00A0";
            asset.TryAddCharacters(chars);
        }

        return asset;
    }

    private static Font FindFont(string namePart)
    {
        Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
        for (int i = 0; i < fonts.Length; i++)
        {
            if (fonts[i] != null && fonts[i].name.IndexOf(namePart, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return fonts[i];
        }
#if UNITY_EDITOR
        string[] guids = AssetDatabase.FindAssets(namePart + " t:Font");
        for (int i = 0; i < guids.Length; i++)
        {
            Font f = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (f != null)
                return f;
        }
#endif
        return null;
    }

    private Canvas BuildCanvas()
    {
        var go = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(transform, false);

        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        // Keep standard depth sorting (ZTest LEqual against opaque paper) with no sorting override.
        canvas.overrideSorting = false;
        // TexCoord1 carries the rect half size for the anti-aliased rule / checkbox shader.
        canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;

        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
        rt.pivot = new Vector2(0.5f, 0.5f);

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;
        return canvas;
    }

    private void LockCanvasTransform()
    {
        if (_canvas == null)
            return;

        float plateCenterX = 0f;
        float plateCenterZ = 0f;
        float plateTopY = 0.0005f;
        float plateWidth = A4Aspect;
        float plateHeight = 1f;

        if (_plate != null)
        {
            Vector3 ps = _plate.localScale;
            plateCenterX = _plate.localPosition.x + _plateMeshBounds.center.x * ps.x;
            plateCenterZ = _plate.localPosition.z + _plateMeshBounds.center.z * ps.z;
            plateTopY = _plate.localPosition.y + _plateMeshBounds.max.y * ps.y;
            plateWidth = Mathf.Max(0.01f, _plateMeshBounds.size.x * Mathf.Abs(ps.x));
            plateHeight = Mathf.Max(0.01f, _plateMeshBounds.size.z * Mathf.Abs(ps.z));
        }

        float worldScaleY = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y));
        float localOffset = surfaceOffset / worldScaleY;

        Transform ct = _canvas.transform;
        ct.localPosition = new Vector3(plateCenterX, plateTopY + localOffset, plateCenterZ);
        // World-space uGUI is read from -Z; point +Z into the paper (-Y) and +Y to top of sheet (+Z).
        ct.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);

        float scaleX = plateWidth / CanvasWidth;
        float scaleY = plateHeight / CanvasHeight;
        ct.localScale = new Vector3(scaleX, scaleY, Mathf.Min(scaleX, scaleY));
    }

    private void BuildStaticHeaderAndFooter(RectTransform root)
    {
        const float marginX = 0.072f;
        const float rightX = 1f - marginX;

        // Top header block (0.858 .. 0.952)
        TextMeshProUGUI title = MakeText(root, "Title", titleText, 30f, _bold,
            TextAlignmentOptions.Center, new Vector2(marginX, 0.922f), new Vector2(rightX, 0.954f), Ink);
        title.characterSpacing = 3f;

        MakeText(root, "Subtitle1", subtitleLine1, 24f, _regular,
            TextAlignmentOptions.Center, new Vector2(marginX, 0.892f), new Vector2(rightX, 0.922f), Ink);

        MakeText(root, "Subtitle2", subtitleLine2, 22f, _regular,
            TextAlignmentOptions.Center, new Vector2(marginX, 0.866f), new Vector2(rightX, 0.892f), Ink);

        MakeRule(root, "HeaderRule", marginX, rightX, 0.855f, 2.2f);

        // Rules block (0.728 .. 0.848)
        MakeText(root, "RulesHeading", rulesHeading, 22f, _bold,
            TextAlignmentOptions.Center, new Vector2(marginX, 0.822f), new Vector2(rightX, 0.848f), Ink);

        TextMeshProUGUI rulesBody = MakeText(root, "RulesBody", rulesParagraph1 + "\n" + rulesParagraph2,
            18.5f, _regular, TextAlignmentOptions.TopJustified,
            new Vector2(marginX, 0.742f), new Vector2(rightX, 0.822f), BioInk);
        rulesBody.lineSpacing = 3.5f;

        MakeRule(root, "RulesRule", marginX, rightX, 0.734f, 2.0f);

        // Footer (0.025 .. 0.050)
        MakeText(root, "Footer", footerText, 12.5f, _regular,
            TextAlignmentOptions.BottomLeft, new Vector2(marginX, 0.026f), new Vector2(rightX, 0.052f), FooterInk);
    }

    private void RebuildRowsLayout()
    {
        if (_canvas == null)
            return;

        RectTransform root = _canvas.GetComponent<RectTransform>();
        for (int i = root.childCount - 1; i >= 0; i--)
        {
            Transform child = root.GetChild(i);
            if (child.name == "RowsContainer")
            {
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                DestroyObjectSafe(child.gameObject);
            }
        }
        _rows.Clear();

        var containerGo = new GameObject("RowsContainer", typeof(RectTransform));
        containerGo.transform.SetParent(root, false);
        RectTransform container = containerGo.GetComponent<RectTransform>();
        Stretch(container, 0f, 0f, 1f, 1f);

        const float marginX = 0.072f;
        const float rightX = 1f - marginX;
        const float textRightX = 0.785f;
        const float boxCenterX = 0.885f;
        const float boxSizePx = 54f;

        // Candidates area: y = 0.175 .. 0.715 (height 0.540 for 5 rows -> 0.108 per row)
        // Against-all area: y = 0.080 .. 0.172
        int candCount = _candidates.Count;
        const float areaTop = 0.726f;
        const float againstAllTop = 0.168f;
        const float againstAllBot = 0.082f;
        float rowHeight = candCount > 0 ? (areaTop - againstAllTop) / candCount : 0.108f;

        for (int i = 0; i < candCount; i++)
        {
            float rowTop = areaTop - i * rowHeight;
            float rowBot = rowTop - rowHeight;
            CandidateData c = _candidates[i];

            RowWidgets row = BuildCandidateRow(
                container, i, c,
                marginX, textRightX, rightX, boxCenterX, boxSizePx,
                rowBot, rowTop, addBottomRule: i < candCount - 1);
            _rows.Add(row);
        }

        // Thin rule separating last candidate from "Against all"
        MakeRule(container, "AgainstAllTopRule", marginX, rightX, againstAllTop + 0.002f, 1.2f);

        RowWidgets againstAllRow = BuildAgainstAllRow(
            container, candCount,
            marginX, textRightX, boxCenterX, boxSizePx,
            againstAllBot, againstAllTop);
        _rows.Add(againstAllRow);
    }

    private RowWidgets BuildCandidateRow(
        RectTransform parent,
        int index,
        CandidateData candidate,
        float marginX,
        float textRightX,
        float rightX,
        float boxCenterX,
        float boxSizePx,
        float yBot,
        float yTop,
        bool addBottomRule)
    {
        var rowGo = new GameObject($"CandidateRow_{index}", typeof(RectTransform));
        rowGo.transform.SetParent(parent, false);
        RectTransform rowRt = rowGo.GetComponent<RectTransform>();
        Stretch(rowRt, 0f, yBot, 1f, yTop);

        string displayName = candidate != null ? candidate.BallotDisplayName : $"КАНДИДАТ #{index + 1}";
        string bio = candidate != null ? candidate.BallotBio : string.Empty;

        TextMeshProUGUI nameTmp = MakeText(rowRt, "Name", displayName, 23f, _bold,
            TextAlignmentOptions.TopLeft, new Vector2(marginX, 0.65f), new Vector2(textRightX, 0.93f), Ink);
        nameTmp.textWrappingMode = TextWrappingModes.Normal;
        nameTmp.overflowMode = TextOverflowModes.Ellipsis;

        TextMeshProUGUI bioTmp = MakeText(rowRt, "Bio", bio, 18.5f, _regular,
            TextAlignmentOptions.TopLeft, new Vector2(marginX, 0.08f), new Vector2(textRightX, 0.64f), BioInk);
        bioTmp.lineSpacing = 3f;
        bioTmp.textWrappingMode = TextWrappingModes.Normal;
        bioTmp.overflowMode = TextOverflowModes.Ellipsis;

        (Image fill, GameObject markRoot, BoxCollider col) = BuildCheckbox(rowRt, index, boxCenterX, 0.56f, boxSizePx);

        if (addBottomRule)
            MakeRule(rowRt, "RowRule", marginX, rightX, 0.01f, 1.2f);

        return new RowWidgets
        {
            RowObject = rowGo,
            NameText = nameTmp,
            BioText = bioTmp,
            BoxFill = fill,
            MarkRoot = markRoot,
            HitCollider = col,
            RowIndex = index
        };
    }

    private RowWidgets BuildAgainstAllRow(
        RectTransform parent,
        int index,
        float marginX,
        float textRightX,
        float boxCenterX,
        float boxSizePx,
        float yBot,
        float yTop)
    {
        var rowGo = new GameObject("AgainstAllRow", typeof(RectTransform));
        rowGo.transform.SetParent(parent, false);
        RectTransform rowRt = rowGo.GetComponent<RectTransform>();
        Stretch(rowRt, 0f, yBot, 1f, yTop);

        TextMeshProUGUI nameTmp = MakeText(rowRt, "Label", againstAllLabel, 22.5f, _bold,
            TextAlignmentOptions.MidlineLeft, new Vector2(marginX, 0.10f), new Vector2(textRightX, 0.90f), Ink);

        (Image fill, GameObject markRoot, BoxCollider col) = BuildCheckbox(rowRt, index, boxCenterX, 0.50f, boxSizePx);

        return new RowWidgets
        {
            RowObject = rowGo,
            NameText = nameTmp,
            BioText = null,
            BoxFill = fill,
            MarkRoot = markRoot,
            HitCollider = col,
            RowIndex = index
        };
    }

    private (Image fill, GameObject markRoot, BoxCollider col) BuildCheckbox(
        RectTransform parent, int rowIndex, float anchorX, float anchorY, float sizePx)
    {
        var boxGo = new GameObject($"Checkbox_{rowIndex}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(BoxCollider), typeof(BallotCheckboxTarget));
        boxGo.transform.SetParent(parent, false);

        RectTransform boxRt = boxGo.GetComponent<RectTransform>();
        boxRt.anchorMin = new Vector2(anchorX, anchorY);
        boxRt.anchorMax = new Vector2(anchorX, anchorY);
        boxRt.pivot = new Vector2(0.5f, 0.5f);
        boxRt.sizeDelta = new Vector2(sizePx, sizePx);
        boxRt.anchoredPosition = Vector2.zero;

        // Outer border (dark ink). Drawn as an analytic frame (ring) by the AA shader, so the thin sides
        // stay visible and stable even when they are thinner than a screen pixel.
        Image borderImg = boxGo.GetComponent<Image>();
        borderImg.color = RuleColor;
        borderImg.raycastTarget = false;
        WorldUiMaterials.ApplyLitAA(borderImg, frame: true);

        // Inner white fill (inset by the frame thickness)
        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGo.transform.SetParent(boxRt, false);
        RectTransform fillRt = fillGo.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(CheckboxFrameThickness, CheckboxFrameThickness);
        fillRt.offsetMax = new Vector2(-CheckboxFrameThickness, -CheckboxFrameThickness);

        Image fillImg = fillGo.GetComponent<Image>();
        fillImg.color = BoxFillNormal;
        fillImg.raycastTarget = false;
        WorldUiMaterials.ApplyLitAA(fillImg);

        // Ballpoint-pen blue "V" checkmark made of two crisp rotated strokes (no font glyph issues)
        var markGo = new GameObject("PenMark", typeof(RectTransform));
        markGo.transform.SetParent(fillRt, false);
        RectTransform markRt = markGo.GetComponent<RectTransform>();
        Stretch(markRt, 0f, 0f, 1f, 1f);

        MakePenStroke(markRt, "LeftStroke", new Vector2(-5.5f, -1.5f), new Vector2(4.2f, 26f), 19f);
        MakePenStroke(markRt, "RightStroke", new Vector2(4.5f, 0.5f), new Vector2(4.2f, 34f), -16f);
        markGo.SetActive(false);

        // Generous clickable collider in canvas-local units (slightly larger than visual box for easy clicking)
        BoxCollider col = boxGo.GetComponent<BoxCollider>();
        col.center = Vector3.zero;
        col.size = new Vector3(sizePx * 1.35f, sizePx * 1.35f, 40f);
        col.enabled = _interactive;

        BallotCheckboxTarget target = boxGo.GetComponent<BallotCheckboxTarget>();
        target.Initialize(this, rowIndex);

        return (fillImg, markGo, col);
    }

    private static void MakePenStroke(RectTransform parent, string name, Vector2 pos, Vector2 size, float rotZ)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localRotation = Quaternion.Euler(0f, 0f, rotZ);

        Image img = go.GetComponent<Image>();
        img.color = PenBlue;
        img.raycastTarget = false;
        WorldUiMaterials.ApplyLit(img);
    }

    private void ApplyAllCheckboxVisuals()
    {
        for (int i = 0; i < _rows.Count; i++)
            ApplyRowVisual(_rows[i]);
    }

    private void ApplyRowVisual(RowWidgets row)
    {
        if (row == null)
            return;

        if (row.MarkRoot != null)
            row.MarkRoot.SetActive(_checkedIndices.Contains(row.RowIndex));

        if (row.BoxFill != null)
        {
            bool showHover = _interactive && _hoveredRow == row.RowIndex && !_checkedIndices.Contains(row.RowIndex);
            row.BoxFill.color = showHover ? BoxFillHover : BoxFillNormal;
        }
    }

    private static void MakeRule(RectTransform parent, string name, float x0, float x1, float y, float heightPx)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(x0, y);
        rt.anchorMax = new Vector2(x1, y);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(0f, -heightPx * 0.5f);
        rt.offsetMax = new Vector2(0f, heightPx * 0.5f);

        Image img = go.GetComponent<Image>();
        img.color = RuleColor;
        img.raycastTarget = false;
        WorldUiMaterials.ApplyLitAA(img);
    }

    private static TextMeshProUGUI MakeText(
        RectTransform parent,
        string name,
        string text,
        float fontSize,
        TMP_FontAsset font,
        TextAlignmentOptions align,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        Stretch(rt, anchorMin.x, anchorMin.y, anchorMax.x, anchorMax.y);

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.font = font != null ? font : TMP_Settings.defaultFontAsset;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        tmp.text = text;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.richText = true;
        return tmp;
    }

    private static void Stretch(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = new Vector2(x0, y0);
        rt.anchorMax = new Vector2(x1, y1);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private void TearDownCanvas()
    {
        if (IsPrefabAsset())
            return;

        DestroyChildCanvas();
        _canvas = null;
        _rows.Clear();
        _built = false;
    }

    private void DestroyChildCanvas()
    {
        Transform found = transform.Find(CanvasName);
        if (found != null)
            DestroyObjectSafe(found.gameObject);
    }

    private static void DestroyObjectSafe(GameObject go)
    {
        if (go == null)
            return;
        if (Application.isPlaying)
            Destroy(go);
        else
            DestroyImmediate(go);
    }
}
