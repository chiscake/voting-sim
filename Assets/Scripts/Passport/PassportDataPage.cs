using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// World-space Belarus data page on the openable passport. Text is built at runtime
/// so the Shared prefab stays a thin wrapper around the FBX.
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(50)]
public class PassportDataPage : MonoBehaviour
{
    [SerializeField] private Font sansFont;
    [SerializeField] private Font sansBoldFont;
    [SerializeField] private Font mrzFont;
    [SerializeField] [Range(0.01f, 1f)] private float showAtProgress = 0.01f;

    private PassportOpenable _openable;
    private Canvas _dataCanvas;
    private Canvas _leftCanvas;
    private Transform _pageRight;
    private Transform _pageLeft;
    private Bounds _rightBounds;
    private Bounds _leftBounds;
    private Image _photo;
    private TextMeshProUGUI _type;
    private TextMeshProUGUI _code;
    private TextMeshProUGUI _passportNo;
    private TextMeshProUGUI _surname;
    private TextMeshProUGUI _given;
    private TextMeshProUGUI _nationality;
    private TextMeshProUGUI _dob;
    private TextMeshProUGUI _id;
    private TextMeshProUGUI _sex;
    private TextMeshProUGUI _pob;
    private TextMeshProUGUI _issue;
    private TextMeshProUGUI _authority;
    private TextMeshProUGUI _authorityLine2;
    private TextMeshProUGUI _expiry;
    private TextMeshProUGUI _mrz;
    private TMP_FontAsset _sans;
    private TMP_FontAsset _bold;
    private TMP_FontAsset _mrzFace;
    private bool _built;

    private static readonly Color Ink = new Color(0.08f, 0.09f, 0.12f, 1f);
    private static readonly Color LabelInk = new Color(0.18f, 0.2f, 0.24f, 1f);

    public void ConfigureFonts(Font sans, Font bold, Font mrz)
    {
        sansFont = sans;
        sansBoldFont = bold;
        mrzFont = mrz;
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
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        BindAndRefresh();
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && !IsPrefabAsset())
        {
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaving -= OnSceneSaving;
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaved -= OnSceneSaved;
            TearDownPreview();
        }
#endif
    }

#if UNITY_EDITOR
    private void OnSceneSaving(UnityEngine.SceneManagement.Scene scene, string path)
    {
        if (!Application.isPlaying && !IsPrefabAsset())
            TearDownPreview();
    }

    private void OnSceneSaved(UnityEngine.SceneManagement.Scene scene)
    {
        if (!Application.isPlaying && !IsPrefabAsset())
            BindAndRefresh();
    }
#endif

    private void LateUpdate()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        ApplyVisibility();
        LockDrawnText();
        if (Application.isPlaying && _dataCanvas != null && _dataCanvas.gameObject.activeSelf)
            RefreshPhotoOnly();
    }

    public void RefreshEditorPreview()
    {
        if (IsPrefabAsset())
            return;

        BindAndRefresh();
    }

    private void BindAndRefresh()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        _openable = GetComponent<PassportOpenable>();
        EnsureBuilt();
        Refresh();
        ApplyVisibility();
        LockDrawnText();
    }

    public void OrientForView(Camera cam)
    {
        EnsureBuilt();
        LockDrawnText();
    }

    public void Refresh()
    {
        EnsureBuilt();
        if (!Application.isPlaying && ResolvePlayerData() == null)
        {
            FillEditModePreview();
            return;
        }

        PassportFields.Fill(
            _type, _code, _passportNo, _surname, _given, _nationality,
            _dob, _id, _sex, _pob, _issue, _authority, _expiry, _photo, _mrz, null);

        PlayerData player = ResolvePlayerData();
        if (_pob != null && player != null && !string.IsNullOrEmpty(player.placeOfBirth))
            _pob.text = player.placeOfBirth;

        ApplyAuthorityWrap();
        FitMrzWidth();
    }

    private static PlayerData ResolvePlayerData()
    {
        if (PlayerData.Instance != null)
            return PlayerData.Instance;
        return FindAnyObjectByType<PlayerData>();
    }

    private void RefreshPhotoOnly()
    {
        if (_photo == null)
            return;
        PlayerData player = ResolvePlayerData();
        Sprite portrait = player != null ? player.ResolvePortrait() : null;
        if (portrait != null && _photo.sprite != portrait)
            _photo.sprite = portrait;
    }

    private void ApplyVisibility()
    {
        bool show = _openable == null || _openable.Progress >= showAtProgress;
        if (_dataCanvas != null)
            _dataCanvas.gameObject.SetActive(show);
        if (_leftCanvas != null)
            _leftCanvas.gameObject.SetActive(show);
    }

    private void EnsureBuilt()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        if (_built && _dataCanvas != null)
            return;

        _built = false;
        _dataCanvas = null;
        _leftCanvas = null;
        DestroyPreviewCanvas("PassportDataCanvas");
        DestroyPreviewCanvas("PassportLeftCanvas");
        ResolveFonts();
        _pageRight = FindDeep(transform, "PageRight");
        _pageLeft = FindDeep(transform, "PageLeft");
        if (_pageRight == null)
        {
            Debug.LogError("PassportDataPage: PageRight missing", this);
            return;
        }

        _rightBounds = PageBounds(_pageRight);
        _dataCanvas = BuildPageCanvas(_pageRight, "PassportDataCanvas", printedFacePositiveY: true, _rightBounds);
        BuildDataLayout(_dataCanvas.transform);

        if (_pageLeft != null)
        {
            _leftBounds = PageBounds(_pageLeft);
            _leftCanvas = BuildPageCanvas(_pageLeft, "PassportLeftCanvas", printedFacePositiveY: false, _leftBounds);
            BuildLeftLayout(_leftCanvas.transform);
        }

        _built = true;
        LockDrawnText();
    }

    private static Bounds PageBounds(Transform page)
    {
        var mf = page.GetComponent<MeshFilter>();
        return mf != null && mf.sharedMesh != null
            ? mf.sharedMesh.bounds
            : new Bounds(new Vector3(-0.0435f, 0f, 0f), new Vector3(0.087f, 0.0003f, 0.123f));
    }

    // Text stays printed on the page, independent of the camera.
    // The open pages are wider than they are tall, and PageLeft's local X is
    // mirrored relative to PageRight, so each page gets the local axis that
    // points at the page top: right for the data page, left for the signature page.
    private static readonly Vector3 RightTextUp = Vector3.right;
    private static readonly Vector3 LeftTextUp = Vector3.left;

    private void LockDrawnText()
    {
        if (!_built)
            return;

        LockCanvas(_dataCanvas, _pageRight, _rightBounds, printedFacePositiveY: true, RightTextUp);
        LockCanvas(_leftCanvas, _pageLeft, _leftBounds, printedFacePositiveY: false, LeftTextUp);
    }

    private static void LockCanvas(Canvas canvas, Transform page, Bounds bounds, bool printedFacePositiveY, Vector3 textUp)
    {
        if (canvas == null || page == null)
            return;

        Vector3 outward = printedFacePositiveY ? Vector3.up : Vector3.down;
        canvas.transform.localRotation = Quaternion.LookRotation(-outward, textUp);
        ApplyCanvasSize(canvas, bounds, textUp);
    }

    private static void ApplyCanvasSize(Canvas canvas, Bounds bounds, Vector3 textUp)
    {
        RectTransform rt = canvas.GetComponent<RectTransform>();
        bool upAlongX = Mathf.Abs(textUp.x) > 0.5f;
        float widthMm = Mathf.Max(0.05f, upAlongX ? bounds.size.z : bounds.size.x) * 10000f;
        float heightMm = Mathf.Max(0.05f, upAlongX ? bounds.size.x : bounds.size.z) * 10000f;
        rt.sizeDelta = new Vector2(widthMm, heightMm);
    }

    private void ResolveFonts()
    {
        if (sansFont == null)
            sansFont = FindFont("Nunito-Regular") ?? FindFont("Nunito");
        if (sansBoldFont == null)
            sansBoldFont = FindFont("Nunito-Bold") ?? sansFont;
        if (mrzFont == null)
            mrzFont = FindFont("LiberationMono-Regular") ?? FindFont("LiberationMono") ?? sansFont;

        _sans = PassportFonts.CreateFrom(sansFont);
        _bold = PassportFonts.CreateFrom(sansBoldFont);
        _mrzFace = PassportFonts.CreateFrom(mrzFont);
    }

    private static Font FindFont(string namePart)
    {
        Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
        for (int i = 0; i < fonts.Length; i++)
        {
            if (fonts[i] != null && fonts[i].name.IndexOf(namePart, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return fonts[i];
        }

        return null;
    }

    private Canvas BuildPageCanvas(Transform page, string name, bool printedFacePositiveY, Bounds b)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(page, false);

        float faceY = printedFacePositiveY ? b.max.y + 0.00018f : b.min.y - 0.00018f;
        go.transform.localPosition = new Vector3(b.center.x, faceY, b.center.z);
        // World-space uGUI is read from the canvas -Z side. Point canvas forward
        // into the page so the printed face is the front, then put text-up on the
        // page edge that reads as the top when the book lies open.
        Vector3 outward = printedFacePositiveY ? Vector3.up : Vector3.down;
        Vector3 textUp = printedFacePositiveY ? RightTextUp : LeftTextUp;
        go.transform.localRotation = Quaternion.LookRotation(-outward, textUp);
        go.transform.localScale = Vector3.one * 0.0001f;

        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 20;

        var rt = go.GetComponent<RectTransform>();
        ApplyCanvasSize(go.GetComponent<Canvas>(), b, textUp);
        rt.pivot = new Vector2(0.5f, 0.5f);

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;
        return canvas;
    }

    private void BuildDataLayout(Transform canvas)
    {
        RectTransform root = canvas.GetComponent<RectTransform>();

        MakeLabel(root, "Header", "РЭСПУБЛІКА БЕЛАРУСЬ / REPUBLIC OF BELARUS", 30, _bold, TextAlignmentOptions.Center,
            new Vector2(0.04f, 0.940f), new Vector2(0.96f, 0.992f), LabelInk);

        // Caption and value stay a tight pair; the gap before the next caption is larger.
        const float capH = 0.032f;
        const float valH = 0.046f;
        const float pairGap = 0.001f;
        const float groupGap = 0.0025f;
        const float typeCapTop = 0.936f;
        float typeCapBot = typeCapTop - capH;
        float typeValTop = typeCapBot - pairGap;
        float typeValBot = typeValTop - valH;
        float fieldTop = typeValBot - groupGap;

        // Title sits above the photo, centered on the photo width.
        MakeLabel(root, "DocTitle", "ПАШПАРТ\nPASSPORT", 22, _bold, TextAlignmentOptions.Center,
            new Vector2(0.04f, fieldTop + 0.006f), new Vector2(0.325f, 0.934f), Ink);

        // Type starts on the same left edge as the surname field.
        MakeCaption(root, "TypeCap", "ТЫП/TYPE", 0.345f, typeCapBot, 0.44f, typeCapTop);
        _type = MakeValue(root, "TypeVal", 0.345f, typeValBot, 0.44f, typeValTop);

        MakeCaption(root, "CodeCap", "КОД/CODE", 0.46f, typeCapBot, 0.68f, typeCapTop);
        _code = MakeValue(root, "CodeVal", 0.46f, typeValBot, 0.68f, typeValTop);

        MakeCaption(root, "NoCap", "НУМАР/PASSPORT No.", 0.70f, typeCapBot, 0.975f, typeCapTop);
        _passportNo = MakeValue(root, "NoVal", 0.70f, typeValBot, 0.975f, typeValTop);

        // Seven field pairs share one pitch so the expiry value lands between the zigzag bands.
        float[] capTop = new float[7];
        float[] capBot = new float[7];
        float[] valTop = new float[7];
        float[] valBot = new float[7];
        float cursor = fieldTop;
        for (int i = 0; i < 7; i++)
        {
            capTop[i] = cursor;
            cursor -= capH;
            capBot[i] = cursor;
            cursor -= pairGap;
            valTop[i] = cursor;
            cursor -= valH;
            valBot[i] = cursor;
            if (i < 6)
                cursor -= groupGap;
        }

        var photoGo = new GameObject("Photo", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        photoGo.transform.SetParent(root, false);
        // Bottom edge crosses the lower zigzag band.
        Stretch(photoGo.GetComponent<RectTransform>(), 0.04f, 0.268f, 0.325f, fieldTop);
        _photo = photoGo.GetComponent<Image>();
        _photo.color = new Color(0.93f, 0.93f, 0.91f, 1f);
        _photo.preserveAspect = true;
        _photo.raycastTarget = false;
        WorldUiMaterials.ApplyLit(_photo);

        const float fieldL = 0.345f;
        const float fieldR = 0.975f;
        const float split = 0.655f;

        MakeCaption(root, "SurnameCap", "ПРОЗВІШЧА/SURNAME", fieldL, capBot[0], fieldR, capTop[0]);
        _surname = MakeValue(root, "SurnameVal", fieldL, valBot[0], fieldR, valTop[0]);

        MakeCaption(root, "GivenCap", "ІМЯ/GIVEN NAMES", fieldL, capBot[1], fieldR, capTop[1]);
        _given = MakeValue(root, "GivenVal", fieldL, valBot[1], fieldR, valTop[1]);

        MakeCaption(root, "NatCap", "ГРАМАДЗЯНСТВА/NATIONALITY", fieldL, capBot[2], fieldR, capTop[2]);
        _nationality = MakeValue(root, "NatVal", fieldL, valBot[2], fieldR, valTop[2]);

        MakeCaption(root, "DobCap", "ДАТА НАРАДЖЭННЯ/DATE OF BIRTH", fieldL, capBot[3], split, capTop[3]);
        _dob = MakeValue(root, "DobVal", fieldL, valBot[3], split, valTop[3]);

        MakeCaption(root, "IdCap", "ІДЭНТЫФІКАЦЫЙНЫ НУМАР/ID No.", split + 0.01f, capBot[3], fieldR, capTop[3]);
        _id = MakeValue(root, "IdVal", split + 0.01f, valBot[3], fieldR, valTop[3]);

        MakeCaption(root, "SexCap", "ПОЛ/SEX", fieldL, capBot[4], 0.46f, capTop[4]);
        _sex = MakeValue(root, "SexVal", fieldL, valBot[4], 0.46f, valTop[4]);

        MakeCaption(root, "PobCap", "МЕСЦА НАРАДЖЭННЯ/PLACE OF BIRTH", 0.475f, capBot[4], fieldR, capTop[4]);
        _pob = MakeValue(root, "PobVal", 0.475f, valBot[4], fieldR, valTop[4]);

        MakeCaption(root, "IssueCap", "ДАТА ВЫДАЧЫ/DATE OF ISSUE", fieldL, capBot[5], split, capTop[5]);
        _issue = MakeValue(root, "IssueVal", fieldL, valBot[5], split, valTop[5]);

        MakeCaption(root, "AuthCap", "ОРГАН, ЯКІ ВЫДАЎ/AUTHORITY", split + 0.01f, capBot[5], fieldR, capTop[5]);
        // The two authority lines stay together under the caption, with the same tight gap as a caption-value pair.
        _authority = MakeValue(root, "AuthVal", split + 0.01f, valBot[5], fieldR, valTop[5]);
        float authLine2Top = valBot[5] - pairGap;
        _authorityLine2 = MakeValue(root, "AuthVal2", split + 0.01f, authLine2Top - valH, fieldR, authLine2Top);

        MakeCaption(root, "ExpCap", "ТЭРМІН ДЗЕЯННЯ/DATE OF EXPIRY", fieldL, capBot[6], split, capTop[6]);
        _expiry = MakeValue(root, "ExpVal", fieldL, valBot[6], split, valTop[6]);

        _mrz = MakeLabel(root, "Mrz", string.Empty, 43, _mrzFace, TextAlignmentOptions.Center,
            new Vector2(0.02f, 0.022f), new Vector2(0.98f, 0.178f), Ink);
        _mrz.characterSpacing = 0.2f;
        _mrz.lineSpacing = 26f;
        _mrz.enableAutoSizing = false;
        _mrz.fontSize = 43f;
        _mrz.textWrappingMode = TextWrappingModes.NoWrap;
        _mrz.overflowMode = TextOverflowModes.Overflow;
    }

    private void BuildLeftLayout(Transform canvas)
    {
        RectTransform root = canvas.GetComponent<RectTransform>();
        MakeLabel(root, "LeftHeader", "РЭСПУБЛІКА БЕЛАРУСЬ / РЕСПУБЛИКА БЕЛАРУСЬ\nREPUBLIC OF BELARUS",
            30, _bold, TextAlignmentOptions.Top,
            new Vector2(0.08f, 0.86f), new Vector2(0.92f, 0.97f), LabelInk);

        // Signature rules sit on 2/3 of the page; captions share the same edges.
        // Bearer block is shifted toward the left edge, issuer block toward the right.
        const float lineWidth = 2f / 3f;
        const float left = 0.03f;
        const float right = 0.97f;
        float bearerX1 = left + lineWidth;
        float issuerX0 = right - lineWidth;

        MakeSignatureLine(root, "BearerLine", left, bearerX1, 0.408f, 0.848f);
        TextMeshProUGUI bearer = MakeLabel(root, "Signature",
            "ПОДПІС УЛАДАЛЬНІКА\n(ПОДПИСЬ ВЛАДЕЛЬЦА / BEARER'S SIGNATURE)",
            22, _sans, TextAlignmentOptions.Top,
            new Vector2(left, 0.70f), new Vector2(bearerX1, 0.606f), LabelInk);
        bearer.textWrappingMode = TextWrappingModes.NoWrap;
        bearer.overflowMode = TextOverflowModes.Overflow;

        MakeSignatureLine(root, "IssuerLine", issuerX0, right, 0.250f, 0.290f);
        TextMeshProUGUI issuer = MakeLabel(root, "Issuer",
            "ПОДПІС СЛУЖБОВАЙ АСОБЫ, ЯКАЯ ВЫДАЛА ПАШПАРТ\n" +
            "(ПОДПИСЬ ОТВЕТСТВЕННОГО ЛИЦА, КОТОРОЕ ВЫДАЛО ПАСПОРТ /\n" +
            "SIGNATURE OF THE AUTHORITY ISSUING THE PASSPORT)",
            20, _sans, TextAlignmentOptions.Top,
            new Vector2(issuerX0, 0.08f), new Vector2(right, 0.248f), LabelInk);
        issuer.textWrappingMode = TextWrappingModes.NoWrap;
        issuer.overflowMode = TextOverflowModes.Overflow;
    }

    private void MakeSignatureLine(RectTransform parent, string name, float x0, float x1, float y0, float y1)
    {
        // Visible ___ rule across the signature block. Centered in the same rect as the caption.
        TextMeshProUGUI line = MakeLabel(parent, name, "________________________________________________", 30, _sans,
            TextAlignmentOptions.Center, new Vector2(x0, y0), new Vector2(x1, y1), Ink);
        line.textWrappingMode = TextWrappingModes.NoWrap;
        line.overflowMode = TextOverflowModes.Overflow;
        line.characterSpacing = -8f;
    }

    private void MakeCaption(RectTransform parent, string name, string text, float x0, float y0, float x1, float y1)
    {
        TextMeshProUGUI caption = MakeLabel(parent, name, text, 20, _sans, TextAlignmentOptions.TopLeft,
            new Vector2(x0, y0), new Vector2(x1, y1), LabelInk);
        caption.textWrappingMode = TextWrappingModes.NoWrap;
        caption.overflowMode = TextOverflowModes.Overflow;
    }

    private TextMeshProUGUI MakeValue(RectTransform parent, string name, float x0, float y0, float x1, float y1)
    {
        TextMeshProUGUI value = MakeLabel(parent, name, string.Empty, 29, _bold, TextAlignmentOptions.TopLeft,
            new Vector2(x0, y0), new Vector2(x1, y1), Ink);
        value.textWrappingMode = TextWrappingModes.NoWrap;
        value.overflowMode = TextOverflowModes.Overflow;
        return value;
    }

    private TextMeshProUGUI MakeLabel(
        RectTransform parent, string name, string text, float size, TMP_FontAsset font,
        TextAlignmentOptions align, Vector2 anchorMin, Vector2 anchorMax, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.font = font != null ? font : TMP_Settings.defaultFontAsset;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = align;
        tmp.text = text;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.richText = false;
        return tmp;
    }

    private static void Stretch(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = new Vector2(x0, y0);
        rt.anchorMax = new Vector2(x1, y1);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private void FillEditModePreview()
    {
        SetPreview(_type, PlayerData.DocumentType);
        SetPreview(_code, PlayerData.IssuingState);
        SetPreview(_passportNo, "MP0000000");
        SetPreview(_surname, "CITIZEN");
        SetPreview(_given, "JOHN");
        SetPreview(_nationality, PlayerData.Nationality);
        SetPreview(_dob, "12.05.1985");
        SetPreview(_id, "0000000A000PB0");
        SetPreview(_sex, "M");
        SetPreview(_pob, "MINSK");
        SetPreview(_issue, "01.01.2020");
        SetPreview(_authority, PlayerData.Authority);
        SetPreview(_expiry, "01.01.2030");
        SetPreview(_mrz, PassportMrz.Build("CITIZEN", "JOHN", "MP0000000", "12.05.1985", "M", "01.01.2030", "0000000A000PB0"));
        ApplyAuthorityWrap();
        FitMrzWidth();
    }

    // Printed authority is two lines: "MINISTRY OF" then the rest of the name.
    private void ApplyAuthorityWrap()
    {
        if (_authority == null || string.IsNullOrEmpty(_authority.text))
            return;

        const string prefix = "MINISTRY OF ";
        string text = _authority.text.Replace("\n", " ");
        if (text.StartsWith(prefix, System.StringComparison.Ordinal))
        {
            _authority.text = "MINISTRY OF";
            if (_authorityLine2 != null)
                _authorityLine2.text = text.Substring(prefix.Length);
        }
        else if (_authorityLine2 != null)
        {
            _authorityLine2.text = string.Empty;
        }
    }

    // MRZ is 44 monospaced characters and should run almost edge to edge.
    private void FitMrzWidth()
    {
        if (_mrz == null || string.IsNullOrEmpty(_mrz.text))
            return;

        float width = _mrz.rectTransform.rect.width;
        if (width < 1f)
            return;

        _mrz.enableAutoSizing = false;
        _mrz.fontSize = 43f;
        _mrz.ForceMeshUpdate();
        float preferred = _mrz.preferredWidth;
        if (preferred < 1f)
            return;

        _mrz.fontSize = 43f * (width * 0.99f) / preferred;
        _mrz.lineSpacing = _mrz.fontSize * 0.6f;
    }

    private static void SetPreview(TextMeshProUGUI label, string value)
    {
        if (label != null)
            label.text = value ?? string.Empty;
    }

    private void TearDownPreview()
    {
        if (IsPrefabAsset())
            return;

        DestroyPreviewCanvas("PassportDataCanvas");
        DestroyPreviewCanvas("PassportLeftCanvas");
        _dataCanvas = null;
        _leftCanvas = null;
        _built = false;
    }

    private void DestroyPreviewCanvas(string canvasName)
    {
        if (IsPrefabAsset())
            return;

        Transform found = FindDeep(transform, canvasName);
        if (found != null && found != transform && !IsAssetObject(found.gameObject))
            DestroyCanvasObject(found.gameObject);

        // Only orphaned preview canvases (root objects that lost their passport) in this same scene.
        // Canvases parented under another PassportDataPage belong to that passport and are left alone.
        var canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include);
        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null || canvas.name != canvasName)
                continue;
            if (canvas.transform.parent != null || canvas.gameObject.scene != gameObject.scene)
                continue;
            if (IsAssetObject(canvas.gameObject))
                continue;

            DestroyCanvasObject(canvas.gameObject);
        }
    }

    private static bool IsAssetObject(GameObject go)
    {
#if UNITY_EDITOR
        return UnityEditor.EditorUtility.IsPersistent(go);
#else
        return false;
#endif
    }

    private static void DestroyCanvasObject(GameObject go)
    {
        if (go == null)
            return;

        if (Application.isPlaying)
            Destroy(go);
        else
            DestroyImmediate(go);
    }

    private static Transform FindDeep(Transform parent, string childName)
    {
        if (parent.name == childName)
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), childName);
            if (found != null)
                return found;
        }

        return null;
    }
}
